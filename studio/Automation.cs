using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Access;

namespace MouseMacro {
    public sealed class Found {
        public Step Spec;
        public Pt Center;
        public string Identity;
        public IUIAutomationElement Element;
        public override string ToString() { return Spec.Name+"   ·   "+Spec.Description; }
    }

    // Created on the MTA worker which performs the entire lookup and dispatch.
    // Neither COM references nor values from input fields are passed back to WPF.
    public sealed class Direct {
        readonly IUIAutomation2 uia;
        public Direct() {
            uia=(IUIAutomation2)new CUIAutomation8Class();
            uia.AutoSetFocus=0;
            uia.ConnectionTimeout=1400; uia.TransactionTimeout=1800;
            if (uia.AutoSetFocus!=0) throw new InvalidOperationException("自動フォーカスを無効にできません。");
        }
        static T Pattern<T>(IUIAutomationElement e,int id) where T:class {
            try {return e.GetCurrentPattern(id) as T;} catch (COMException) {return null;}
        }
        static bool Supports(IUIAutomationElement e,string action) {
            if(action=="wait") return true;
            if(action=="invoke") return Pattern<IUIAutomationInvokePattern>(e,10000)!=null;
            if(action=="toggle") return Pattern<IUIAutomationTogglePattern>(e,10015)!=null;
            if(action=="select") return Pattern<IUIAutomationSelectionItemPattern>(e,10010)!=null;
            var value=Pattern<IUIAutomationValuePattern>(e,10002);
            return action=="text" && e.CurrentControlType==50004 && value!=null && value.CurrentIsReadOnly==0;
        }
        static string Choose(IUIAutomationElement e) {
            int k=e.CurrentControlType;
            if(k==50004) return Supports(e,"text") ? "text" : "";
            if(k==50007 || k==50024 || k==50029 || k==50013 || k==50019)
                return Supports(e,"select") ? "select" : "";
            if(k==50002 && Supports(e,"toggle")) return "toggle";
            if(Supports(e,"invoke")) return "invoke";
            if(Supports(e,"toggle")) return "toggle";
            if(Supports(e,"select")) return "select";
            return "";
        }
        IUIAutomationElement Root(LiveWindow w) {
            var root=uia.ElementFromHandle(w.H);
            if(root==null || root.CurrentProcessId!=w.Pid || root.CurrentNativeWindowHandle!=w.H)
                throw new InvalidOperationException("対象ウィンドウの識別に失敗しました。");
            return root;
        }
        Found Inspect(LiveWindow w,IUIAutomationElement el, string action=null) {
            if(el==null || el.CurrentProcessId!=w.Pid || el.CurrentIsPassword!=0 || el.CurrentIsOffscreen!=0
                    || el.CurrentIsEnabled==0) return null;
            var b=el.CurrentBoundingRectangle;
            if(b.right<=b.left || b.bottom<=b.top) return null;
            var screen=new Pt((b.left+b.right)/2,(b.top+b.bottom)/2);
            var xy=OS.ToLocal(w.H,screen);
            if(!OS.Client(w.H).Contains(xy)) return null;
            if(action==null) action=Choose(el);
            if(action=="" || !Supports(el,action)) return null;
            string label=el.CurrentName??"",id=el.CurrentAutomationId??"";
            if((label.Length==0 && id.Length==0) || label.Length>500 || id.Length>500) return null;
            int[] rid=el.GetRuntimeId();
            if(rid==null || rid.Length==0) return null;
            return new Found {Element=el, Center=xy, Identity=String.Join(".",rid),
                Spec=new Step{Kind=el.CurrentControlType,AutoId=id,Label=label,Action=action,X=xy.X,Y=xy.Y}};
        }
        public Found Pick(LiveWindow w,Pt screen) {
            if(OS.GetAncestor(OS.WindowFromPoint(screen),2)!=w.H) return null;
            var root=Root(w);
            var node=uia.ElementFromPoint(new tagPOINT{x=screen.X,y=screen.Y});
            Found hit=null;
            for (int i=0; i<48 && node!=null; i++) {
                if(uia.CompareElements(node,root)!=0) return hit;
                if(node.CurrentIsPassword!=0) throw new InvalidOperationException("パスワード欄は記録できません。");
                if(hit==null) hit=Inspect(w,node);
                node=uia.ControlViewWalker.GetParentElement(node);
            }
            return null;
        }
        public List<Step> Scan(LiveWindow w) {
            var rows=new List<Step>();
            var nodes=Root(w).FindAll(TreeScope.TreeScope_Descendants,uia.CreateTrueCondition());
            int cap=Math.Min(600,nodes.Length);
            for(int i=0;i<cap && rows.Count<200;i++) {
                try {
                    var d=Inspect(w,nodes.GetElement(i));
                    if(d!=null) rows.Add(d.Spec);
                }catch(COMException){}
            }
            return rows;
        }

        public Found Resolve(LiveWindow w,Step step) {
            var type=uia.CreatePropertyCondition(30003,step.Kind);
            var key=String.IsNullOrEmpty(step.AutoId)?uia.CreatePropertyCondition(30005,step.Label):uia.CreatePropertyCondition(30011,step.AutoId);
            var nodes=Root(w).FindAll(TreeScope.TreeScope_Descendants,uia.CreateAndCondition(type,key));
            var count=nodes.Length;
            if(count>250) throw new InvalidOperationException("候補が多すぎます。項目を選び直してください。");
            Found found=null;
            for(int i=0;i<count;i++) {
                var el=nodes.GetElement(i);
                if(el.CurrentIsPassword!=0 || (el.CurrentName??"")!=step.Label) continue;
                var candidate=Inspect(w,el,step.Action);
                if(candidate==null) continue;
                if(found!=null) throw new InvalidOperationException("同じ項目が複数あります。ウィンドウ内の位置か画像を指定してください。");
                found=candidate;
            }
            return found;
        }

        public void Perform(LiveWindow w,Found selected,Step s,Action gate) {
            var current=Resolve(w,s);
            if(current==null || current.Identity!=selected.Identity || current.Center.X!=selected.Center.X || current.Center.Y!=selected.Center.Y)
                throw new InvalidOperationException("直前に項目が変わりました。");
            var e=current.Element;
            if(e.CurrentIsPassword!=0 || e.CurrentIsEnabled==0 || e.CurrentIsOffscreen!=0) throw new InvalidOperationException("操作できない項目です。");
            switch (s.Action) {
                case "invoke":
                    var button=(IUIAutomationInvokePattern)e.GetCurrentPattern(10000);
                    gate();button.Invoke(); break;
                case "text":
                    var field=(IUIAutomationValuePattern)e.GetCurrentPattern(10002);
                    if(field.CurrentIsReadOnly!=0 || e.CurrentControlType!=50004) throw new InvalidOperationException("書き込めない入力欄です。");
                    gate(); field.SetValue(s.Text);
                    if((field.CurrentValue??"").Replace("\r\n","\n")!=s.Text.Replace("\r\n","\n")) throw new InvalidOperationException("入力結果を確認できません。");
                    break;
                case "toggle":
                    var check=(IUIAutomationTogglePattern)e.GetCurrentPattern(10015);
                    var previous=check.CurrentToggleState;
                    gate();check.Toggle();
                    if(previous==check.CurrentToggleState) throw new InvalidOperationException("切り替えを確認できません。");
                    break;
                case "select":
                    var row=(IUIAutomationSelectionItemPattern)e.GetCurrentPattern(10010);
                    gate();row.Select();
                    if(row.CurrentIsSelected==0) throw new InvalidOperationException("選択を確認できません。");
                    break;
                default: throw new InvalidOperationException("未対応の操作です。");
            }
        }
    }
}
