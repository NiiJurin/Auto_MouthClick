using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace MouseMacro {
    public sealed class Segment {
        public string Name,RowId;
        public List<Step> Steps;
        public int Count=1;
    }
    public sealed class Plan {
        public Library DB;
        public string Name;
        public int Loops=1;
        public List<Segment> Items=new List<Segment>();
        public long Total,Duration;
        public static Plan Build(Library lib,bool playlist,int start=-1,bool one=false,bool check=false) {
            var db=Store.Clone(lib);
            var plan=new Plan{DB=db,Name=playlist?"再生リスト":db.Active.Name};
            if(playlist) {
                if(db.Playlist.Count==0) throw new InvalidOperationException("マクロを再生リストに追加してください。");
                foreach(var row in db.Playlist) {
                    var m=db.Macros.Find(a=>a.Id==row.MacroId);
                    if(m==null) throw new InvalidOperationException("リストに見つからないマクロがあります。");
                    plan.Items.Add(new Segment{Name=m.Name,RowId=row.Id,Count=check?1:row.Loops,Steps=m.Steps});
                }
                plan.Loops=check?1:db.PlaylistLoops;
            } else {
                var list=start<0?db.Active.Steps:db.Active.Steps.Skip(start).Take(one?1:int.MaxValue).ToList();
                if(start>=0 && list.Count>0) list[0].Delay=list[0].Action=="delay"?list[0].Delay:0;
                plan.Items.Add(new Segment{Name=db.Active.Name,Steps=list,Count=check||start>=0?1:db.Active.Loops});
            }
            if(plan.Loops<1 || plan.Loops>9999) throw new InvalidOperationException("繰り返し回数を確認してください。");
            foreach(var segment in plan.Items) {
                if(segment.Count<1 || segment.Count>9999 || segment.Steps.Count==0) throw new InvalidOperationException(segment.Name+" に有効な手順がありません。");
                int n=0;
                foreach(var s in segment.Steps) {
                    n++;
                    try {s.Validate();}
                    catch(Exception ex) {throw new InvalidOperationException(segment.Name+"  "+n+"件目  "+ex.Message);}
                    if(check) s.Times=1;
                    long cycles=(long)segment.Count*plan.Loops;
                    plan.Total+=cycles*s.Times;
                    if(plan.Total>1000000) throw new InvalidOperationException("1回の再生は合計100万操作までに分けてください。");
                    plan.Duration+=cycles*(s.Delay+(long)s.Interval*(s.Times-1));
                }
            }
            return plan;
        }
    }

    public sealed class Notice {
        public long Done,Total;
        public string Detail,StepId,Target;
        public int Number;
    }
    public sealed class PointHit {
        public Pt Location;
        public IntPtr Child;
        public Found Direct;
    }
    public sealed class Player {
        readonly Plan plan;
        readonly Bindings bindings;
        readonly CancellationToken cancel;
        readonly bool preview;
        readonly Preferences prefs;
        readonly Dictionary<string,LiveWindow> live=new Dictionary<string,LiveWindow>();
        Direct access;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly RunLog outcome;
        public Action<Notice> Progress;
        public Action<Pt> Pointer;
        public Func<IntPtr,long> Visits;
        public volatile bool Paused;
        bool dispatched;
        int index;
        Step step;
        string name,listRow;
        long lastProgress=-100;
        Direct UI { get {return access??(access=new Direct());} }
        public Player(Plan plan,Bindings bindings,CancellationToken cancel,bool preview) {
            this.plan=plan;this.bindings=bindings;this.cancel=cancel;this.preview=preview;prefs=plan.DB.Settings;
            outcome=new RunLog{Name=plan.Name,Total=plan.Total};
        }
        void Show(string detail,bool always=true) {
            long now=clock.ElapsedMilliseconds;
            if(!always && now-lastProgress<70) return;
            lastProgress=now;
            if(Progress!=null) Progress(new Notice{Done=outcome.Completed,Total=outcome.Total,StepId=listRow??(step==null?"":step.Id),
                Number=index,Target=name,Detail=detail});
        }
        void Sleep(int ms) { if(cancel.WaitHandle.WaitOne(ms)) cancel.ThrowIfCancellationRequested(); }
        void Wait(int ms) {
            var timer=Stopwatch.StartNew();
            while(Paused || timer.ElapsedMilliseconds<ms) {
                if(Paused) {
                    timer.Stop();
                    while(Paused) Sleep(35);
                    timer.Start();
                } else Sleep((int)Math.Min(60,Math.Max(1,ms-timer.ElapsedMilliseconds)));
            }
            cancel.ThrowIfCancellationRequested();
        }
        int Scale(int ms) {return (int)Math.Round(ms/prefs.Speed);}
        bool Ready(LiveWindow w) {
            w.Check(true);
            if(!w.Active) return true;
            return prefs.Foreground && OS.GetForegroundWindow()==w.H && unchecked((uint)Environment.TickCount-OS.InputTick())>=1800;
        }
        void AwaitBackground(LiveWindow w) {
            var t=Stopwatch.StartNew();
            while(!Ready(w)) {
                if(t.ElapsedMilliseconds>=prefs.BusySeconds*1000)
                    throw new InvalidOperationException("対象が使用中です。別の画面へ切り替えてください。");
                Show(prefs.Foreground?"対象の入力が止まるのを待っています":"対象が前面です。別の画面に切り替えると続きます。",false);
                Wait(110);
            }
        }
        void Safety(LiveWindow w,bool fg,uint input,long epoch) {
            cancel.ThrowIfCancellationRequested();
            if(Paused) throw new OperationCanceledException("一時停止");
            w.Check(true);
            if ((Visits!=null && Visits(w.H)!=epoch) || w.Active!=fg ||
                (fg && (!prefs.Foreground || OS.InputTick()!=input || OS.GetForegroundWindow()!=w.H ||
                         unchecked((uint)Environment.TickCount-input)<1800)))
                throw new InvalidOperationException("対象の操作や前面への切り替えを検知しました。");
        }
        public static PointHit Locate(LiveWindow w,Step s,Direct uia,CancellationToken token) {
            w.Check(true);
            if(!s.AtPoint) {
                var element=uia.Resolve(w,s);
                if(element==null) throw new InvalidOperationException("有効な項目がありません。画面と項目名を確認してください。");
                return new PointHit{Location=element.Center,Direct=element};
            }
            Pt pos=new Pt(s.X,s.Y);
            if(s.Action=="image") {
                using(var frame=IconFinder.Capture(w,token))
                    pos=IconFinder.Match(frame,s.Picture,s.Threshold,token);
            } else {
                var b=OS.Client(w.H);
                if(s.Width!=b.Width || s.Height!=b.Height || s.Dpi!=OS.GetDpiForWindow(w.H))
                    throw new InvalidOperationException("ウィンドウのサイズか表示倍率が変わりました。位置を取り直してください。");
            }
            var child=OS.AtClient(w.H,pos);
            if(!String.IsNullOrEmpty(s.ChildClass) && s.ChildClass!=OS.ClassName(child))
                throw new InvalidOperationException("指定位置のコントロールが変わりました。");
            return new PointHit{Location=pos,Child=child};
        }
        void Apply(LiveWindow w) {
            if(step.Action=="wait") {
                var timer=Stopwatch.StartNew();
                do {
                    w.Check(true);
                    if(UI.Resolve(w,step)!=null) return;
                    if(preview || timer.ElapsedMilliseconds>=step.Timeout) throw new TimeoutException("待機中の項目が見つかりません。");
                    Wait(120);
                } while(true);
            }
            if(!preview) AwaitBackground(w);
            bool fg=w.Active;
            uint tick=OS.InputTick();
            long epoch=Visits!=null?Visits(w.H):0;
            Pt origin=OS.ToScreen(w.H,new Pt());
            PointHit hit=Locate(w,step,step.AtPoint?null:UI,cancel);
            cancel.ThrowIfCancellationRequested();
            if(prefs.Pointer && Pointer!=null) Pointer(OS.ToScreen(w.H,hit.Location));
            if(preview) {Wait(185);return;}
            if(prefs.Pointer) Sleep(30);
            Action gate=delegate {
                Safety(w,fg,tick,epoch);
                var latest=OS.ToScreen(w.H,new Pt());
                if(origin.X!=latest.X || origin.Y!=latest.Y) throw new InvalidOperationException("対象ウィンドウが移動しました。");
                dispatched=true;
            };
            using(var lease=new Lease(w,fg)) {
                if(step.AtPoint) {
                    var current=Locate(w,step,null,cancel);
                    if(step.Action=="image" && (current.Location.X!=hit.Location.X || current.Location.Y!=hit.Location.Y))
                        throw new ImagePending("画像が移動したため、押しませんでした。");
                    if(hit.Child!=current.Child || current.Location.X!=hit.Location.X || current.Location.Y!=hit.Location.Y)
                        throw new InvalidOperationException("直前に目印または対象が変わりました。");
                    var childPt=OS.ToLocal(hit.Child,OS.ToScreen(w.H,hit.Location));
                    gate();
                    OS.ClientClick(hit.Child,childPt,step.Mouse);
                } else UI.Perform(w,hit.Direct,step,gate);
                // Let the provider publish focus and activation events before the next step.
                if(!cancel.IsCancellationRequested) cancel.WaitHandle.WaitOne(30);
                if(w.Active!=fg || (Visits!=null && Visits(w.H)!=epoch) ||
                   (fg && (OS.GetForegroundWindow()!=w.H || OS.InputTick()!=tick)))
                    throw new InvalidOperationException("操作後に対象の前面状態が変わりました。");
            }
        }
        public RunLog Run() {
            try {
                Show("操作先を確認中…");
                foreach(var part in plan.Items) foreach(var s in part.Steps) {
                    cancel.ThrowIfCancellationRequested();
                    if(s.UsesWindow && !live.ContainsKey(s.TargetId)) live.Add(s.TargetId,bindings.Get(plan.DB.FindTarget(s.TargetId)));
                }
                for(int outer=0;outer<plan.Loops;outer++) foreach(var part in plan.Items)
                for(int round=0;round<part.Count;round++) {
                    name=part.Name; listRow=part.RowId;index=0;
                    foreach(var s in part.Steps) {
                        step=s; index++;
                        Show(name+"  ·  "+index+"件目   "+s.Name,false);
                        Wait(preview?0:Scale(s.Delay));
                        long last=clock.ElapsedMilliseconds;
                        for(int i=0;i<s.Times;i++) {
                            int gap=Math.Max(50,Scale(s.Interval));
                            Wait(i==0?0:(int)Math.Max(0,gap-(clock.ElapsedMilliseconds-last)));
                            last=clock.ElapsedMilliseconds;
                            if(s.UsesWindow) {
                                var search=Stopwatch.StartNew();int searchOffset=0;
                                while(true) {
                                    try { Apply(live[s.TargetId]);break; }
                                    catch(ImagePending) {
                                        if(preview || dispatched || s.Action!="image" || s.ImageWait==0)throw;
                                        int left=s.ImageWait-(int)search.ElapsedMilliseconds-searchOffset;
                                        if(left<=0)throw new TimeoutException("画像を確認できないまま時間切れになりました。");
                                        Show("画像を探しています  ·  残り "+Step.FormatTime(left),false);
                                        search.Stop();int delay=Math.Min(160,left);Wait(delay);search.Start();
                                        // The wait interval counts towards the limit. Time spent paused does not.
                                        searchOffset+=delay;
                                    }
                                    catch(OperationCanceledException) {
                                        if(dispatched || cancel.IsCancellationRequested) throw;
                                        Wait(0);
                                    }
                                }
                            }
                            outcome.Completed++;
                            dispatched=false;
                            Show(name+"  ·  "+index+"件目   "+s.Name,false);
                        }
                    }
                }
                outcome.State=preview?"確認済み":"実行済み";
                outcome.Note=preview?"操作せずに現在の対象を確認しました。":"指示の送信が終わりました。結果は対象の画面で確認できます。";
            } catch(OperationCanceledException) {
                outcome.State=dispatched?"要確認":"停止"; outcome.Note=dispatched?"送信後に停止しました。結果を確認してください。":"残りの手順を中止しました。";
            } catch(Exception ex) {
                var error=ex.GetBaseException();
                string msg=error is COMException?"対象が直接操作に応答しません。":error.Message;
                outcome.State=dispatched?"要確認":"中断";
                outcome.Note=(index>0?index+"件目  ":"")+msg+(dispatched?" 再送せず結果を確認してください。":"");
            }
            outcome.Duration=clock.ElapsedMilliseconds;
            return outcome;
        }
    }
}
