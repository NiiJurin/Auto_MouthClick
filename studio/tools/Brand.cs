using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;

class Brand {
    static void Main(string[] args) {
        int[] sizes={16,24,32,48,64,128,256};
        var icons=new List<byte[]>();
        foreach(var n in sizes) using(var bmp=new Bitmap(n,n,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(bmp)) using(var ms=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/64f,n/64f);
            using(var shape=new GraphicsPath()) {
                shape.AddArc(1,1,30,30,180,90);shape.AddArc(33,1,30,30,270,90);
                shape.AddArc(33,33,30,30,0,90);shape.AddArc(1,33,30,30,90,90);shape.CloseFigure();
                using(var fill=new LinearGradientBrush(new Point(6,4),new Point(54,60),Color.FromArgb(21,163,134),Color.FromArgb(4,97,92)))
                    g.FillPath(fill,shape);
            }
            using(var line=new Pen(Color.FromArgb(255,189,246,223),3)){
                line.StartCap=LineCap.Round;line.EndCap=LineCap.Round;
                g.DrawLine(line,28,16,28,10);g.DrawLine(line,36,19,41,14);g.DrawLine(line,15,28,9,28);
                g.DrawLine(line,18,18,14,14);
            }
            g.FillPolygon(Brushes.White,new Point[]{new Point(21,21),new Point(53,32),new Point(40,37),
                new Point(50,47),new Point(45,52),new Point(35,42),new Point(31,54)});
            bmp.Save(ms,ImageFormat.Png);icons.Add(ms.ToArray());
        }
        using(var bw=new BinaryWriter(File.Create(args[0]))) {
            bw.Write((short)0);bw.Write((short)1);bw.Write((short)sizes.Length);
            int start=6+sizes.Length*16;
            for(int k=0;k<sizes.Length;k++) {
                bw.Write((byte)sizes[k]);bw.Write((byte)sizes[k]);bw.Write((short)0);
                bw.Write((short)1);bw.Write((short)32);bw.Write(icons[k].Length);bw.Write(start);start+=icons[k].Length;
            }
            foreach(var icon in icons)bw.Write(icon);
        }
    }
}
