// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Collections.Generic;
namespace Unplug {
class IconMaker {
  static void Main(){
    int[] sizes={16,24,32,48,64,128,256};
    var images=new List<byte[]>();
    foreach(int s in sizes)using(var b=new Bitmap(s,s))using(var g=Graphics.FromImage(b))using(var shape=new GraphicsPath())using(var stream=new MemoryStream()){
        g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(s/64f,s/64f);
        shape.AddArc(2,2,28,28,180,90);shape.AddArc(34,2,28,28,270,90);shape.AddArc(34,34,28,28,0,90);shape.AddArc(2,34,28,28,90,90);shape.CloseFigure();
        using(var brush=new LinearGradientBrush(new Rectangle(0,0,64,64),Color.FromArgb(13,158,135),Color.FromArgb(4,96,86),65f))g.FillPath(brush,shape);
        g.FillPolygon(Brushes.White,new Point[]{new Point(15,36),new Point(32,15),new Point(49,36)});
        g.FillRectangle(Brushes.White,15,42,34,6);
        b.Save(stream,ImageFormat.Png);images.Add(stream.ToArray());
    }
    using(var w=new BinaryWriter(File.Create("app.ico"))){
       w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);int offset=6+16*sizes.Length;
       for(int i=0;i<sizes.Length;i++){
         w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((short)0);w.Write((short)1);w.Write((short)32);w.Write(images[i].Length);w.Write(offset);offset+=images[i].Length;
       }
       foreach(var bytes in images)w.Write(bytes);
    }
  }
}
}
