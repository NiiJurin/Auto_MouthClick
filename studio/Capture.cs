using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MouseMacro {
    public sealed class Tap {
        public Pt Point;
        public IntPtr H;
        public int Pid,Delay;
        public string Button;
    }
    public sealed class Captured {
        public LiveWindow Window;
        public Step Step;
        public string Error;
    }
    public static class Capture {
        public static Tap UnderPointer() {
            Pt p;
            if(!OS.GetCursorPos(out p)) throw new InvalidOperationException("マウス位置を取得できません。");
            var h=OS.GetAncestor(OS.WindowFromPoint(p),2);
            return new Tap{H=h,Pid=OS.Pid(h),Point=p,Button="left"};
        }
        public static Captured Inspect(Tap tap, string mode, int edge = 40) {
            var w=LiveWindow.Read(tap.H);
            if(w==null || w.Pid!=tap.Pid) throw new InvalidOperationException("対象アプリの内側を指定してください。");
            w.Check(true);
            var xy=OS.ToLocal(w.H,tap.Point);
            var bounds=OS.Client(w.H);
            if(!bounds.Contains(xy)) throw new InvalidOperationException("タイトルや枠を除く画面内を指定してください。");
            var child=OS.AtClient(w.H,xy);
            var s=new Step{Action="point",Mouse=tap.Button};
            if(mode=="auto" && tap.Button=="left") {
                Found hit=null;
                try {hit=new Direct().Pick(w,tap.Point);}
                catch(COMException){}
                if(hit!=null) s=hit.Spec;
            }
            s.X=xy.X;s.Y=xy.Y;s.Width=bounds.Width;s.Height=bounds.Height;
            s.Dpi=(int)OS.GetDpiForWindow(w.H);s.ChildClass=OS.ClassName(child);s.Delay=tap.Delay;
            if(mode=="image") {
                s.Action="image";s.ImageWait=3000;
                using(var frame=IconFinder.Capture(w,CancellationToken.None)) {
                    s.Picture=IconFinder.Crop(frame,xy,edge);
                    var pos=IconFinder.Match(frame,s.Picture,s.Threshold,CancellationToken.None);
                    if(Math.Abs(pos.X-xy.X)>2 || Math.Abs(pos.Y-xy.Y)>2)
                        throw new InvalidOperationException("目印を一意に識別できません。");
                }
            }
            return new Captured{Window=w,Step=s};
        }
        public static Step Migrate(Step legacy, LiveWindow w) {
            if(!legacy.Legacy) throw new InvalidOperationException("旧形式の手順ではありません。");
            w.Check(true);
            var p=new Pt(legacy.X,legacy.Y);
            var xy=OS.ToLocal(w.H,p);
            var b=OS.Client(w.H);
            var child=OS.AtClient(w.H,xy);
            var s=legacy.Copy();
            if(!String.IsNullOrEmpty(legacy.Text)) {
                var fields=new Direct().Scan(w).Where(el=>el.Action=="text").ToList();
                var access=new Direct();
                var match=fields.Where(el=>{
                    var found=access.Resolve(w,el);
                    if(found==null) return false;
                    var rect=found.Element.CurrentBoundingRectangle;
                    return rect.left<=p.X && p.X<rect.right && rect.top<=p.Y && p.Y<rect.bottom;
                }).ToList();
                if(match.Count!=1) throw new InvalidOperationException("旧座標に一致する入力欄がありません。項目を選び直してください。");
                s=match[0];s.Delay=legacy.Delay;s.Text=legacy.Text;
            }
            s.Id=legacy.Id;s.X=xy.X;s.Y=xy.Y;s.Width=b.Width;s.Height=b.Height;
            s.Dpi=(int)OS.GetDpiForWindow(w.H);s.ChildClass=OS.ClassName(child);s.Legacy=false;
            return s;
        }
    }
    public sealed class Hooks : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Data {public Pt Point;public uint MouseData,Flags,Time;public UIntPtr Extra;}
        delegate IntPtr MouseProc(int code,IntPtr wp,IntPtr lp);
        delegate void EventProc(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int id,MouseProc callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr wp,IntPtr lp);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,EventProc cb,int pid,int tid,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        readonly MouseProc mouse;
        readonly EventProc events;
        readonly HwndSource source;
        readonly List<int> keys=new List<int>();
        readonly Dictionary<IntPtr,long> visits=new Dictionary<IntPtr,long>();
        IntPtr listener,foregroundHook;
        uint last;
        public Action<int> Shortcut;
        public Action<Tap> Click;
        public Hooks(IntPtr h) {
            source=HwndSource.FromHwnd(h);source.AddHook(Message);
            mouse=Mouse;events=Foreground;
        }
        public void WatchForeground() {
            StopWatching();
            foregroundHook=SetWinEventHook(3,3,IntPtr.Zero,events,0,0,0);
            if(foregroundHook==IntPtr.Zero) throw new InvalidOperationException("前面の監視を開始できません。");
        }
        public void StopWatching() {
            if(foregroundHook!=IntPtr.Zero) {UnhookWinEvent(foregroundHook);foregroundHook=IntPtr.Zero;}
            lock(visits) visits.Clear();
        }
        void Foreground(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time) {
            lock(visits) {
                if(hwnd!=IntPtr.Zero) visits[hwnd]=Visits(hwnd)+1;
                var root=OS.GetAncestor(hwnd,3);
                if(root!=IntPtr.Zero && root!=hwnd) visits[root]=Visits(root)+1;
            }
        }
        public long Visits(IntPtr h) {lock(visits){long v;return visits.TryGetValue(h,out v)?v:0;}}
        public bool Register(int id,string shortcut) {
            Key k;
            if(!Enum.TryParse<Key>(shortcut,true,out k) || k<Key.F1 || k>Key.F24 || k==Key.F12) return false;
            if(!OS.RegisterHotKey(source.Handle,id,0x4000,(uint)KeyInterop.VirtualKeyFromKey(k))) return false;
            keys.Add(id);return true;
        }
        public void ClearKeys() {
            foreach(var id in keys) OS.UnregisterHotKey(source.Handle,id);
            keys.Clear();
        }
        public bool Registered(int id) {return keys.Contains(id);}
        IntPtr Message(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled) {
            if(msg==0x312 && keys.Contains(w.ToInt32())) {
                int id=w.ToInt32();handled=true;
                if(Shortcut!=null) Shortcut(id);
            }
            return IntPtr.Zero;
        }
        public void StartRecording() {
            if(listener!=IntPtr.Zero) return;
            last=0;listener=SetWindowsHookEx(14,mouse,GetModuleHandle(null),0);
            if(listener==IntPtr.Zero) throw new InvalidOperationException("クリック記録を開始できません。");
        }
        IntPtr Mouse(int code,IntPtr wp,IntPtr lp) {
            try {
                int msg=wp.ToInt32();
                if(code>=0 && (msg==0x201 || msg==0x204 || msg==0x207) && Click!=null && listener!=IntPtr.Zero) {
                    var d=(Data)Marshal.PtrToStructure(lp,typeof(Data));
                    if((d.Flags&1)==0) {
                        var h=OS.GetAncestor(OS.WindowFromPoint(d.Point),2); int pid=OS.Pid(h);
                        if(h!=IntPtr.Zero && pid>0 && pid!=OS.Mine) {
                            var t=new Tap{H=h,Pid=pid,Point=d.Point,Button=msg==0x204?"right":msg==0x207?"middle":"left",
                                Delay=last==0?0:(int)Math.Min(86400000u,unchecked(d.Time-last))};
                            last=d.Time;
                            Click(t);
                        }
                    }
                }
            } catch {}
            return CallNextHookEx(listener,code,wp,lp);
        }
        public void StopRecording() {
            if(listener!=IntPtr.Zero) {UnhookWindowsHookEx(listener);listener=IntPtr.Zero;}
        }
        public void Dispose() {
            StopRecording();StopWatching();ClearKeys();source.RemoveHook(Message);
        }
    }
}
