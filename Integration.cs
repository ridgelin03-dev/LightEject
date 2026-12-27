// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Windows.Threading;
using System.IO;
using System.Diagnostics;
using System.Linq;
namespace Unplug {
class Integration {
    [STAThread]static int Main(string[] args){
        try{
            var lib=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var hw=Activator.CreateInstance(lib.GetType("Unplug.Hardware"),true);
            var type=lib.GetType("Unplug.PanelApp");
            var ui=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new[]{hw},null);
            var window=(Window)type.GetField("Win",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
            Func<string,Button> btn=s=>(Button)window.FindName(s);
            Func<string,string> label=s=>((TextBlock)window.FindName(s)).Text;
            var refresh=btn("Refresh");var drives=(ListBox)window.FindName("Drives");
            Action<string> click=key=>{
                if(key!="Scan" && key!="Refresh")throw new Exception("read only");
                btn(key).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(160)};
                var time=Stopwatch.StartNew();timer.Tick+=(s,e)=>{if(refresh.IsEnabled || time.ElapsedMilliseconds>30000)frame.Continue=false;};
                timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
                if(!refresh.IsEnabled)throw new Exception("timeout");
                Console.WriteLine("{0} {1} ms: {2} ({3} disks)",key,time.ElapsedMilliseconds,label("State"),drives.Items.Count);
            };
            click("Refresh");
            if(drives.Items.Count>0) {
                var index=0;
                foreach(var item in drives.Items){
                    drives.SelectedIndex=index++;
                    Console.WriteLine(label("Model")+" "+label("Meta")+" "+label("Letters").Split(' ')[0]+" login="+btn("Scan").IsEnabled);
                    if(!btn("Scan").IsEnabled)continue;
                    click("Scan");
                    var stack=(StackPanel)window.FindName("Results");
                    int hits=stack.Children.OfType<Border>().Count();
                    Console.WriteLine("Scan output: "+hits+" matches. Tips="+stack.Children.Count);
                    if(!label("State").Contains("找到") || stack.Children.Count==0)throw new Exception("scan failed");
                    break;
                }
            }
            if(label("Model")=="无法读取设备")throw new Exception("device listing failed");
            app.Shutdown();return 0;
        }catch(Exception e){Console.WriteLine(e.GetBaseException().Message);return 1;}
    }
}
}
