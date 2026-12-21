using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MouseMacro {
    // Position guide for setup only. The crop is specified in physical client pixels.
    internal sealed class PickGuide : Window {
        readonly IntPtr handle;
        readonly Border frame;
        readonly TextBlock caption;
        readonly Border chip;
        readonly int edge;
        const double Mid=99;
        public PickGuide(int size) {
            edge=size;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;Background=Brushes.Transparent;
            Topmost=true;ShowInTaskbar=false;ShowActivated=false;Focusable=false;IsHitTestVisible=false;
            WindowStartupLocation=WindowStartupLocation.Manual;Width=198;Height=198;
            var panel=new Canvas{Width=Width,Height=Height};
            frame=new Border{BorderBrush=U.Brush("#28D7B1"),BorderThickness=new Thickness(2),
                CornerRadius=new CornerRadius(edge==0?13:3),
                Child=new Border{BorderBrush=U.Brush("#193938"),BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(edge==0?11:1)}};
            caption=U.T("",12.5,"#FFFFFF",true);caption.TextAlignment=TextAlignment.Center;
            chip=U.Box(caption,"#113C39",12,"#4ED9B8",7,5);chip.Width=180;
            panel.Children.Add(frame);panel.Children.Add(chip);Content=panel;
            handle=new WindowInteropHelper(this).EnsureHandle();
            OS.SetWindowLong(handle,-20,OS.GetWindowLong(handle,-20)|0x08000000|0x20|0x80);
        }
        public void PointAt(Pt p,int seconds,string stop) {
            double scale=OS.GetDpiForWindow(handle)/96d;
            int mid=(int)Math.Round(Mid*scale);
            OS.SetWindowPos(handle,new IntPtr(-1),p.X-mid,p.Y-mid,0,0,0x11);
            if(!IsVisible)Show();
            scale=OS.GetDpiForWindow(handle)/96d;mid=(int)Math.Round(Mid*scale);
            var work=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X,p.Y)).WorkingArea;
            double radius=edge==0?12:edge/(2*scale)+3;
            frame.Width=frame.Height=radius*2;
            Canvas.SetLeft(frame,Mid-radius);Canvas.SetTop(frame,Mid-radius);
            caption.Text=(edge==0?"位置":edge+" px")+"  ·  "+seconds+" 秒後  ·  "+stop+" で中止";
            Canvas.SetLeft(chip,Math.Min(Mid+(work.Right-p.X)/scale-181,Math.Max(9,Mid+(work.Left-p.X)/scale)));
            Canvas.SetTop(chip,p.Y+(radius+42)*scale<=work.Bottom?Mid+radius+7:Mid-radius-38);
            OS.SetWindowPos(handle,new IntPtr(-1),p.X-mid,p.Y-mid,0,0,0x51);
        }
    }
    // A display-only tool window. The real pointer position is never set.
    internal sealed class Pointer : Window {
        readonly DispatcherTimer expiry=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(310)};
        readonly IntPtr handle;
        public Pointer() {
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
            Topmost=true;ShowInTaskbar=false;ShowActivated=false;Focusable=false;IsHitTestVisible=false;
            Width=36;Height=36;WindowStartupLocation=WindowStartupLocation.Manual;
            var c=new Canvas{Width=36,Height=36};
            c.Children.Add(new Ellipse{Width=36,Height=36,Fill=new RadialGradientBrush(
                Color.FromArgb(194,96,99,248),Color.FromArgb(0,161,119,254))});
            var fill=new LinearGradientBrush();
            fill.StartPoint=new Point(0,0);fill.EndPoint=new Point(.85,1);
            fill.GradientStops.Add(new GradientStop(Color.FromRgb(0,202,253),0));
            fill.GradientStops.Add(new GradientStop(Color.FromRgb(132,101,251),.54));
            fill.GradientStops.Add(new GradientStop(Color.FromRgb(255,133,219),1));
            c.Children.Add(new Path{Data=Geometry.Parse("M7,10 Q6,6 10,7 L26.7,13.4 Q31,15.3 27,17.7 L21.6,19.9 Q20.5,20.3 20,21.5 L17.7,27 Q15.5,31.2 13.4,26.7 Z"),
                Fill=fill,Stroke=Brushes.White,StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round});
            Content=c;
            handle=new WindowInteropHelper(this).EnsureHandle();
            OS.SetWindowLong(handle,-20,OS.GetWindowLong(handle,-20)|0x08000000|0x20|0x80);
            expiry.Tick+=delegate{Clear();};
        }
        public void Indicate(Pt pt) {
            expiry.Stop();
            int offset=(int)Math.Round(7.0*OS.GetDpiForWindow(handle)/96);
            OS.SetWindowPos(handle,new IntPtr(-1),pt.X-offset,pt.Y-offset,0,0,0x11);
            if(!IsVisible) Show();
            OS.SetWindowPos(handle,new IntPtr(-1),pt.X-offset,pt.Y-offset,0,0,0x51);
            expiry.Start();
        }
        public void Clear(){expiry.Stop();Hide();}
    }
}
