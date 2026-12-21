using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace MouseMacro {
    public sealed class SandboxDemo : IDisposable {
        readonly List<Process> processes=new List<Process>();
        public LiveWindow A,B;
        readonly string exe;
        readonly bool test;
        public SandboxDemo(string file,bool testing) {exe=file;test=testing;}
        public async Task Open() {
            var windows=new LiveWindow[2];
            for(int i=0;i<2;i++) {
                var old=i==0?A:B;
                if(old!=null && OS.IsWindow(old.H) && OS.Pid(old.H)==old.Pid) {windows[i]=old;continue;}
                var p=Process.Start(new ProcessStartInfo(exe, "--practice "+i+" "+OS.Mine+(test?" test":""))
                    {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=System.IO.Path.GetDirectoryName(exe)});
                processes.Add(p);
                for(int tries=0;tries<120;tries++) {
                    await Task.Delay(50).ConfigureAwait(false);
                    p.Refresh();
                    if (p.HasExited) break;
                    if (p.MainWindowHandle==IntPtr.Zero) continue;
                    var window=LiveWindow.Read(p.MainWindowHandle);
                    if(window!=null && window.Pid==p.Id && window.Info.Title==(i==0?Practice.First:Practice.Second)) {
                        windows[i]=window;break;
                    }
                }
                if(windows[i]==null) throw new InvalidOperationException("練習画面の準備ができませんでした。");
            }
            A=windows[0];B=windows[1];
            await Task.Delay(200).ConfigureAwait(false);
        }
        public List<Step> Steps(Library db,Bindings bindings) {
            var list=new Direct().Scan(A);
            Step entry=list.Single(s=>s.Label==Practice.Field && s.Action=="text");
            Step apply=list.Single(s=>s.Label==Practice.ButtonName && s.Action=="invoke");
            entry.TargetId=apply.TargetId=bindings.Register(db,A);
            entry.Text=Practice.Example;apply.Delay=400;
            var icon=new Step{TargetId=bindings.Register(db,B),Action="image",Label="星のアイコン",
                            Times=3,Interval=650,Delay=550,Threshold=93,ImageWait=3000,ChildClass=B.Info.Class};
            using(var image=IconFinder.Capture(B,CancellationToken.None)) {
                int pos=(int)Practice.GetProp(B.H,"MacroHits")%2==0?Practice.IconX:Practice.NextX;
                icon.Picture=IconFinder.Crop(image,new Pt(pos,Practice.IconY),48);
                icon.X=pos;icon.Y=Practice.IconY;
            }
            var again=apply.Copy();again.Delay=450;
            return new List<Step>{entry,apply,icon,again};
        }
        public void Dispose() {
            foreach(var p in processes) {
                try {if(!p.HasExited) p.CloseMainWindow();} catch {}
                p.Dispose();
            }
            processes.Clear();
        }
    }
}
