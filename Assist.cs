// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Text;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
namespace Unplug {
internal sealed class Connection {
    internal int Id;
    internal long At;
    internal string Name,Path;
    internal static Connection Read(string line){
        string[] f=line.Split(new[]{'|'},4);int pid;long at;
        if(f.Length!=4 || !Int32.TryParse(f[0],out pid) || pid<5 || !Int64.TryParse(f[1],out at) || f[2].Length==0)return null;
        return new Connection{Id=pid,At=at,Name=f[2],Path=f[3]};
    }
    internal string App {get{return Name.ToLowerInvariant();}}
    internal bool Explorer {get{return App=="explorer";}}
    internal static readonly string[] Reserved={"system","svchost","winlogon","csrss","lsass","wininit","services","explorer","sihost","taskhostw","dllhost","dwm","conhost","runtimebroker","searchhost","searchindexer","searchprotocolhost","msmpeng","everything","cmd","powershell","pwsh","windowsterminal","python","pythonw","regedit","mmc","applicationframehost","lightject","lighteject","轻退","轻退安全弹出"};
    internal bool MayClose {get{return At>0 && !Reserved.Contains(App) && !App.StartsWith("search") && !App.StartsWith("securityhealth");}}
    internal string Advice {
        get{
            if(Explorer)return "移开此盘的文件夹窗口，关闭预览窗格并等复制任务完成。";
            if(App=="everything")return "如反复被占用，可在托盘右键退出 Everything，弹出后再打开。";
            if(App.StartsWith("search"))return "Windows 正在建立索引。等活动结束后重试，不必禁用搜索。";
            if(new[]{"winword","excel","powerpnt","wps","et","wpp","notepad","acrord32"}.Contains(App))return "保存文档并关闭对应文件，注意检查其他标签页。";
            if(new[]{"cmd","powershell","pwsh","windowsterminal","python","pythonw","node","git","code"}.Contains(App))return "请先结束正在运行的任务，把终端工作目录切换到内置盘。";
            if(App.Contains("sync")||App.Contains("drive")||App.Contains("backup")||App.Contains("dropbox"))return "请先等备份或同步结束，或在应用内暂停该任务。";
            if(App=="dllhost")return "请检查磁盘检查窗口和文件预览，等待系统任务结束。";
            if(App=="msmpeng"||App.StartsWith("hips")||App.Contains("antivirus"))return "等待扫描结束，避免关闭安全防护。";
            if(App.Contains("player")||App=="vlc"||App=="mpv")return "停止播放，关闭相关媒体文件或播放列表。";
            return "先保存工作。只关闭和这块盘有关的文件或窗口。";
        }
    }
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint p);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w,int how);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    internal bool Act(string action){
        if(At<=0||Id<=4)return false;
        try{
            using(var current=Process.GetCurrentProcess())using(var p=Process.GetProcessById(Id)){
                if(Id==current.Id||p.SessionId!=current.SessionId||p.ProcessName!=Name||p.StartTime.ToUniversalTime().Ticks!=At||p.HasExited)return false;
                var w=p.MainWindowHandle;uint check;
                if(w==IntPtr.Zero || GetWindowThreadProcessId(w,out check)==0 || check!=Id)return false;
                if(action=="test")return true;
                if(action=="focus"){if(IsIconic(w))ShowWindowAsync(w,9);return SetForegroundWindow(w);}
                if(action!="close" || !MayClose)return false;
                if(p.MainModule.FileName.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase))return false;
                return !p.HasExited && p.CloseMainWindow();
            }
        }catch{return false;}
    }
}
internal static class Support {
    internal static Task<int> MoveAway(Device dev){
        var complete=new TaskCompletionSource<int>();
        var t=new Thread(()=>{
            int n=0;
            try{
                var hw=new Hardware();
                var matching=hw.List().SingleOrDefault(x=>x.Key==dev.Key && x.Block=="");
                if(matching==null)throw new InvalidOperationException("设备已变化，请刷新。");
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
                try{
                    dynamic views=shell.Windows();
                    try{
                        int count=views.Count;
                        for(int i=count-1;i>=0;i--){
                            dynamic w=null;
                            try{
                                w=views.Item(i);
                                if(w==null || !String.Equals(Path.GetFullPath((string)w.FullName),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),StringComparison.OrdinalIgnoreCase))continue;
                                string path=(string)w.Document.Folder.Self.Path;
                                if(!String.IsNullOrEmpty(path) && Hardware.OnDisk(path.TrimEnd('\\')+"\\",matching.Mounts) && ((string)w.Document.Folder.Self.Path)==path){
                                    w.Navigate2("shell:MyComputerFolder");n++;
                                }
                            }catch{}finally{if(w!=null && Marshal.IsComObject(w))Marshal.ReleaseComObject(w);}
                        }
                    }finally{Marshal.ReleaseComObject(views);}
                }finally{Marshal.ReleaseComObject(shell);}
                complete.SetResult(n);
            }catch(Exception e){complete.SetException(e);}
        });
        t.IsBackground=true;t.SetApartmentState(ApartmentState.STA);t.Start();return complete.Task;
    }
    internal static string Report(Device d,Outcome result,Survey survey){
        var b=new StringBuilder();
        b.AppendLine("轻退   2.0 RC1   |   本地诊断摘要");
        b.AppendLine("Windows  "+Environment.OSVersion.Version+"     "+(Environment.Is64BitOperatingSystem?"x64":"x86"));
        if(d!=null){
            b.AppendLine("连接方式  "+d.Bus+"     分区数  "+d.Volumes+"     盘符数  "+d.Letters.Count);
            b.AppendLine("设备保护  "+(d.Block==""?"未触发":"已触发"));
        }
        if(result!=null){
            b.AppendLine("本次结果  "+result.Category);
            if(result.Code!=0)b.AppendLine("Windows 返回码  "+result.Code+"    否决类型  "+result.Reason);
        }else b.AppendLine("本次未取得弹出结果");
        if(survey!=null){
            var items=survey.Lines.Select(Connection.Read).Where(x=>x!=null).ToList();
            b.AppendLine("可见程序数  "+items.Select(x=>x.Id).Distinct().Count()+"     本次扫描超时或未完成  "+(survey.Partial?"是":"否"));
            b.AppendLine("发现拒绝事件  "+(survey.Event!=""?"是":"否")+"     索引服务异常  "+(survey.Recover?"是":"否"));
        }
        return b.ToString().Trim();
    }
}
}
