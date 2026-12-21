using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MouseMacro {
    // Two small independent processes provide a local playground. No files or network.
    public sealed class Practice : Form {
        public const string First="練習 A  ｜  文字とボタン";
        public const string Second="練習 B  ｜  動くアイコン";
        public const string Field="練習用の入力欄";
        public const string ButtonName="反映する";
        public const string Example="マクロで入力しました";
        public const int IconX=108, IconY=148, NextX=276;
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr wnd,string name,IntPtr value);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr GetProp(IntPtr wnd,string name);
        protected override bool ShowWithoutActivation {get {return true;}}
        int clicks, right, middle;
        bool second, reverse;
        Timer reveal;
        Label note;
        Font normal=new Font("Yu Gothic UI",10f,FontStyle.Regular);
        Color ink=Color.FromArgb(23,43,56);
        Color accent=Color.FromArgb(16,114,105);
        protected override CreateParams CreateParams {
            get {var p=base.CreateParams;p.ExStyle=(p.ExStyle|0x80)&~0x40000;return p;}
        }
        public Practice(bool game, bool test, int parent) {
            second=game;
            Text=second?Second:First;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MinimizeBox=true;MaximizeBox=false;
            BackColor=Color.White;Font=normal;
            ClientSize=new Size(384,282);
            StartPosition=FormStartPosition.Manual;
            Rectangle area=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(Math.Min(area.Right-Width-4,area.Left+28+(game?Width+14:0)),area.Top+48);
            Controls.Add(new Label{Text=game?"動くアイコン":"文字とボタン",AutoSize=true,
                Font=new Font("Yu Gothic UI",15,FontStyle.Bold),ForeColor=ink,Location=new Point(22,14)});
            Controls.Add(new Label{Text=game?"星を押すと移動します。右クリックで 1 秒隠れます。":"入力してから「反映する」を押します。",
                ForeColor=Color.SlateGray,Location=new Point(23,54),AutoSize=true});
            note=new Label{Text="まだ操作されていません",Location=new Point(24,226),Size=new Size(340,34),ForeColor=accent};
            Controls.Add(note);
            if(game) {
                reveal=new Timer{Interval=1000};
                reveal.Tick+=delegate{reveal.Stop();Invalidate();Update();};
                FormClosed+=delegate{reveal.Dispose();};
            }
            if(!game) {
                var input=new TextBox{AccessibleName=Field,Name="PracticeInput",Location=new Point(26,98),Width=330,Font=new Font("Yu Gothic UI",12)};
                Controls.Add(input);
                var apply=new Button{Text=ButtonName,AccessibleName=ButtonName,Name="PracticeApply",Location=new Point(26,146),Size=new Size(330,46),
                    BackColor=accent,ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
                apply.FlatAppearance.BorderSize=0;
                apply.Click+=delegate{clicks++;note.Text=clicks+" 回  ·  "+input.Text;SetProp(Handle,"MacroApplied",new IntPtr(clicks));};
                input.TextChanged+=delegate{SetProp(Handle,"MacroMatched",new IntPtr(input.Text==Example?1:0));};
                Controls.Add(apply);
            }
            if(parent!=0) {
                var timer=new Timer{Interval=1000};
                timer.Tick+=delegate { try { using(var p=Process.GetProcessById(parent)) if(p.HasExited) Close(); } catch { Close(); } };
                timer.Start();
            }
            if(test) Shown+=delegate {OS.SetWindowPos(Handle,new IntPtr(1),0,0,0,0,0x13);};
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            if(!second) return;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using (var bg=new SolidBrush(Color.FromArgb(235,245,243))) g.FillRectangle(bg,24,89,336,118);
            using (var ring=new Pen(Color.FromArgb(175,201,199),1)) {ring.DashStyle=DashStyle.Dash;
                foreach(int anchor in new[]{IconX,NextX}) g.DrawEllipse(ring,anchor-31,IconY-31,62,62);}
            if(reveal!=null && reveal.Enabled)return;
            int cx=reverse?NextX:IconX;
            using(var circle=new SolidBrush(accent)) g.FillEllipse(circle,cx-28,IconY-28,56,56);
            var star=new PointF[10];
            for(int i=0;i<10;i++) {
                double angle=Math.PI*(i*0.2-0.5);float r=i%2==0?19:9;
                star[i]=new PointF(cx+(float)Math.Cos(angle)*r,IconY+(float)Math.Sin(angle)*r);
            }
            using(var gold=new SolidBrush(Color.FromArgb(255,201,90))) g.FillPolygon(gold,star);
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);
            if(!second) return;
            if(e.Button==MouseButtons.Right) {
                SetProp(Handle,"MacroRight",new IntPtr(++right));
                reveal.Stop();reveal.Start();Invalidate();Update();
            }
            if(e.Button==MouseButtons.Middle) SetProp(Handle,"MacroMiddle",new IntPtr(++middle));
            int x=reverse?NextX:IconX;
            if(e.Button==MouseButtons.Left && !reveal.Enabled && Math.Abs(e.X-x)<=24 && Math.Abs(e.Y-IconY)<=24) {
                SetProp(Handle,"MacroHits",new IntPtr(++clicks));
                reverse=!reverse;Invalidate();Update();
            }
            note.Text=String.Format("星 {0} 回     右 {1} 回     中 {2} 回",clicks,right,middle);
        }
    }
}
