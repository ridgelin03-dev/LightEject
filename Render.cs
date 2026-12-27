// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Collections.Generic;
using System.IO;
namespace Unplug {
class Render {
 [STAThread]static void Main(){
    var app=new Application();var p=new PanelApp(new Hardware());
    var a=new Device{Id="sample1",Model="Portable SSD",Number=2,Bus="USB / UASP",Size=1000200000000,Volumes="1 个分区",DisplayVolumes="F:   工作备份   ·   NTFS",VolumeTotal=1000000000000,VolumeFree=394000000000};
    var b=new Device{Id="sample2",Model="Travel Drive",Number=3,Bus="USB",Size=2000400000000,Volumes="2 个分区"};
    a.Letters.Add("F:");b.Letters.AddRange(new[]{"G:","H:"});
    p.ListDevices(new List<Device>{a,b},a,false);
    p.Meter(new Reading{Read=1312,Write=810,Tick=1,Frequency=1});p.Meter(new Reading{Read=1312,Write=810,Tick=2,Frequency=1});Save(p,"connected");
    p.Clear();p.Status("文件或磁盘仍被占用","请先保存文件并关闭相关窗口，等写入完成后再尝试弹出。",1);
    p.Results(new Survey{Lines=new List<string>{@"111|0|explorer|F:\项目资料",@"122|0|Everything|F:  磁盘连接"}},false);Save(p,"occupied");
    p.ListDevices(new List<Device>(),null,false);Save(p,"empty");
    app.Shutdown();
 }
 static void Save(PanelApp p,string file) {
   p.UI<TextBlock>("Stamp").Text="界面演示";
   var host=(FrameworkElement)p.Win.Content;host.Width=918;host.Height=629;var size=new Size(918,629);host.Measure(size);host.Arrange(new Rect(size));host.UpdateLayout();
   var bmp=new RenderTargetBitmap(1377,944,144,144,PixelFormats.Pbgra32);var vis=new DrawingVisual();
   using(var g=vis.RenderOpen()){g.DrawRectangle(p.Win.Background,null,new Rect(size));g.DrawRectangle(new VisualBrush(host),null,new Rect(size));}
   bmp.Render(vis);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create(file+".png"))png.Save(fs);
 }
}
}
