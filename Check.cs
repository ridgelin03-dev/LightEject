// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Reflection;
using System.Diagnostics;
using System.IO;

namespace Unplug {
internal sealed class Fake:IHardware{
    public Device d=new Device{Id=@"USBSTOR\Disk\Sample",Parent=@"USB\VID_1111&PID_2222\TEST",Number=4,Size=500000000000,Model="Test",Bus="USB",Token="test",Volumes="1 个分区",Layout="1:fooF:;2:G:"};
    public string Mode;public int Queries,Requests,Reads,Checks;
    public Fake(string mode){Mode=mode;d.Letters.Add("F:");}
    public List<Device> List(){
        Queries++;
        if(Mode=="lost" && Queries>=2)return new List<Device>();
        if(Mode=="later" && Queries==3)return new List<Device>();
        if(Mode=="switch" && Queries>1)return new List<Device>{new Device{Id=d.Id,Parent=d.Parent,Number=d.Number,Size=d.Size,Token="changed",Layout=d.Layout}};
        if(Mode=="partition" && Queries>1)return new List<Device>{new Device{Id=d.Id,Parent=d.Parent,Number=d.Number,Size=d.Size,Token=d.Token,Layout="1:H:"}};
        if(Mode=="duplicate")return new List<Device>{d,d};
        return new List<Device>{d};
    }
    public Reading Sample(Device dev){
        Reads++;if(Mode=="unknown")return null;
        if(Mode=="frozen")return new Reading{Tick=7,Frequency=10};
        if(Mode=="counter-reset")return new Reading{Read=Reads==1?100u:0u};
        if(Mode=="wait-finish")return new Reading{Write=(ulong)Math.Min(Reads,20)};
        return new Reading{Read=Mode=="read"?(ulong)Reads:0,Write=(Mode=="write" || Mode=="last" && Reads==5)?(ulong)Reads:0,Queue=Mode=="queue"?1u:0u};
    }
    public Reply Request(Device dev){
        Requests++;
        if(Mode=="refused" || ((Mode=="retry"||Mode=="later") && Requests==1))return new Reply{Code=23,Reason=5};
        if(Mode=="driver")return new Reply{Code=23,Reason=7};
        if(Mode=="access")return new Reply{Code=51};
        return new Reply();
    }
    public bool Gone(Device d){Checks++;return Mode!="still" && Checks>=2;}
}
internal class Check {
    static int passed;
    static void Assert(bool yes,string why){if(!yes)throw new Exception("FAIL "+why);passed++;Console.WriteLine("PASS "+why);}
    static void Scenario(string mode,int count,bool yes=false,bool patient=false){
        var h=new Fake(mode);var cancel=new CancellationTokenSource();
        if(mode=="boot")h.d.Block="protected";
        if(mode=="ok")h.d.Letters.Add("G:");
        var flow=new Flow(h,ms=>{if(mode=="cancel")cancel.Cancel();},(s,t)=>{});
        bool ok=false;string msg="";
        try{var res=flow.Eject(h.d,cancel.Token,patient);ok=res.Success;msg=res.Title;}
        catch(InvalidOperationException ex){msg=ex.Message;}
        catch(OperationCanceledException){msg="cancelled";}
        Assert(h.Requests==count && ok==yes && (!yes || h.Checks>=2) && (mode!="wait-finish" || h.Reads>=29),mode+" "+msg);
    }
    [STAThread]static int Main(string[] args){
        try{
            foreach(string m in new[]{"boot","cancel","unknown","lost","switch","partition","duplicate","read","write","queue","last"})Scenario(m,0);
            foreach(string m in new[]{"access","driver","later","still"})Scenario(m,1);
            Scenario("refused",2);Scenario("ok",1,true);Scenario("retry",2,true);
            Scenario("frozen",0);Scenario("counter-reset",0);
            Scenario("cancel",0,false,true);Scenario("write",0,false,true);Scenario("wait-finish",1,true,true);
            Scenario("refused",5,false,true);Scenario("driver",1,false,true);
            for(uint i=0;i<=13;i++){
                var rejected=Flow.Rejected(new Reply{Code=23,Reason=i,Text="TestApp"});
                Assert(!rejected.Success && rejected.Inspect && rejected.Reason==i && rejected.Note.Length>10 && !rejected.Title.Contains("可拔线"),"Veto "+i);
            }
            var info=Connection.Read(@"111|12|explorer|F:\private\docx");
            Assert(info.Name=="explorer" && !info.MayClose && info.Explorer,"Explorer protection");
            Assert(Connection.Read("badData")==null && Connection.Read("4|1|System|file")==null,"malformed and system");
            Assert(!Connection.Read("555|0|notepad|document").MayClose,"no creation time");
            Assert(!Connection.Read("556|10|svchost|file").MayClose,"service");
            Assert(!Connection.Read(Process.GetCurrentProcess().Id+"|13|NoMatch|x").Act("test"),"identity mismatch");
            var masked=new Fake("ok");masked.d.Model="userLabel";masked.d.Id="serial-private";masked.d.DisplayVolumes=@"F:\Private";
            var safe=Support.Report(masked.d,new Outcome("trace","file path"),new Survey{Lines=new List<string>{@"111|123|secretApp|F:\path\private"},Event="documents"});
            Assert(!new[]{"serial-private","F:","secretApp","userLabel","documents","path","private","111"}.Any(x=>safe.Contains(x)),"no personal identifiers in report");
            Assert(Hardware.StorageInterface(@"USB\VID_1234&PID_5678\AA","USBSTOR",148),"usb");
            Assert(Hardware.StorageInterface(@"USB\VID_1234&PID_5678\AA","UASPStor",148),"uasp");
            Assert(!Hardware.StorageInterface(@"USB\VID_1234&PID_5678\AA","USBHUB3",148),"hub");
            Assert(!Hardware.StorageInterface(@"USB\VID_1234&PID_5678&MI_00\AA","USBSTOR",148),"composite");
            Assert(!Hardware.StorageInterface(@"USB\VID_1234&PID_5678\AA","USBSTOR",16),"not removable");
            Assert(Hardware.Guard(false,false,true,true,true)!="","shared bridge");
            Assert(Hardware.Guard(true,false,false,true,true)!="","system");
            Assert(Hardware.Guard(false,true,false,true,true)!="","offline");
            Assert(Hardware.OnDisk(@"G:\Tools\Unplug.exe",new[]{@"G:\"}),"self on target");
            Assert(!Hardware.OnDisk(@"C:\Tools\Unplug.exe",new[]{@"C:\Tools2\"}),"separate mount points");
            var map=new Dictionary<string,string>{{@"\Device\HarddiskVolume4","G:"}};
            Assert(Owners.Match(@"\Device\HarddiskVolume42\file.txt",map)=="","other disk");
            Assert(Owners.Match(@"\Device\HarddiskVolume4\test.txt",map)==@"G:\test.txt","path");
            var app=new Application();var fake=new Fake("ok");var p=new PanelApp(fake);
            p.ListDevices(new List<Device>(),null,false);Assert(!p.UI<Button>("Eject").IsEnabled,"empty");
            var other=new Fake("ok");other.d.Number=8;
            p.ListDevices(new List<Device>{fake.d,other.d},null,false);Assert(!p.UI<Button>("Eject").IsEnabled,"multiple requires selection");
            p.ListDevices(new List<Device>{fake.d},null,false);Assert(p.UI<Button>("Eject").IsEnabled,"single");
            p.Meter(new Reading{Read=10,Write=0,Tick=1,Frequency=1});p.Meter(new Reading{Read=10,Write=5000,Tick=2,Frequency=1});
            Assert(p.UI<TextBlock>("Active").Text=="有读写" && p.UI<TextBlock>("WriteSpeed").Text.Contains("KB/s"),"activity meter");
            p.Clear();p.Results(new Survey{Lines=new List<string>{@"111|0|explorer|F:\new",@"111|0|explorer|F:\old",@"222|0|app|F:\file"}},true);
            Assert(p.UI<StackPanel>("Results").Children.OfType<Border>().Count()==2,"grouped handles");
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            p.UI<Button>("Eject").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};
            var time=Stopwatch.StartNew();timer.Tick+=(s,e)=>{if(p.UI<Button>("Refresh").IsEnabled || time.ElapsedMilliseconds>9000)frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
            Assert(!p.UI<Button>("Eject").IsEnabled && fake.Requests==1 && p.UI<TextBlock>("State").Text.StartsWith("已安全弹出"),"UI confirm after removal");
            Assert(!p.UI<Button>("Wait").IsEnabled && !p.UI<Button>("Scan").IsEnabled,"no action after removal");
            app.Shutdown();
            Console.WriteLine("passed "+passed);return 0;
        }catch(Exception e){Console.WriteLine(e.GetBaseException().Message);return 1;}
    }
}
}
