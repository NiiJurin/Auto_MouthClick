using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Diagnostics;

namespace MouseMacro {
    public sealed class LiveWindow {
        public readonly IntPtr H;
        public readonly int Pid;
        public readonly Target Info;
        readonly long started;
        LiveWindow(IntPtr hwnd, int pid, Target target) {
            H=hwnd; Pid=pid; Info=target;
            using (var p=Process.GetProcessById(pid)) started=p.StartTime.ToFileTimeUtc();
        }
        public override string ToString() { return Info.Caption; }
        public static LiveWindow Read(IntPtr h) {
            if(h==IntPtr.Zero || !OS.IsWindow(h) || !OS.IsWindowVisible(h) || OS.GetAncestor(h,2)!=h) return null;
            int pid=OS.Pid(h);
            if (pid<=0 || pid==OS.Mine) return null;
            string title=OS.Title(h);
            if (String.IsNullOrWhiteSpace(title)) return null;
            string path=OS.Image(pid), kind=OS.ClassName(h);
            if (String.IsNullOrEmpty(path) || String.IsNullOrEmpty(kind) ||
                new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd","tooltips_class32","#32768"}.Contains(kind)
                || new[]{"lockapp","logonui","consent","credentialuibroker"}.Contains(Path.GetFileNameWithoutExtension(path).ToLowerInvariant())) return null;
            try {return new LiveWindow(h,pid,new Target{Path=path,Class=kind,Title=title});}
            catch {return null;}
        }
        public static List<LiveWindow> List() {
            var result=new List<LiveWindow>();
            OS.EnumWindows(delegate(IntPtr h,IntPtr unused) {
                try {var live=Read(h); if(live!=null) result.Add(live);}catch {}
                return true;
            },IntPtr.Zero);
            return result;
        }
        public void Check(bool ready) {
            if (!OS.DesktopReady()) throw new InvalidOperationException("PC がロック中か、画面の切り替え中です。");
            if(!OS.IsWindow(H) || !OS.IsWindowVisible(H) || OS.Pid(H)!=Pid || OS.ClassName(H)!=Info.Class)
                throw new InvalidOperationException("対象が閉じたか、作り直されました。対象を選び直してください。");
            using (var p=Process.GetProcessById(Pid))
                if (p.StartTime.ToFileTimeUtc()!=started) throw new InvalidOperationException("アプリが再起動されました。対象を選び直してください。");
            if (OS.Title(H)!=Info.Title) throw new InvalidOperationException("対象のタイトルが変わりました。同じ画面か確認してください。");
            if(!ready) return;
            if(OS.IsIconic(H)) throw new InvalidOperationException("対象が最小化されています。表示を戻してから実行してください。");
            IntPtr pop=OS.GetWindow(H,6);
            if(!OS.IsWindowEnabled(H) || (pop!=IntPtr.Zero && pop!=H && OS.IsWindowVisible(pop)))
                throw new InvalidOperationException("確認画面が開いているか、対象が無効です。");
        }
        public bool Active { get { return OS.IsTarget(OS.GetForegroundWindow(),H); } }
    }

    public sealed class Bindings {
        readonly Dictionary<string,LiveWindow> pinned=new Dictionary<string,LiveWindow>();
        public void Pin(Target t, LiveWindow window) { pinned[t.Id]=window; }
        public string Register(Library lib,LiveWindow window) {
            foreach (var target in lib.Targets.Where(t=>t.Same(window.Info))) {
                LiveWindow existing;
                if(pinned.TryGetValue(target.Id,out existing) && existing.H!=window.H) continue;
                Pin(target,window); return target.Id;
            }
            var added=new Target { Path=window.Info.Path, Title=window.Info.Title, Class=window.Info.Class };
            lib.Targets.Add(added);
            Pin(added,window);
            return added.Id;
        }
        public LiveWindow Get(Target target) {
            if (target==null) throw new InvalidOperationException("操作先が指定されていません。");
            LiveWindow value;
            if(!pinned.TryGetValue(target.Id,out value) || !target.Same(value.Info)) {
                var options=LiveWindow.List().Where(w=>target.Same(w.Info)).ToList();
                if(options.Count!=1) throw new InvalidOperationException(target.App+" の一致する画面が"+options.Count+"件です。対象を選び直してください。");
                value=options[0]; Pin(target,value);
            }
            value.Check(true);
            return value;
        }
    }

    // Same session-scoped exclusion names as dual_cursor. No lock between delays.
    public sealed class Lease : IDisposable {
        readonly List<Mutex> held=new List<Mutex>();
        public Lease(LiveWindow window,bool foreground) {
            string num=window.H.ToInt64().ToString();
            try {
                if (!Take("Window-"+num)) throw new InvalidOperationException("この画面は別の操作で使用中です。");
                Mutex transfer;
                if (Mutex.TryOpenExisting(@"Local\DualCursorTransfer-"+num,out transfer)) {
                    transfer.Dispose();
                    throw new InvalidOperationException("この画面で転送確認が進行中です。");
                }
                if(!Take("WindowsSlot-1") && !Take("WindowsSlot-2") && !Take("WindowsSlot-3"))
                    throw new InvalidOperationException("仮想カーソルの3枠が使用中です。");
                if(foreground && !Take("Foreground")) throw new InvalidOperationException("ほかの操作が前面を使用中です。");
                try {
                    using(var map=MemoryMappedFile.OpenExisting(@"Local\DualCursorEpoch-"+window.Pid+"-"+num,MemoryMappedFileRights.Write))
                    using(var data=map.CreateViewAccessor(0,16,MemoryMappedFileAccess.Write))
                        data.WriteArray(0,Guid.NewGuid().ToByteArray(),0,16);
                } catch (FileNotFoundException) {}
            } catch {Dispose();throw;}
        }
        bool Take(string key) {
            bool fresh;
            var handle=new Mutex(false,@"Local\DualCursor"+key,out fresh);
            if(fresh) held.Add(handle); else handle.Dispose();
            return fresh;
        }
        public void Dispose() { foreach(var m in held) m.Dispose();held.Clear(); }
    }
}
