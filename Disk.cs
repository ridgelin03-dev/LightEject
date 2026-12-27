// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Text;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Threading;
using System.Diagnostics;

namespace Unplug {
internal sealed class Device {
    public string Id="", Parent="", Model="", Token="", Block="", Bus="", Layout="", Volumes="";
    public int Number;
    public ulong Size;
    public List<string> Letters=new List<string>();
    public List<string> Paths=new List<string>();
    public string DisplayVolumes="";
    public ulong VolumeTotal,VolumeFree;
    public List<string> Mounts=new List<string>();
    public string Space {get{return VolumeTotal==0?"容量信息不可用":Capacity(VolumeFree)+" 可用，共 "+Capacity(VolumeTotal);}}
    public double Used {get{return VolumeTotal==0?0:100.0*(VolumeTotal-Math.Min(VolumeTotal,VolumeFree))/VolumeTotal;}}
    public string Key {get {return Id+"|"+Parent+"|"+Number+"|"+Size+"|"+Token+"|"+Layout;}}
    public string LetterText {get{return Letters.Count==0 ? "无盘符" : String.Join("  ",Letters);}}
    public string Detail {get{return Bus+"   ·   "+Capacity(Size)+"   ·   磁盘 "+Number;}}
    public bool Multiple {get{return Letters.Count!=1 || Volumes!="1 个分区";}}
    public string Name {get{return Model;}}
    public string Mark {get{return LetterText+"   ·   "+Capacity(Size);}}
    public string Tip {get{return Model+"   "+LetterText+"\n"+Detail+(Block==""?"":"\n"+Block);}}
    public static string Capacity(ulong n) {
        if(n>=1000000000000L)return (n/1e12).ToString("0.##")+" TB";
        if(n>=1000000000)return (n/1e9).ToString("0.##")+" GB";
        if(n>=1000000)return (n/1e6).ToString("0.#")+" MB";
        if(n>=1000)return (n/1e3).ToString("0.#")+" KB";
        return n+" B";
    }
}

internal sealed class Reading {
    internal ulong Read,Write,Tick,Frequency;
    internal uint Queue;
    public bool Same(Reading old){return old!=null && old.Queue==0 && Queue==0 && old.Read==Read && old.Write==Write;}
}
internal sealed class Reply {
    internal uint Code, Reason;
    internal string Text="";
}
internal interface IHardware {
    List<Device> List();
    Reading Sample(Device d);
    Reply Request(Device d);
    bool Gone(Device d);
}
internal sealed class Hardware : IHardware {
    public const string Storage=@"root\Microsoft\Windows\Storage";
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Locate_DevNodeW(out uint dev,string id,uint flags);
    [DllImport("cfgmgr32.dll")] static extern uint CM_Get_Parent(out uint parent,uint child,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_Device_IDW(uint dev,StringBuilder s,int length,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_DevNode_Registry_PropertyW(uint dev,uint prop,out uint type,byte[] data,ref uint size,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Request_Device_EjectW(uint dev,out uint reason,StringBuilder name,uint count,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern int QueryDosDevice(string drive,StringBuilder name,int size);
    [DllImport("kernel32.dll",SetLastError=true)] static extern uint GetLogicalDrives();
    internal static string NtName(string drive) {
        var s=new StringBuilder(4096);
        return QueryDosDevice(drive,s,s.Capacity)>0 ? s.ToString() : "";
    }
    internal static List<Dictionary<string,object>> Get(string cls,string fields,string where="",string ns=@"root\cimv2"){
        var result=new List<Dictionary<string,object>>();
        using(var q=new ManagementObjectSearcher(ns,"SELECT "+fields+" FROM "+cls+(where==""?"":" WHERE "+where))){
            q.Options.Timeout=TimeSpan.FromSeconds(12);
            using(var rows=q.Get()) foreach(ManagementObject row in rows) using(row){
                var data=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
                foreach(string field in fields.Split(','))data[field]=row[field];
                result.Add(data);
            }
        }
        return result;
    }
    static byte[] Property(uint node,uint key){
        var b=new byte[2048];uint length=(uint)b.Length,type;
        if(CM_Get_DevNode_Registry_PropertyW(node,key,out type,b,ref length,0)!=0 || length>b.Length)return new byte[0];
        Array.Resize(ref b,(int)length);return b;
    }
    static uint Cap(uint dev){
        var b=Property(dev,16); return b.Length==4 ? BitConverter.ToUInt32(b,0):0;
    }
    static string Node(uint dev){
        var b=new StringBuilder(1024);
        return CM_Get_Device_IDW(dev,b,b.Capacity,0)==0 ? b.ToString().ToUpperInvariant() : "";
    }
    internal static bool IsUsb(string id){return id.StartsWith(@"USB\VID_",StringComparison.OrdinalIgnoreCase);}
    internal static bool StorageInterface(string id,string service,uint cap) {
        return IsUsb(id) && !id.Split('\\')[1].Contains("&MI_") && (cap&4)!=0 &&
          (service.Equals("USBSTOR",StringComparison.OrdinalIgnoreCase) || service.Equals("UASPStor",StringComparison.OrdinalIgnoreCase));
    }
    internal static string UsbRoot(string id,out bool supported){
        supported=false;uint dev;
        if(CM_Locate_DevNodeW(out dev,id,0)!=0)return "";
        for(int i=0;i<8;i++) {
            uint parent;
            if(CM_Get_Parent(out parent,dev,0)!=0)return "";
            dev=parent; string path=Node(dev);
            if(path=="" || path.StartsWith(@"PCI\") || path.StartsWith(@"USB\ROOT_"))return "";
            if(!IsUsb(path))continue;
            string service=Encoding.Unicode.GetString(Property(dev,5)).TrimEnd('\0');
            if(service.StartsWith("USBHUB",StringComparison.OrdinalIgnoreCase))return "";
            supported=StorageInterface(path,service,Cap(dev));
            return path;
        }
        return "";
    }
    static bool RemovableDisk(string id) {
        uint dev;
        if(CM_Locate_DevNodeW(out dev,id,0)!=0 || (Cap(dev)&4)==0)return false;
        byte[] p=Property(dev,0x20);
        return p.Length==4 && (BitConverter.ToUInt32(p,0)==2 || BitConverter.ToUInt32(p,0)==3);
    }
    static string Letter(object o) {
        if(o==null)return "";
        char ch=Convert.ToChar(o);
        return ch>='A' && ch<='Z'?ch+":":"";
    }
    static bool Yes(object o){return o!=null && Convert.ToBoolean(o);}
    internal static bool DirectBus(int bus) {return bus==1 || bus==4 || bus==10 || bus==11 || bus==12 || bus==13 || bus==17;}
    internal static bool OnDisk(string program,IEnumerable<string> paths){
        return paths.Any(a=>!String.IsNullOrEmpty(a) && program.StartsWith(a.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase));
    }
    internal static string Guard(bool system,bool offline,bool shared,bool supported,bool valid){
        if(system)return "包含系统、启动或分页分区，已保护。";
        if(offline)return "设备已脱机，请在磁盘管理中检查。";
        if(shared)return "多个磁盘共用这个接口，请用 Windows 的“安全删除硬件”处理整组设备。";
        if(!supported)return "无法单独确认这个设备的移除范围，请用 Windows 的“安全删除硬件”。";
        if(!valid)return "分区信息不完整，已暂停操作。请刷新后重试。";
        return "";
    }
    internal static void Labels(IEnumerable<Device> disks) {
        foreach(var d in disks.Where(x=>x.Block=="" && x.Letters.Count>0)){
            try{
                var lines=new List<string>();
                foreach(var l in d.Letters){
                    var r=Get("Win32_LogicalDisk","VolumeName,FileSystem,Size,FreeSpace","DeviceID='"+l+"'").FirstOrDefault();
                    if(r==null){lines.Add(l);continue;}
                    if(r["Size"]!=null && r["FreeSpace"]!=null){d.VolumeTotal+=Convert.ToUInt64(r["Size"]);d.VolumeFree+=Convert.ToUInt64(r["FreeSpace"]);}
                    string label=Convert.ToString(r["VolumeName"]).Replace('\n',' ').Replace('\r',' ').Trim();
                    string fs=Convert.ToString(r["FileSystem"]);
                    lines.Add(l+(label==""?"":"   "+label)+(fs==""?"":"   ·   "+fs));
                }
                d.DisplayVolumes=String.Join("\n",lines);
            }catch{}
        }
    }
    public List<Device> List() {
        var physical=Get("Win32_DiskDrive","Index,PNPDeviceID,Model,Size");
        var ms=Get("MSFT_Disk","Number,FriendlyName,BusType,Size,UniqueId,IsBoot,IsSystem,IsOffline,NumberOfPartitions","",Storage);
        var parts=Get("MSFT_Partition","DiskNumber,PartitionNumber,DriveLetter,AccessPaths,Size,Offset,IsBoot,IsSystem","",Storage);
        var roots=new Dictionary<string,string>();var ok=new HashSet<string>();
        foreach(var r in physical) {
            string path=Convert.ToString(r["PNPDeviceID"]).ToUpperInvariant();if(path=="")continue;
            bool supported;roots[path]=UsbRoot(path,out supported);
            if(supported)ok.Add(path);
        }
        var page=Get("Win32_PageFileUsage","Name").Select(k=>Convert.ToString(k["Name"])).ToList();
        var list=new List<Device>();
        foreach(var row in ms) {
            if(row["Number"]==null || Convert.ToInt64(row["Number"])>int.MaxValue)continue;
            int bus=Convert.ToInt32(row["BusType"]),num=Convert.ToInt32(row["Number"]);
            var found=physical.Where(x=>x["Index"]!=null && Convert.ToInt64(x["Index"])==num).ToList();
            if(found.Count!=1)continue;
            string id=Convert.ToString(found[0]["PNPDeviceID"]).ToUpperInvariant();
            if(!roots.ContainsKey(id))continue;
            string parent=roots[id];bool usb=parent!="";
            if(!usb && bus!=7 && !(DirectBus(bus) && RemovableDisk(id)))continue;
            var d=new Device {Id=id,Parent=usb?parent:id,Number=num,Size=Convert.ToUInt64(row["Size"]),Token=Convert.ToString(row["UniqueId"])};
            if(d.Size==0)continue;
            d.Bus=usb||bus==7 ? (id.StartsWith(@"SCSI\")?"USB / UASP":"USB") : bus==12?"SD":bus==17?"NVMe":"可移动";
            d.Model=Convert.ToString(row["FriendlyName"]).Trim();
            if(d.Model=="")d.Model=Convert.ToString(found[0]["Model"]).Trim();
            if(d.Model=="")d.Model="外接存储设备";
            var subset=parts.Where(x=>x["DiskNumber"]!=null && Convert.ToInt64(x["DiskNumber"])==num).OrderBy(x=>Convert.ToInt32(x["PartitionNumber"])).ToList();
            bool system=Yes(row["IsSystem"])||Yes(row["IsBoot"]),runningHere=false;
            bool valid=row["IsSystem"]!=null && row["IsBoot"]!=null && row["IsOffline"]!=null &&
                row["NumberOfPartitions"]!=null && subset.Count==Convert.ToInt32(row["NumberOfPartitions"]);
            foreach(var p in subset){
                system|=Yes(p["IsSystem"])||Yes(p["IsBoot"]);
                string l=Letter(p["DriveLetter"]);
                if(l!="")d.Letters.Add(l);
                var paths=(p["AccessPaths"] as string[] ?? new string[0]).OrderBy(z=>z).ToArray();
                runningHere|=OnDisk(System.Reflection.Assembly.GetExecutingAssembly().Location,paths);
                foreach(string a in paths){
                    if(a.StartsWith(@"\\?\Volume{",StringComparison.OrdinalIgnoreCase))d.Paths.Add(a.Substring(4).TrimEnd('\\'));
                    else if(a.Length>=3 && a[1]==':')d.Mounts.Add(a);
                }
                d.Layout+=";"+p["PartitionNumber"]+","+p["Size"]+","+p["Offset"]+","+l+","+string.Join(",",paths);
            }
            system|=page.Any(path=>OnDisk(path,d.Mounts)) || d.Letters.Any(letter=>page.Any(path=>path.StartsWith(letter+"\\",StringComparison.OrdinalIgnoreCase)) ||
                     Environment.SystemDirectory.StartsWith(letter+"\\",StringComparison.OrdinalIgnoreCase));
            bool shared=usb && roots.Values.Count(x=>x==parent)>1;
            d.Block=Guard(system,Yes(row["IsOffline"]),shared,usb ? ok.Contains(id) : bus!=7,valid);
            if(runningHere && d.Block=="")d.Block="工具本身正在这块盘上运行。请先把工具复制到电脑内置盘，关闭本窗口后从副本打开。";
            d.Volumes=subset.Count>0?subset.Count+" 个分区":"无分区";
            list.Add(d);
        }
        return list.OrderBy(z=>z.Number).ToList();
    }
    public Reading Sample(Device dev) {
        string prefix=dev.Number.ToString(CultureInfo.InvariantCulture);
        var rows=Get("Win32_PerfRawData_PerfDisk_PhysicalDisk","Name,DiskReadBytesPersec,DiskWriteBytesPersec,CurrentDiskQueueLength,Timestamp_PerfTime,Frequency_PerfTime")
            .Where(x=>x["Name"] as string==prefix || Convert.ToString(x["Name"]).StartsWith(prefix+" ",StringComparison.Ordinal)).ToArray();
        if(rows.Length!=1 || rows[0].Values.Any(x=>x==null))return null;
        return new Reading{Read=Convert.ToUInt64(rows[0]["DiskReadBytesPersec"]),Write=Convert.ToUInt64(rows[0]["DiskWriteBytesPersec"]),Queue=Convert.ToUInt32(rows[0]["CurrentDiskQueueLength"]),Tick=Convert.ToUInt64(rows[0]["Timestamp_PerfTime"]),Frequency=Convert.ToUInt64(rows[0]["Frequency_PerfTime"])};
    }
    public Reply Request(Device dev) {
        uint node,veto;bool ok;
        if(dev.Block!="" || (dev.Parent==dev.Id ? !RemovableDisk(dev.Id) : (UsbRoot(dev.Id,out ok)!=dev.Parent || !ok)) ||
           CM_Locate_DevNodeW(out node,dev.Parent,0)!=0 || Node(node)!=dev.Parent)
            throw new InvalidOperationException("设备连接发生变化，请刷新列表并重新选择。");
        var b=new StringBuilder(1024);
        uint ret=CM_Request_Device_EjectW(node,out veto,b,(uint)b.Capacity,0);
        return new Reply{Code=ret,Reason=veto,Text=b.ToString()};
    }
    public bool Gone(Device d) {
        uint mask=GetLogicalDrives();
        if(mask==0 || d.Letters.Any(l=>(mask&(1u<<(l[0]-'A')))!=0))return false;
        if(d.Paths.Any(x=>NtName(x)!=""))return false;
        var disks=Get("Win32_DiskDrive","Index,PNPDeviceID");
        return disks.Count>0 && !disks.Any(x=>Convert.ToString(x["PNPDeviceID"]).Equals(d.Id,StringComparison.OrdinalIgnoreCase)||Convert.ToInt64(x["Index"])==d.Number);
    }
    public static bool CanRestore(){
        try {var svc=Get("Win32_Service","State,StartMode,ExitCode","Name='Everything'").SingleOrDefault();
            return svc!=null && (string)svc["State"]=="Stopped" && (string)svc["StartMode"]=="Auto" && Convert.ToUInt32(svc["ExitCode"])!=0;}
        catch{return false;}
    }
    public static string Check(string id,string parent,DateTime start) {
        try {
            var query=new EventLogQuery("System",PathType.LogName,"*[System[Provider[@Name='Microsoft-Windows-Kernel-PnP'] and (EventID=225)]]"){ReverseDirection=true};
            using(var reader=new EventLogReader(query)){
                for(int i=0;i<40;i++)using(var r=reader.ReadEvent()) {
                    if(r==null || r.TimeCreated<start.AddSeconds(-1))break;
                    var p=r.Properties; if(p.Count<5)continue;
                    string match=Convert.ToString(p[4].Value);
                    if(!String.Equals(match,parent,StringComparison.OrdinalIgnoreCase)&&!String.Equals(match,id,StringComparison.OrdinalIgnoreCase))continue;
                    return Path.GetFileName(Convert.ToString(p[2].Value))+"  ·  PID "+p[0].Value;
                }
            }
        }catch{}
        return "";
    }
}
}
