// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Linq;
using System.Threading;
namespace Unplug {
internal partial class PanelApp {
    Survey lastSurvey;
    Outcome lastResult;
    Device lastDevice;
    Reading previous;
    bool sampleActive,actionBusy;
    readonly DispatcherTimer sampleTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1650)};
    void InitDesk(){
        Show("Blank",true);Show("Actions",false);Show("DeviceCard",false);Show("Panel",false);
        UI<Button>("Help").Click+=(s,e)=>MessageBox.Show(Win,
            "轻退  2.0 RC1     ·     Windows x64\n\n"+
            "1   先确认型号和盘符。弹出会移除所选物理硬盘的全部分区。\n\n"+
            "2   保存并关闭文件。普通弹出先检查 3 秒空闲。选择“空闲后弹出”会在等待结束前自动发起请求，等待中可取消。\n\n"+
            "3   设备被占用时点“查找占用”。程序列表仅供排查。可将资源管理器切回此电脑，或在确认后向普通应用发送关闭请求。\n\n"+
            "4   驱动或系统服务持续拒绝时，请保存工作，正常关机，等电脑完全关闭后拔线。不要强制卸载。\n\n"+
            "工具不联网。诊断摘要不包含路径、序列号、用户名或进程名。需要协助时可手动复制给服务人员。",
            "轻退  ·  使用说明",MessageBoxButton.OK,MessageBoxImage.Information);
        UI<Button>("Copy").Click+=(s,e)=>{
            try{Clipboard.SetText(Support.Report(lastDevice,lastResult,lastSurvey));
                UI<Button>("Copy").Content="摘要已复制";
                var delay=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
                delay.Tick+=(a,b)=>{delay.Stop();UI<Button>("Copy").Content="复制诊断摘要";};delay.Start();
            }catch{MessageBox.Show(Win,"剪贴板正忙，请稍后再试。","轻退");}
        };
        sampleTimer.Tick+=async(s,e)=>{
            if(sampleActive||busy||selected==null||removed||selected.Block!=""||Win.WindowState==WindowState.Minimized || !(hw is Hardware))return;
            sampleActive=true;var device=selected;
            try{var current=await Task.Run(()=>hw.Sample(device));if(selected==device&&!busy)Meter(current);}
            catch{if(selected==device&&!busy)Meter(null);}
            finally{sampleActive=false;}
        };
        Win.Loaded+=(s,e)=>sampleTimer.Start();
        Win.Closed+=(s,e)=>{sampleTimer.Stop();deviceDelay.Stop();};
    }
    internal void Meter(Reading value){
        string down="—",up="—",tag=value==null?"暂无数据":"正在采样";
        if(value!=null && previous!=null && value.Tick>previous.Tick && value.Frequency>0 && value.Read>=previous.Read && value.Write>=previous.Write){
            double dt=(double)(value.Tick-previous.Tick)/value.Frequency;
            down=Device.Capacity((ulong)((value.Read-previous.Read)/dt))+"/s";
            up=Device.Capacity((ulong)((value.Write-previous.Write)/dt))+"/s";
            tag=value.Same(previous)?"当前空闲":"有读写";
        }
        previous=value;Txt("ReadSpeed","读取    "+down);Txt("WriteSpeed","写入    "+up);Txt("Active",tag);
        UI<TextBlock>("Active").Foreground=ColorOf(tag=="有读写"?"#A25A17":"#187362");
    }
    void ResetDesk(Device d){
        previous=null;lastDevice=d;lastSurvey=null;lastResult=null;
        Show("Blank",d==null);Show("Panel",d!=null);Show("DeviceCard",d!=null);Show("Actions",d!=null);
        Txt("Foot","只有看到“已安全弹出”后才可以拔线。");
        if(d==null)return;
        Show("Live",d.Block=="");Txt("Capacity",d.VolumeTotal==0?"":d.Space);
        Show("Storage",d.VolumeTotal!=0);UI<ProgressBar>("Storage").Value=d.Used;
        Txt("ReadSpeed","读取    —");Txt("WriteSpeed","写入    —");Txt("Active","正在采样");
    }
    void BuildRows(Survey survey){
        var groups=survey.Lines.Select(Connection.Read).Where(c=>c!=null).GroupBy(c=>new{c.Id,c.At,c.Name}).ToList();
        Add("当前连接   ·   "+groups.Count+" 个程序，可能并未阻止弹出",true);
        foreach(var group in groups){
            var c=group.First();
            var panel=new StackPanel{Margin=new Thickness(11,9,11,9)};
            var box=new Border{Background=ColorOf("#F4F7FA"),CornerRadius=new CornerRadius(8),Margin=new Thickness(0,6,6,2),Child=panel};
            var head=new DockPanel{LastChildFill=true};
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            DockPanel.SetDock(buttons,Dock.Right);head.Children.Add(buttons);
            var label=new TextBlock{Text=c.Name+"   ·   PID "+c.Id,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
            head.Children.Add(label);panel.Children.Add(head);
            if(c.Explorer)buttons.Children.Add(Command("移开文件夹",()=>MoveFolders()));
            else if(c.Act("test")){
                buttons.Children.Add(Command("定位窗口",()=>{if(!c.Act("focus"))MessageBox.Show(Win,"窗口已变化，请从任务栏切换或重新检查。","轻退");}));
                if(c.MayClose)buttons.Children.Add(Command("请求关闭",()=>CloseWindow(c)));
            }
            var paths=String.Join("\n",group.Select(v=>v.Path).Distinct());
            var info=new TextBlock{Text=c.Path+(group.Count()>1?"  等 "+group.Count()+" 项":""),ToolTip=paths,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=ColorOf("#28635D"),Margin=new Thickness(0,5,0,1),FontSize=12};
            panel.Children.Add(info);
            panel.Children.Add(new TextBlock{Text=c.Advice,Foreground=ColorOf("#547080"),FontSize=12,TextWrapping=TextWrapping.Wrap,LineHeight=19,Margin=new Thickness(0,3,0,0)});
            UI<StackPanel>("Results").Children.Add(box);
        }
    }
    Button Command(string text,Action fn){
        var b=new Button{Content=text,Height=28,FontSize=12,Padding=new Thickness(8,2,8,2),Margin=new Thickness(5,0,0,0)};
        b.Click+=(s,e)=>{if(!busy && selected!=null && !removed && !actionBusy)fn();};return b;
    }
    async void CloseWindow(Connection c){
        var d=selected;
        if(MessageBox.Show(Win,"将向 "+c.Name+" 的主窗口发送普通关闭请求。这个窗口可能还包含其他文档，请先保存所有工作。应用可以拒绝关闭。\n\n确定继续吗？","请求关闭应用",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK||selected!=d||busy)return;
        actionBusy=busy=true;SetButtons();
        try{
            Status("重新核对占用","正在确认进程和磁盘连接，未强制关闭任何程序。");
            var result=await Task.Run(()=>Owners.Find(d,DateTime.MinValue,CancellationToken.None));
            bool same=result.Lines.Select(Connection.Read).Any(x=>x!=null && x.Id==c.Id && x.At==c.At && x.Name==c.Name);
            if(same && c.Act("close"))Status("已请求关闭","请处理应用中的保存提示，确认关闭后再尝试弹出。");
            else Status("未发送关闭请求","原连接已消失、无法验证或窗口受保护。请重新扫描。",1);
        }catch{Status("无法确认应用状态","未强制关闭任何应用。请自行保存后关闭相关文件。",1);}
        finally{actionBusy=busy=false;SetButtons();}
    }
    async void MoveFolders(){
        var d=selected;
        if(MessageBox.Show(Win,"将尝试把资源管理器中浏览 "+d.LetterText+" 的文件夹切换到“此电脑”。其他应用不会关闭。请先确认没有正在复制的文件。\n\n确定继续吗？","移开文件夹",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK || selected!=d || busy)return;
        actionBusy=busy=true;SetButtons();
        try{
            int n=await Support.MoveAway(d);
            Status(n>0?"已请求移开 "+n+" 个文件夹":"未找到可移开的文件夹","请检查资源管理器其他标签页，按 Alt + P 关闭已开启的预览窗格，再重试弹出。");
        }catch{Status("未能切换文件夹","请手动将相关的文件夹窗口切换到“此电脑”。",1);}
        finally{actionBusy=busy=false;SetButtons();}
    }
}
}
