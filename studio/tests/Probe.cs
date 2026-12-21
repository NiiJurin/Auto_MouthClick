using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Drawing;

namespace MouseMacro {
    class Probe {
        static void Require(bool test,string msg) {if(!test)throw new Exception(msg);}
        [STAThread]
        static int Main(string[] args) {
            OS.SetThreadDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            if(args.Length>0 && args[0]=="--practice") {
                Application.Run(new Practice(args[1]=="1",true,int.Parse(args[2])));return 0;
            }
            try {Task.Run(()=>Run(args)).GetAwaiter().GetResult();return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
        static async Task Run(string[] args) {
            if(args.Contains("--offline")) {Offline();return;}
            var exe=args.Length==1?Path.GetFullPath(args[0]):Application.ExecutablePath;
            using(var demo=new SandboxDemo(exe,true)) {
                await demo.Open();
                var db=new Library(); db.Ensure();
                var pins=new Bindings();
                var sample=demo.Steps(db,pins);
                using(var img=IconFinder.Capture(demo.B,CancellationToken.None))
                using(var crop=IconFinder.Decode(sample[2].Picture)){
                    Console.WriteLine("Client {0}x{1} center {2} cropped {3} class {4}",img.Width,img.Height,
                        img.GetPixel(Practice.IconX,Practice.IconY),crop.GetPixel(24,24),OS.ClassName(demo.B.H));
                    if (Environment.GetEnvironmentVariable("STUDIO_PROBE")=="images") {
                        img.Save("build/practice-full.png",System.Drawing.Imaging.ImageFormat.Png);
                        crop.Save("build/practice-icon.png",System.Drawing.Imaging.ImageFormat.Png);
                        using (var again=IconFinder.Capture(demo.B,CancellationToken.None))
                            again.Save("build/practice-next.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                Console.WriteLine("Practice A/B matched. UIA, image template OK.");
                int clean=0;
                for(int i=0;i<20;i++) using(var pic=IconFinder.Capture(demo.B,CancellationToken.None)) {
                    if(pic.GetPixel(Practice.IconX,Practice.IconY).R==255) clean++;
                }
                Console.WriteLine("Star in "+clean+"/20 frames");
                var input=OS.InputTick();
                var fg=OS.GetForegroundWindow();
                var clipboard=OS.GetClipboardSequenceNumber();
                Pt before,after;OS.GetCursorPos(out before);
                db.Active.Steps=sample;
                var cts=new CancellationTokenSource();
                foreach(bool check in new[]{true,false}) {
                    var plan=Plan.Build(db,false,-1,false,check);
                    var player=new Player(plan,pins,cts.Token,check);
                    player.Progress=note=>Console.WriteLine("{0}/{1} {2}",note.Done,note.Total,note.Detail);
                    var report=player.Run();
                    Console.WriteLine("{0}   {1}   {2}/{3}  {4} ms", report.State,report.Note,report.Completed,report.Total,report.Duration);
                    Require(report.Completed==plan.Total && report.State==(check?"確認済み":"実行済み"),"Macro did not finish");
                    Require((int)Practice.GetProp(demo.A.H,"MacroMatched")== (check?0:1),"text mismatch");
                    Require((int)Practice.GetProp(demo.A.H,"MacroApplied")== (check?0:2),"button mismatch");
                    Require((int)Practice.GetProp(demo.B.H,"MacroHits")== (check?0:3),"moving icon count mismatch");
                }
                var b=OS.Client(demo.B.H);
                Step point=new Step{X=Practice.NextX,Y=Practice.IconY,Width=b.Width,Height=b.Height,
                    Dpi=(int)OS.GetDpiForWindow(demo.B.H),TargetId=sample[2].TargetId,ChildClass=demo.B.Info.Class};
                var right=point.Copy(); right.Mouse="right";
                var middle=point.Copy(); middle.Mouse="middle";
                db.Active.Steps=new List<Step>{point,right,middle};
                var run=new Player(Plan.Build(db,false),pins,cts.Token,false).Run();
                Console.WriteLine("Direct client messages: "+run.State+"  "+run.Note);
                Require(run.State=="実行済み" && (int)Practice.GetProp(demo.B.H,"MacroHits")==4 &&
                    (int)Practice.GetProp(demo.B.H,"MacroRight")==1 && (int)Practice.GetProp(demo.B.H,"MacroMiddle")==1,"direct clicks");
                var search=sample[2].Copy();search.Delay=0;search.Times=1;search.ImageWait=180;
                db.Active.Steps=new List<Step>{search};
                var missing=new Player(Plan.Build(db,false),pins,cts.Token,false).Run();
                Require(missing.Completed==0 && missing.State=="中断" && missing.Note.Contains("時間切れ") &&
                    (int)Practice.GetProp(demo.B.H,"MacroHits")==4,"missing icon was clicked or did not time out: "+missing.Note);
                search.ImageWait=2700;
                var pending=new Player(Plan.Build(db,false),pins,cts.Token,false).Run();
                Require(pending.Completed==1 && pending.State=="実行済み" && (int)Practice.GetProp(demo.B.H,"MacroHits")==5,
                    "delayed icon missing or clicked twice: "+pending.Note);
                Console.WriteLine("PASS image timeout and delayed appearance ({0} ms, {1} ms)",missing.Duration,pending.Duration);
                using(var lease=new Lease(demo.B,false)) {
                    var conflict=new Player(Plan.Build(db,false),pins,cts.Token,false).Run();
                    Require(conflict.State=="中断" && conflict.Note.Contains("使用中") && (int)Practice.GetProp(demo.B.H,"MacroHits")==5,"lease");
                }
                var inspect=sample[1].Copy(); inspect.Action="wait";inspect.Timeout=250;inspect.Delay=0;
                db.Active.Steps=new List<Step>{inspect};
                var appeared=new Player(Plan.Build(db,false),pins,cts.Token,false).Run();
                Require(appeared.State=="実行済み" && (int)Practice.GetProp(demo.A.H,"MacroApplied")==2,"wait must not click");
                inspect.Label+=" unavailable";
                var absent=new Player(Plan.Build(db,false),pins,cts.Token,false).Run();
                Require(absent.State=="中断" && absent.Completed==0 && (int)Practice.GetProp(demo.A.H,"MacroApplied")==2,"unavailable wait");
                db.Active.Steps=new List<Step>{point};
                db.Active.Steps[0].Width++;
                var stop=new Player(Plan.Build(db,false),pins,cts.Token,false).Run();
                Require(stop.Completed==0 && stop.State=="中断","size change blocked");
                var wait=new Step{Action="delay",Delay=30000};
                db.Active.Steps=new List<Step>{wait,sample[1]};
                var waiting=Task.Run(()=>new Player(Plan.Build(db,false),pins,cts.Token,false).Run());
                await Task.Delay(180);cts.Cancel();
                var cancelled=await waiting;
                Require(cancelled.State=="停止" && (int)Practice.GetProp(demo.A.H,"MacroApplied")==2,"cancel");
                await Mixed(demo,db,pins,sample);
                var repeat=middle.Copy();repeat.Times=15;repeat.Interval=100;
                db.Active.Steps=new List<Step>{repeat};
                var repeated=new Player(Plan.Build(db,false),pins,CancellationToken.None,false).Run();
                Require(repeated.State=="実行済み" && repeated.Completed==15 &&
                    (int)Practice.GetProp(demo.B.H,"MacroMiddle")==16,"auto click count");
                Console.WriteLine("PASS 15 repeated clicks at 100 ms setting in {0} ms",repeated.Duration);
                OS.GetCursorPos(out after);
                bool idle=OS.InputTick()==input;
                bool pointer=before.X==after.X && before.Y==after.Y;
                Console.WriteLine("PASS A-B-A / move / click / cancel. idle={0}, cursor={1}, foreground={2}, clipboard={3}",
                    idle,pointer,fg==OS.GetForegroundWindow(),clipboard==OS.GetClipboardSequenceNumber());
                if(idle) Require(pointer && fg==OS.GetForegroundWindow() && clipboard==OS.GetClipboardSequenceNumber(),"physical state change");
            }
        }
        static async Task Mixed(SandboxDemo demo,Library db,Bindings pins,List<Step> sample) {
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SecondApp.exe");
            using(var other=Process.Start(new ProcessStartInfo(path,OS.Mine.ToString()) {
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)})) {
                try {
                    LiveWindow w=null;
                    for(int retry=0;retry<100 && w==null;retry++) {
                        await Task.Delay(60);
                        w=LiveWindow.List().FirstOrDefault(x=>x.Pid==other.Id && x.Info.Title.StartsWith("操作テスト C"));
                    }
                    Require(w!=null && !w.Active,"second app not ready");
                    await Task.Delay(230);
                    var id=pins.Register(db,w);
                    var api=new Direct();
                    var scan=api.Scan(w);
                    foreach(var s in scan)s.TargetId=id;
                    Require(!scan.Any(s=>s.Label.Contains("保護された")),"password exposed");
                    var toggle=scan.Single(s=>s.Action=="toggle" && s.Label=="確認マーク");
                    var row=scan.Single(s=>s.Action=="select" && s.Label=="候補 B");
                    var text=scan.Single(s=>s.Action=="text" && s.Label=="受け取り欄");
                    text.Text="別アプリで入力";
                    var invoke=scan.Single(s=>s.Action=="invoke" && s.Label=="カウント");
                    var duplicate=scan.First(s=>s.Label=="同じ名前");
                    db.Active.Steps=new List<Step>{duplicate};
                    var blocked=new Player(Plan.Build(db,false),pins,CancellationToken.None,false).Run();
                    Require(blocked.State=="中断" && blocked.Note.Contains("複数"),"same name must fail closed");
                    var icon=sample[2].Copy();icon.Delay=0;icon.Times=1;
                    var button=sample[1].Copy();button.Delay=0;
                    var tap=new Tap{H=demo.B.H,Pid=demo.B.Pid,Button="left",Point=OS.ToScreen(demo.B.H,new Pt(Practice.NextX,Practice.IconY))};
                    var captured=Capture.Inspect(tap,"image",48);
                    Require(captured.Step.Picture.Length>0 && captured.Step.Action=="image" && captured.Window.Pid==demo.B.Pid,"capture");
                    var old=new Step{Legacy=true,X=tap.Point.X,Y=tap.Point.Y};
                    var migrated=Capture.Migrate(old,demo.B);
                    Require(!migrated.Legacy && migrated.X==Practice.NextX && migrated.Y==Practice.IconY,"client translation");
                    db.Active.Steps=new List<Step>{toggle,button,row,icon,text,invoke};
                    var played=new Player(Plan.Build(db,false),pins,CancellationToken.None,false).Run();
                    Console.WriteLine("WPF + WinForms: {0} {1} {2} ms",played.State,played.Note,played.Duration);
                    Require(played.State=="実行済み" && played.Completed==6,"mix");
                    await Task.Delay(150);
                    Require((int)Practice.GetProp(w.H,"MacroToggle")==1 && (int)Practice.GetProp(w.H,"MacroSelected")==2 &&
                        (int)Practice.GetProp(w.H,"MacroText")==1 && (int)Practice.GetProp(w.H,"MacroInvoked")==1 &&
                        (int)Practice.GetProp(demo.B.H,"MacroHits")==6 && (int)Practice.GetProp(demo.A.H,"MacroApplied")==3,"mixed states");
                    int checks=0;invoke.Times=3;db.Active.Steps=new List<Step>{invoke};
                    var interrupted=new Player(Plan.Build(db,false),pins,CancellationToken.None,false);
                    interrupted.Visits=h=>++checks>=3?1:0;
                    var unknown=interrupted.Run();
                    await Task.Delay(180);
                    Require(unknown.State=="要確認" && (int)Practice.GetProp(w.H,"MacroInvoked")==2,
                            "possible focus change must not retry");
                    Console.WriteLine("PASS cross-app / selection / toggle / field / capture / migration / no replay after uncertainty");
                } finally {
                    if(!other.HasExited) {
                        var win=LiveWindow.List().FirstOrDefault(x=>x.Pid==other.Id && x.Info.Title.StartsWith("操作テスト C"));
                        if(win!=null)CloseTest(win.H,0x10,IntPtr.Zero,IntPtr.Zero);
                    }
                }
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="PostMessageW")]
        static extern bool CloseTest(IntPtr handle,uint message,IntPtr w,IntPtr l);
        static void Offline() {
            var db=new Library();
            var m=Legacy.ReadMacro(db,@"{""clicks"":[[0.2,11,12],[0.32,-100,76,""right"",""""],[1,99,20,""left"",""例""]]}","旧版");
            db.Ensure();
            Require(m.Steps.Count==3 && m.Steps[0].Delay==200 && m.Steps[1].Mouse=="right" && m.Steps[2].Text=="例","migration");
            bool rejected=false;
            try{Plan.Build(db,false);}catch {rejected=true;}
            Require(rejected,"old coordinates must be bound");
            using(var canvas=new Bitmap(400,300))
            using(var g=Graphics.FromImage(canvas)) {
                g.Clear(Color.SkyBlue);
                g.FillEllipse(Brushes.Yellow,140,157,30,30);
                var icon=IconFinder.Crop(canvas,new Pt(155,172),48);
                var p=IconFinder.Match(canvas,icon,92,CancellationToken.None);
                Require(p.X==155 && p.Y==172,"match");
                g.FillEllipse(Brushes.Yellow,240,157,30,30);
                rejected=false;
                try{IconFinder.Match(canvas,icon,92,CancellationToken.None);}catch(InvalidOperationException) {rejected=true;}
                Require(rejected,"duplicates must not match");
            }
            Console.WriteLine("PASS legacy / match / duplicate rejection");
            Storage();
            var test=new Library();test.Ensure();
            test.Active.Steps.Add(new Step{Action="delay",Delay=10});
            var one=new Macro{Name="second",Steps=new List<Step>{new Step{Action="delay",Delay=2}}};
            test.Macros.Add(one);
            test.Playlist.Add(new PlaylistRow{MacroId=test.Current,Loops=2});
            test.Playlist.Add(new PlaylistRow{MacroId=one.Id});
            test.PlaylistLoops=3;
            var seq=Plan.Build(test,true);var check=Plan.Build(test,true,-1,false,true);
            Require(seq.Total==9 && seq.Duration==66 && check.Total==2,"playlist plan");
            test.Active.Steps.Clear();
            Require(new Player(seq,new Bindings(),CancellationToken.None,false).Run().Completed==9,"snapshot");
            bool refused=false;
            try {test.Active.Steps.Add(new Step{Action="delay",Delay=5});test.PlaylistLoops=9999;test.Playlist[0].Loops=9999;
                Plan.Build(test,true);}catch(InvalidOperationException){refused=true;}
            Require(refused,"plan overflow");
            Console.WriteLine("PASS playlist / plan snapshot / run limit");
        }
        static void Storage() {
            var folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"probe-"+Guid.NewGuid().ToString("N"));
            var old=Path.Combine(folder,"macros");
            Directory.CreateDirectory(old);
            try {
                File.WriteAllText(Path.Combine(old,"サンプル.json"),@"{""clicks"":[[0.1,82,10,""left"",""""]]}");
                File.WriteAllText(Path.Combine(folder,"config.json"),
                    @"{""current_macro"":""サンプル"",""loop_count"":4,""play_mode"":""playlist"",""appearance_mode"":""dark"",
                    ""combo_outer_loop_count"":3,""combo_plan"":[{""name"":""サンプル"",""loops"":2}],
                    ""hotkeys"":{""record_start"":""F5"",""record_stop"":""f6"",""replay_start"":""F7"",""force_stop"":""F8""}}");
                var db=new Library();Legacy.ReadFolder(db,folder);db.Ensure();
                Require(db.Active.Name=="サンプル" && db.PlaylistMode && db.PlaylistLoops==3 && db.Playlist[0].Loops==2 &&
                    db.Active.Loops==4 && db.Settings.Dark && db.Settings.StopKey=="F8" && db.Settings.EndKey=="F6","legacy config");
                Require(!db.Settings.UseShortcuts("F2","F2","F3","F4") && !db.Settings.UseShortcuts("F1","F12","F3","F4"),"hotkey conflicts");
                var target=new Target{Path="Sample.exe",Class="Form",Title="練習用"};db.Targets.Add(target);
                db.Active.Steps.Add(new Step{TargetId=target.Id,Action="text",Text="テスト入力",Kind=50004,Label="欄"});
                db.History.Add(new RunLog{Name="試験",State="確認済み"});
                var store=new Store(folder);store.Save(db);
                var again=store.Load();
                Require(!store.Recovered && again.Active.Steps.Last().Text=="テスト入力" && again.Settings.PlayKey=="F7"
                    && again.History[0].State=="確認済み" && again.Targets.Count==1 && again.PlaylistMode,"round trip");
                string export=Path.Combine(folder,"export.json");
                Store.Export(export,again,again.Active);
                var copy=Store.Import(again,export);
                Require(copy.Id!=again.Current && copy.Name!=again.Active.Name && copy.Steps.Last().TargetId!=target.Id &&
                    again.FindTarget(copy.Steps.Last().TargetId).Same(target) && copy.Steps[0].Legacy,"export import id isolation");
                store.Save(again);
                File.WriteAllText(store.FilePath,"{}");
                var recovered=store.Load();
                Require(store.Recovered && recovered.Macros.Count==1 && recovered.Active.Steps.Count==2,"backup");
                store.Save(recovered);
                Require(!store.Recovered && store.Load().Active.Name=="サンプル","recovery save");
                Require(!Directory.GetFiles(folder,"*.tmp").Any(),"temp files");
                Console.WriteLine("PASS legacy folder / hotkeys / save / export-import / backup recovery");
            } finally {
                foreach(var item in new[]{Path.Combine(old,"サンプル.json"),Path.Combine(folder,"config.json"),
                    Path.Combine(folder,"export.json"),Path.Combine(folder,"library.json"),Path.Combine(folder,"library.json.bak")}) {
                    if(File.Exists(item))File.Delete(item);
                }
                Directory.Delete(old);Directory.Delete(folder);
            }
        }
    }
}
