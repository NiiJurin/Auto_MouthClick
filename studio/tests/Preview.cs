using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MouseMacro {
    public static class Preview {
        public static int Run(Application app,string[] args) {
            U.Theme(false);
            bool live=args.Contains("--live");
            var db=new Library();db.Ensure();
            var store=new Store(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-profile"));
            var main=new Studio(store,db,!live){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual};
            main.Title="Mouse Macro Studio Preview";
            if(!live){main.Left=-8500;main.Top=-8500;main.Width=1196;main.Height=794;}
            else {main.Left=65;main.Top=50;}
            bool started=false;
            main.ContentRendered+=async delegate{
                if(started)return;
                started=true;
                try {
                    if(live) {
                        OS.SetWindowPos(new WindowInteropHelper(main).Handle,new IntPtr(1),0,0,0,0,0x13);
                        Console.WriteLine("PREVIEW READY "+OS.Mine);
                        await Task.Delay(TimeSpan.FromMinutes(4));
                        if(main.IsVisible)main.Close();
                    } else {
                        await main.RenderExamples();main.Close();
                    }
                } catch(Exception e){Console.WriteLine(e.ToString());app.Shutdown(1);}
            };
            return app.Run(main);
        }
    }
    public sealed partial class Studio {
        async Task Screenshot(string name) {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            UpdateLayout();
            var dims=root.RenderSize;
            var image=new RenderTargetBitmap((int)dims.Width,(int)dims.Height,96,96,PixelFormats.Pbgra32);
            image.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-"+name+".png"))) png.Save(stream);
            Console.WriteLine("{0} {1}x{2}",name,image.PixelWidth,image.PixelHeight);
        }
        static string Star() {
            using(var img=new System.Drawing.Bitmap(48,48))
            using(var g=System.Drawing.Graphics.FromImage(img)) {
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.FromArgb(16,114,105));
                var points=new System.Drawing.PointF[10];
                for(int i=0;i<10;i++) {
                    double angle=Math.PI*(i*0.2-0.5);
                    float r=i%2==0?19:9;
                    points[i]=new System.Drawing.PointF(24+(float)Math.Cos(angle)*r,24+(float)Math.Sin(angle)*r);
                }
                using(var brush=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255,201,90)))g.FillPolygon(brush,points);
                return IconFinder.Crop(img,new Pt(24,24),48);
            }
        }
        internal async Task RenderExamples() {
            var guide=new PickGuide(40);
            guide.PointAt(new Pt(-8000,-8000),4,"F4");
            var handle=new WindowInteropHelper(guide).Handle;
            if((OS.GetWindowLong(handle,-20)&0x08000020)!=0x08000020 || OS.GetForegroundWindow()==handle)
                throw new Exception("Guide intercepts input");
            guide.Close();
            await Screenshot("empty");
            var a=new Target{Path="MouseMacroStudio.exe",Title=Practice.First};
            var b=new Target{Path="MouseMacroStudio.exe",Title=Practice.Second};
            db.Targets.Add(a);db.Targets.Add(b);
            Active.Name="星を集める";Active.Memo="練習用の 2 画面を往復";
            var press=new Step{Action="invoke",TargetId=a.Id,Label=Practice.ButtonName,Kind=50000,Delay=400};
            Active.Steps.Add(new Step{Action="text",TargetId=a.Id,Label=Practice.Field,Text=Practice.Example,Kind=50004});
            Active.Steps.Add(press);
            Active.Steps.Add(new Step{Action="image",Picture=Star(),TargetId=b.Id,Delay=550,Interval=650,Times=3,Threshold=93,ImageWait=3000});
            var again=press.Copy();again.Delay=450;Active.Steps.Add(again);
            var other=new Macro{Name="連続クリック",Steps=new List<Step>{
                new Step{Action="point",X=108,Y=148,Width=384,Height=282,Dpi=96,TargetId=b.Id,Times=5,Interval=300},
                new Step{Action="delay",Delay=1200}}};
            db.Macros.Add(other);
            db.Macros.Add(new Macro{Name="フォーム入力",Steps=Active.Steps.Take(2).Select(s=>s.Copy()).ToList()});
            db.Macros.Add(new Macro{Name="マイマクロ"});
            selected=2;SetStatus("準備完了。「再生」で文字入力、ボタン、移動する星の順に試せます。");
            SaveState("保存済み","Faint");Build();
            await Screenshot("active");
            CopyRow();if(Length!=5)throw new Exception("copy");
            DeleteRow();if(Length!=4)throw new Exception("delete");
            Restore(false);if(Length!=5)throw new Exception("undo");
            Restore(true);if(Length!=4)throw new Exception("redo");
            Move(1,0);if(Active.Steps[0].Action!="invoke")throw new Exception("move");
            Restore(false);
            SetStatus("準備完了");selected=0;U.Theme(true);Build();
            await Screenshot("dark");
            db.Playlist.Add(new PlaylistRow{MacroId=Active.Id,Loops=3});
            db.Playlist.Add(new PlaylistRow{MacroId=other.Id,Loops=2});
            db.PlaylistMode=true;selectedList=0;Build();
            await Screenshot("playlist");
            Width=924;Height=592;U.Theme(false);db.PlaylistMode=false;selected=2;Build();
            await Screenshot("narrow");
            db.Current=db.Macros.Last().Id;Build();
            await Screenshot("small");
        }
    }
}
