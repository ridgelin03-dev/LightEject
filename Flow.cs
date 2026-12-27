// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Diagnostics;
namespace Unplug {
internal class Outcome {
    internal bool Success,Inspect;
    internal uint Code,Reason;
    internal string Category="检查未完成";
    internal string Title,Note;
    internal Outcome(string title,string note,bool inspect=false,bool success=false){Title=title;Note=note;Inspect=inspect;Success=success;}
}
internal sealed class Flow {
    readonly IHardware hw;
    readonly Action<int> pause;
    readonly Action<string,string> report;
    internal Flow(IHardware h,Action<int> wait,Action<string,string> say){hw=h;pause=wait;report=say;}
    internal Device Verify(Device chosen) {
        if(chosen==null || chosen.Block!="" || String.IsNullOrEmpty(chosen.Id) || String.IsNullOrEmpty(chosen.Parent))
            throw new InvalidOperationException("当前设备无法单独安全弹出。");
        var matches=hw.List().Where(x=>x.Key==chosen.Key && x.Block=="").ToArray();
        if(matches.Length!=1)throw new InvalidOperationException("设备、盘符或分区已变化，请刷新后重新选择。");
        return matches[0];
    }
    internal Action<Reading> Meter;
    internal Outcome Eject(Device chosen,CancellationToken token,bool patient=false) {
        var clock=Stopwatch.StartNew();
        token.ThrowIfCancellationRequested();
        var dev=Verify(chosen);
        int tries=patient?5:2,checks=patient?115:11,required=patient?8:3;
        for(int attempt=1;attempt<=tries;attempt++){
            Reading old=null;int quiet=0;
            report("正在检查读写","等待整块硬盘连续空闲 "+required+" 秒。请保持连接。");
            for(int i=0;i<checks;i++) {
                token.ThrowIfCancellationRequested();
                if(patient && clock.Elapsed.TotalSeconds>120)return TimeoutResult();
                if(patient && i!=0 && i%9==0)dev=Verify(chosen);
                var r=hw.Sample(dev);
                if(r==null)return new Outcome("无法读取磁盘活动","请刷新后重试，或使用任务栏中的“安全删除硬件”。未确认弹出，请勿拔线。",true){Category="计数器不可用"};
                if(Meter!=null)Meter(r);
                if(old!=null && (r.Read<old.Read || r.Write<old.Write || (old.Tick!=0 && r.Tick<=old.Tick)))
                    return new Outcome("采样中断","硬盘可能已重新连接，或读写计数未更新。请刷新后重试。"){Category="采样中断"};
                quiet=r.Same(old)?quiet+1:0;
                if(quiet>=required)break;
                if(old!=null && quiet==0)report("硬盘仍在读写","等待复制、备份或同步完成。"+(patient?"剩余 "+Math.Max(0,120-(int)clock.Elapsed.TotalSeconds)+" 秒。":"请勿拔线。"));
                if(quiet>0)report("正在确认硬盘空闲","已连续空闲 "+quiet+" / "+required+" 秒。请保持连接。");
                old=r;
                if(i<checks-1)pause(1050);
            }
            if(quiet<required)return patient?TimeoutResult():new Outcome("硬盘仍有读写，请先别拔线","等复制或同步结束。如果需要多等一会儿，可以选“空闲后弹出”。",true){Category="读写繁忙"};
            token.ThrowIfCancellationRequested();
            dev=Verify(chosen);
            var last=hw.Sample(dev);
            if(last==null || !last.Same(old))return new Outcome("读写状态发生变化","硬盘恢复了读写。请等硬盘停止读写后重试。",true){Category="恢复读写"};
            if(patient && clock.Elapsed.TotalSeconds>120)return TimeoutResult();
            token.ThrowIfCancellationRequested();
            report("正在请求 Windows 安全弹出","系统正在检查占用，请勿拔线。");
            token.ThrowIfCancellationRequested();
            var result=hw.Request(dev);
            if(result.Code==0){
                report("正在确认设备已移除","正在核对物理硬盘和所有盘符。请保持连接。");
                for(int i=0;i<8;i++){
                    pause(850);
                    if(hw.Gone(dev))return new Outcome("已安全弹出，可以拔线",dev.Model+"  "+dev.LetterText+"  已从 Windows 移除。",false,true){Category="已确认移除"};
                }
                return new Outcome("尚未确认安全移除","Windows 已接受请求，但设备仍有挂载记录。请保持连接并刷新列表。");
            }
            if(attempt<tries && result.Code==23 && (result.Reason==2 || result.Reason==5)){
                for(int i=7;i>0;i--){
                    token.ThrowIfCancellationRequested();
                    if(patient && clock.Elapsed.TotalSeconds>=120)return TimeoutResult();
                    report("设备暂时被占用","请保存并关闭盘上的文件。"+i+" 秒后重试（"+(attempt+1)+" / "+tries+"）。");
                    pause(1000);
                }
                token.ThrowIfCancellationRequested();
                dev=Verify(chosen);continue;
            }
            return Rejected(result);
        }
        return new Outcome("未确认弹出","请保持连接。");
    }
    static Outcome TimeoutResult(){return new Outcome("等待已结束，硬盘仍连接","请确认后台任务已完成，然后手动重试。",true){Category="等待超时"};}
    internal static Outcome Rejected(Reply r) {
        string category="系统未允许移除",m="请查看占用记录。保存工作后仍无法移除时，可正常关机，待电脑完全关闭后再拔线。";
        string who=Regex.Replace(r.Text??"",@"[\r\n\t]"," ").Trim();
        if(who.Length>64)who=who.Substring(0,64)+"…";
        if(r.Code==51||r.Reason==12){category="权限不足";m="请使用 Windows 任务栏的“安全删除硬件”，或联系设备管理员。";}
        else if(r.Code==23)switch(r.Reason){
            case 1:case 11:category="旧版设备或驱动";m="请使用厂商的移除工具。若仍失败，请保存工作，正常关机后再拔线。";break;
            case 2:category="正在关闭文件";m="应用还在保存或释放文件。请稍等，或选择“空闲后弹出”。";break;
            case 3:category="应用阻止了弹出";m="Windows 提示与应用 "+who+" 有关。请先保存文件，再正常关闭相关窗口。";break;
            case 4:category="后台服务阻止了弹出";m="相关服务为 "+who+"。请从对应应用暂停同步或备份，避免直接停止系统服务。";break;
            case 5:category="文件或磁盘仍被占用";m="查看下方的连接，关闭相关文件或预览。系统可能无法列出所有占用。";break;
            case 6:category="关联设备尚未释放";m="请检查同一硬盘盒的其他磁盘和分区，停止相关任务后，用系统托盘安全移除。";break;
            case 7:category="驱动阻止了弹出";m="请等待磁盘工具、备份或加密软件完成操作，再尝试系统安全移除。仍失败请正常关机后拔线。";break;
            case 8:case 10:category="此设备不支持单独弹出";m="使用 Windows 任务栏的安全删除功能或设备厂商工具。请勿强制卸载。";break;
            case 9:category="系统报告供电不足";m="请保持连接并保存工作，正常关机后再检查供电、线缆和集线器。";break;
            case 13:category="设备状态已变化";m="未能确认安全弹出。请刷新列表，检查系统是否仍能检测到这块硬盘。";break;
        }
        return new Outcome(category,m+"  ("+r.Code+" / "+r.Reason+")",true){Code=r.Code,Reason=r.Reason,Category=category};
    }
}
}
