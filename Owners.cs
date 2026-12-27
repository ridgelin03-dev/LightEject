// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace Unplug {
internal class Survey {
    internal List<string> Lines=new List<string>();
    internal bool Partial;
    internal bool Recover;
    internal string Event="";
}
internal static class Owners {
    // File name queries can stall inside a file-system driver. Isolate them in a short-lived, read-only helper.
    internal static Survey Find(Device d,DateTime since,CancellationToken token) {
        var survey=new Survey();
        if(since!=DateTime.MinValue)survey.Event=Hardware.Check(d.Id,d.Parent,since);
        survey.Recover=Hardware.CanRestore();
        var lines=new List<string>();bool done=false;
        var options=new ProcessStartInfo {
           FileName=System.Reflection.Assembly.GetExecutingAssembly().Location,
           Arguments="--scan "+d.Number+" "+Fingerprint(d.Key),
           WorkingDirectory=Environment.SystemDirectory,UseShellExecute=false,CreateNoWindow=true,
           RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)};
        using(var p=new Process{StartInfo=options}){
            p.OutputDataReceived+=(s,e)=>{if(e.Data==null)return;
                lock(lines){if(e.Data=="@ok")done=true;else if(e.Data.StartsWith("+"))lines.Add(e.Data.Substring(1));}};
            p.Start();p.BeginOutputReadLine();
            try {
                var watch=Stopwatch.StartNew();
                while(!p.WaitForExit(180)){
                    token.ThrowIfCancellationRequested();
                    if(watch.ElapsedMilliseconds>12500)break;
                }
            }finally{
                // Never touch a process found in the scan. This is only our own scan subprocess.
                if(!p.HasExited){try{p.Kill();}catch(InvalidOperationException){}}
                if(p.WaitForExit(1000))p.WaitForExit();
            }
        }
        lock(lines){survey.Lines=lines.Distinct().OrderBy(x=>x).ToList();survey.Partial=!done;}
        token.ThrowIfCancellationRequested();
        if(!new Hardware().List().Any(x=>x.Key==d.Key))throw new InvalidOperationException("检测期间设备发生变化，请刷新。");
        return survey;
    }
    static string Fingerprint(string value){
        using(var sha=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
    }
    internal static int Worker(string[] args) {
        try{
            int num;if(args.Length!=3 || !int.TryParse(args[1],out num))return 3;
            var dev=new Hardware().List().SingleOrDefault(d=>d.Number==num && d.Block=="" && Fingerprint(d.Key)==args[2]);
            if(dev==null)return 2;
            using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true}){
                bool full=Inspect(dev, text=>{lock(output)output.WriteLine("+"+text);});
                if(full)output.WriteLine("@ok");
            }
            return 0;
        }catch{return 1;}
    }
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int c,IntPtr b,int n,out int need);
    [DllImport("ntdll.dll")] static extern int NtQueryObject(IntPtr h,int c,IntPtr b,int n,out int need);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int mode,bool inherit,int pid);
    [DllImport("kernel32.dll")] static extern bool DuplicateHandle(IntPtr from,IntPtr h,IntPtr to,out IntPtr copy,uint rights,bool inherit,int flags);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint GetFileType(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern int GetFinalPathNameByHandle(IntPtr h,StringBuilder p,int cap,int flags);
    static Dictionary<int,List<IntPtr>> Files(){
        if(IntPtr.Size!=8)throw new NotSupportedException();
        var entries=new Dictionary<int,List<IntPtr>>();
        int self=Process.GetCurrentProcess().Id;
        using(var sample=new FileStream(Path.Combine(Environment.SystemDirectory,"kernel32.dll"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            long known=sample.SafeFileHandle.DangerousGetHandle().ToInt64();
            IntPtr buf=IntPtr.Zero;int length=8388608;
            try{
                while(true){
                    if(length<=0 || length>192*1024*1024)throw new InvalidOperationException();
                    buf=Marshal.AllocHGlobal(length);int needed;
                    int ret=NtQuerySystemInformation(64,buf,length,out needed);
                    if(ret==0)break;
                    if(ret!=unchecked((int)0xc0000004))throw new InvalidOperationException();
                    Marshal.FreeHGlobal(buf);buf=IntPtr.Zero; length=Math.Max(needed+1048576,length*2);
                }
                int count=checked((int)Marshal.ReadInt64(buf));int type=-1;
                if(count<0 || count>(length-16)/40)throw new InvalidOperationException();
                for(int i=0,pos=16;i<count;i++,pos+=40){
                    if(Marshal.ReadInt64(buf,pos+8)==self && Marshal.ReadInt64(buf,pos+16)==known){type=Marshal.ReadInt16(buf,pos+30);break;}
                }
                if(type<0)throw new InvalidOperationException();
                for(int i=0,pos=16;i<count;i++,pos+=40){
                    if(Marshal.ReadInt16(buf,pos+30)!=type)continue;
                    int pid=(int)Marshal.ReadInt64(buf,pos+8);
                    if(pid<=4 || pid==self)continue;
                    if(!entries.ContainsKey(pid))entries[pid]=new List<IntPtr>();
                    entries[pid].Add(Marshal.ReadIntPtr(buf,pos+16));
                }
            }finally{if(buf!=IntPtr.Zero)Marshal.FreeHGlobal(buf);}
        }
        return entries;
    }
    internal static string Match(string path,Dictionary<string,string> targets) {
        foreach(var pair in targets){
            if(path.Equals(pair.Key,StringComparison.OrdinalIgnoreCase))return pair.Value+"  磁盘连接";
            if(path.StartsWith(pair.Key+@"\",StringComparison.OrdinalIgnoreCase) || path.StartsWith(pair.Key+":",StringComparison.OrdinalIgnoreCase))
                return pair.Value+path.Substring(pair.Key.Length);
        }
        return "";
    }
    internal static bool Inspect(Device d,Action<string> write) {
        var targets=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string name in d.Paths.Concat(d.Letters).Concat(new[]{"PhysicalDrive"+d.Number})){
            string nt=Hardware.NtName(name);if(nt!="")targets[nt]=name.Length==2?name:name.StartsWith("Physical")?"物理磁盘 "+d.Number:"分区";
        }
        if(targets.Count==0)return false;
        var entries=Files();
        var started=Stopwatch.StartNew();
        var opts=new ParallelOptions{MaxDegreeOfParallelism=6};
        Parallel.ForEach(entries.OrderBy(x=>x.Value.Count),opts,entry=>{
            if(started.ElapsedMilliseconds>10400)return;
            IntPtr process=OpenProcess(0x40,false,entry.Key);
            if(process==IntPtr.Zero)return;
            IntPtr data=IntPtr.Zero;
            try{
                data=Marshal.AllocHGlobal(66000);var name=new StringBuilder(32768);
                var hits=new HashSet<string>();string app;long stamp=0;
                try{using(var item=Process.GetProcessById(entry.Key)){app=item.ProcessName;try{stamp=item.StartTime.ToUniversalTime().Ticks;}catch{}}}
                catch{return;}
                foreach(var file in entry.Value){
                    IntPtr copy;
                    if(!DuplicateHandle(process,file,new IntPtr(-1),out copy,0,false,0))continue;
                    try{
                        if(GetFileType(copy)!=1)continue;
                        name.Clear();
                        int n=GetFinalPathNameByHandle(copy,name,name.Capacity,10);string path;
                        if(n>0 && n<name.Capacity)path=name.ToString();
                        else{
                            int need;
                            if(NtQueryObject(copy,1,data,66000,out need)!=0)continue;
                            int sz=(ushort)Marshal.ReadInt16(data);
                            if(sz<=0)continue;
                            path=Marshal.PtrToStringUni(Marshal.ReadIntPtr(data,8),sz/2);
                        }
                        string hit=Match(path,targets);
                        if(hit!="" && hits.Add(hit)){
                            string label=entry.Key+"|"+stamp+"|"+app.Replace('|',' ')+"|"+hit;
                            write(label.Replace('\r',' ').Replace('\n',' ').Replace('\t',' '));
                            if(hits.Count==4)break;
                        }
                    }finally{CloseHandle(copy);}
                }
            }finally{if(data!=IntPtr.Zero)Marshal.FreeHGlobal(data);CloseHandle(process);}
        });
        return started.ElapsedMilliseconds<=10400;
    }
}
}
