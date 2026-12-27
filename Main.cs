// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Input;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Management;
using System.ComponentModel;

[assembly: AssemblyTitle("轻退")]
[assembly: AssemblyProduct("轻退 · 移动硬盘安全弹出")]
[assembly: AssemblyInformationalVersion("2.0.0-rc.1")]
[assembly: AssemblyDescription("检查外接磁盘占用并请求 Windows 安全移除")]
[assembly: AssemblyVersion("2.0.0.1")]
namespace Unplug {
internal partial class PanelApp {
    internal Window Win;
    readonly IHardware hw;
    readonly ListBox drives;
    readonly DispatcherTimer deviceDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1400)};
    bool busy,changing,canStop,removed,working,delayed;
    CancellationTokenSource cts;
    Device selected;
    internal T UI<T>(string name) where T:FrameworkElement {return (T)Win.FindName(name);}
    void Txt(string n,string t){UI<TextBlock>(n).Text=t;}
    void Show(string n,bool v){UI<FrameworkElement>(n).Visibility=v?Visibility.Visible:Visibility.Collapsed;}
    static Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    internal PanelApp(IHardware hardware) {
        hw=hardware;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Desk.xaml"))Win=(Window)XamlReader.Load(stream);
        drives=UI<ListBox>("Drives");
        drives.SelectionChanged+=(s,e)=>{if(!changing && !busy)Choose(drives.SelectedItem as Device);};
        UI<Button>("Refresh").Click+=(s,e)=>RefreshList();
        UI<Button>("Scan").Click+=(s,e)=>Run(false);
        UI<Button>("Eject").Click+=(s,e)=>Run(true);
        UI<Button>("Wait").Click+=(s,e)=>Run(true,true);
        InitDesk();
        UI<Button>("CancelWait").Click+=(s,e)=>{if(busy && canStop && cts!=null){cts.Cancel();UI<Button>("CancelWait").IsEnabled=false;}};
        UI<Button>("Monitor").Click+=(s,e)=>{
            try{Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"resmon.exe")){UseShellExecute=true});}
            catch{Status("没有打开资源监视器","可按 Win + R，输入 resmon，进入 CPU 页搜索盘符。",1);}
        };
        UI<Button>("Recover").Click+=(s,e)=>Recover();
        Win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.F5 && !busy){RefreshList();e.Handled=true;}};
        Win.Closing+=(s,e)=>{
            if(busy && working && !canStop){e.Cancel=true;return;}
            if(cts!=null)cts.Cancel();
        };
        deviceDelay.Tick+=(s,e)=>{deviceDelay.Stop();if(!busy)RefreshList();else delayed=true;};
        SetButtons();
    }
    internal void Start(){
        Win.SourceInitialized+=(s,e)=>{
            var src=HwndSource.FromHwnd(new WindowInteropHelper(Win).Handle);if(src!=null)src.AddHook(WindowMessage);
        };
        Win.Loaded+=(s,e)=>RefreshList();
    }
    IntPtr WindowMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x219 && (wp.ToInt64()==0x8000 || wp.ToInt64()==0x8004)){
            if(busy){delayed=true;return IntPtr.Zero;}
            if(removed && wp.ToInt64()==0x8004)return IntPtr.Zero;
            deviceDelay.Stop();deviceDelay.Start();
        }
        return IntPtr.Zero;
    }
    void SetButtons(){
        bool valid=selected!=null && selected.Block=="" && !removed;
        drives.IsEnabled=!busy;
        UI<Button>("Refresh").IsEnabled=!busy;
        UI<Button>("Recover").IsEnabled=!busy;
        UI<Button>("Wait").IsEnabled=valid&&!busy;
        Show("Wait",!busy || !working);
        UI<Button>("Copy").IsEnabled=!busy && (selected!=null||removed);
        Show("Scan",!busy || !working);Show("Eject",!busy || !working);
        UI<Button>("Scan").IsEnabled=valid&&!busy;UI<Button>("Eject").IsEnabled=valid&&!busy;
        UI<Button>("CancelWait").IsEnabled=canStop;
        Show("CancelWait",busy && working);Show("BusyBar",busy);
        UI<Button>("CancelWait").Content=canStop?"停止等待":"正在处理，请稍候…";
    }
    internal void Clear(){
        UI<StackPanel>("Results").Children.Clear();
        Show("Recover",false);Show("Monitor",false);
        UI<ScrollViewer>("Scroll").ScrollToTop();
    }
    internal void Status(string state,string note,int kind=0){
        Txt("State",state);Txt("Note",note);Txt("Symbol",kind==1?"!":kind==2?"✓":"i");
        UI<TextBlock>("Note").ToolTip=note;
        UI<Border>("Callout").Background=ColorOf(kind==1?"#FFF4DF":kind==2?"#E2F6EE":"#EDF4FA");
        UI<Border>("Dot").Background=ColorOf(kind==1?"#B8670C":kind==2?"#077966":"#32698D");
    }
    internal void ListDevices(List<Device> devices,Device old,bool preserve) {
        changing=true;
        drives.ItemsSource=devices;
        Txt("Count",devices.Count.ToString());Show("Empty",devices.Count==0);
        Txt("Empty","暂无外接设备");
        Txt("Stamp",DateTime.Now.ToString("HH:mm:ss")+"  已刷新");
        Device next=old==null?null:devices.FirstOrDefault(x=>x.Key==old.Key);
        if(next==null && devices.Count==1 && old==null && !preserve)next=devices[0];
        drives.SelectedItem=next;
        changing=false;
        if(!preserve)Choose(next);
    }
    void Choose(Device item){
        selected=item;removed=false;Clear();ResetDesk(item);
        Txt("EjectText","安全弹出");
        bool empty=drives.Items.Count==0;
        Txt("Model",item==null?(empty?"等待连接":"选择要弹出的设备"):item.Model);
        UI<TextBlock>("Model").ToolTip=item==null?null:item.Tip;
        Txt("Meta",item==null?"":item.Detail+"   ·   "+item.Volumes);Show("Meta",item!=null);
        Show("LettersBox",item!=null);
        if(item==null){
            Txt("BlankTitle",empty?"接入移动硬盘或 U 盘":"请选择要弹出的设备");
            Txt("BlankNote",empty?"连接后会自动检测。也可以按 F5 刷新列表。":"对照左侧的型号和盘符选择一块硬盘。弹出时会一起移除它的所有分区。");
            Status(empty?"未检测到可弹出的外接存储":"请先选择一块硬盘",empty?"接入移动硬盘、移动固态硬盘或 U 盘后，列表会自动更新。也可以按 F5 刷新。":"对照左侧的型号和盘符。弹出操作会移除所选整块硬盘的所有分区。");
        }else{
            string labels=item.DisplayVolumes==""?item.LetterText:item.DisplayVolumes;
            Txt("Letters",labels);UI<TextBlock>("Letters").ToolTip=labels;
            if(item.Block!="")Status("当前设备受保护",item.Block,1);
            else {
                Status("已连接，尚未弹出","请先保存文件，等复制完成后再点“安全弹出”。工具将核对读写状态和设备身份。");
                Add("提示“设备正在使用”时",true);
                Add("点“查找占用”定位程序和文件，或在任务即将结束时选择“空闲后弹出”。");
            }
        }
        SetButtons();
    }
    void Add(string text,bool heading=false){
        var label=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=heading?13:12.5,
           FontWeight=heading?FontWeights.SemiBold:FontWeights.Normal,
           Foreground=ColorOf(heading?"#2F5060":"#546F7F"),LineHeight=20,Margin=new Thickness(0,heading?4:3,0,0)};
        UI<StackPanel>("Results").Children.Add(label);
    }
    internal void Results(Survey survey,bool only){
        if(only)Status(survey.Lines.Count==0?"没有找到可见的占用程序":"找到可能相关的程序",
            "这里只检查占用，硬盘仍连接。保存并关闭相关文件后，再点“安全弹出”。");
        if(survey.Event!="")Add("Windows 记录的阻止程序  ·  "+survey.Event,true);
        if(survey.Recover)Add("Everything 后台服务异常停止。可在下方恢复服务后重试。",true);
        lastSurvey=survey;
        if(survey.Lines.Count>0)BuildRows(survey);
        else if(!only && survey.Event=="")Add("没有查到明确的占用程序。",true);
        Add((survey.Partial?"部分程序未响应，扫描结果可能不完整。":"")+"部分系统进程不可见。可在资源监视器的 CPU 页，通过“关联的句柄”搜索盘符。");
        Show("Monitor",true);Show("Recover",survey.Recover);
    }
    static string Explain(Exception ex) {
        if(ex is InvalidOperationException || ex is OperationCanceledException)return ex.Message;
        if(ex is UnauthorizedAccessException)return "当前权限无法读取设备状态。请检查 Windows 管理服务或改用系统的安全删除功能。";
        if(ex is ManagementException)return "暂时无法读取 Windows 磁盘信息，请稍候刷新。"+ex.Message;
        return "未完成操作，请保持连接并刷新。"+ex.Message;
    }
    async void RefreshList() {
        if(busy)return;
        busy=true;working=false;SetButtons();
        var old=selected;
        try {
            var list=await Task.Run(()=>{var found=hw.List();if(hw is Hardware)Hardware.Labels(found);return found;});
            ListDevices(list,old,false);
        }catch(Exception ex){
            ListDevices(new List<Device>(),null,false);
            Txt("BlankTitle","暂时无法读取设备");Txt("BlankNote",Explain(ex));
            Txt("Empty","检测失败");Txt("Model","无法读取设备");Status("请刷新重试",Explain(ex),1);
        }finally{busy=false;SetButtons();if(delayed){delayed=false;deviceDelay.Start();}}
    }
    void Progress(string title,string msg){
        Win.Dispatcher.Invoke(new Action(()=>{
            if(title.Contains("请求 Windows")||title.Contains("确认设备已"))canStop=false;else canStop=true;
            SetButtons();Status(title,msg);
        }));
    }
    async void Run(bool eject,bool patient=false){
        if(busy || selected==null || selected.Block!="" || removed)return;
        var dev=selected;
        if(eject && (patient || dev.Multiple || drives.Items.Count>1) &&
           MessageBox.Show(Win,dev.Tip+"\n\n"+(patient?"最多等待 2 分钟，连续空闲 8 秒后会自动请求移除。请先保存文件，确认没有仍需继续的任务。\n\n":"")+"将弹出这块硬盘的所有分区。确定继续吗？","确认安全弹出",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        if(selected!=dev || busy)return;
        deviceDelay.Stop();busy=working=canStop=true;Clear();SetButtons();
        cts=new CancellationTokenSource();var token=cts.Token;
        DateTime when=DateTime.Now;lastSurvey=null;lastResult=null;
        Status("正在核对设备","请保持连接，检查期间无需操作。");
        bool pending=false;
        try{
            var flow=new Flow(hw,Thread.Sleep,Progress);
            if(eject){
                flow.Meter=x=>Win.Dispatcher.Invoke(new Action(()=>Meter(x)));
                var res=await Task.Run(()=>flow.Eject(dev,token,patient));
                lastResult=res;
                Status(res.Title,res.Note,res.Success?2:1);
                if(res.Success){
                    removed=true;selected=null;Show("Live",false);Show("Actions",false);
                    Txt("Foot","设备已从 Windows 移除。再次连接后可点击刷新。");
                    Add("所有分区均已移除",true);Add("已核对盘符和物理磁盘状态。");
                    var other=drives.Items.Cast<Device>().Where(z=>z.Key!=dev.Key).ToList();
                    ListDevices(other,null,true);
                    return;
                }
                Txt("EjectText","重试弹出");
                if(!res.Inspect)return;
                pending=true;
            } else await Task.Run(()=>flow.Verify(dev));
            canStop=true;SetButtons();
            if(!eject)Status("正在查找占用","正在核对打开的文件和磁盘连接，通常需要几秒钟。");
            else Add("正在查找占用程序…",true);
            UI<Button>("CancelWait").Content="停止扫描";
            var info=await Task.Run(()=>Owners.Find(dev,eject?when:DateTime.MinValue,token));
            Clear();Results(info,!eject);
        }catch(OperationCanceledException){
            Clear();Status("已停止，未确认弹出","请保持连接。需要时可以重新检查。",1);
        }catch(Exception ex){
            Clear();
            if(pending){Add("未完成占用扫描。"+Explain(ex)); Show("Monitor",true);}
            else Status(eject?"未确认安全弹出":"无法完成检查",Explain(ex),1);
        }finally{
            cts.Dispose();cts=null;busy=working=canStop=false;
            SetButtons();
            if(delayed && !removed && !eject)deviceDelay.Start();
            delayed=false;
        }
    }
    async void Recover(){
        if(busy || selected==null)return;
        if(MessageBox.Show(Win,"这会请求管理员权限，只启动已异常停止的 Everything 搜索服务。不会更改启动类型，也不会自动弹出硬盘。","恢复 Everything",MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        busy=true;SetButtons();
        try {
            bool ok=await Task.Run(()=>{
                if(!Hardware.CanRestore())return false;
                using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"sc.exe"),"start Everything"){
                    Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory})){
                    if(p==null || !p.WaitForExit(12000) || p.ExitCode!=0)return false;
                }
                for(int i=0;i<5;i++){
                    if(Hardware.Get("Win32_Service","State","Name='Everything'").Any(v=>(string)v["State"]=="Running"))return true;
                    Thread.Sleep(800);
                }
                return false;
            });
            Clear();Status(ok?"Everything 服务已恢复":"未确认服务已启动","请确认文件已保存，再尝试安全弹出。",ok?0:1);
        } catch{Status("未恢复服务","授权已取消或服务不可用。未弹出硬盘。",1);}
        finally{busy=false;SetButtons();}
    }
}
internal class Program {
    [STAThread] public static int Main(string[] args){
        if(args.Length>0)return args[0]=="--scan"?Owners.Worker(args):2;
        try {
            Directory.SetCurrentDirectory(Environment.SystemDirectory);
            var app=new Application();var ui=new PanelApp(new Hardware());ui.Start();
            return app.Run(ui.Win);
        }catch(Exception ex){MessageBox.Show("启动或运行失败。请勿直接拔线。\n"+ex.GetBaseException().Message,"轻退");return 1;}
    }
}
}
