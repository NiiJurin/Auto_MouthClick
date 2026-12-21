using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;

namespace MouseMacro {
    public sealed partial class Studio : Window {
        readonly Store store;
        Library db;
        readonly bool previewMode,trial;
        readonly SandboxDemo demo;
        readonly Bindings bindings=new Bindings();
        readonly DispatcherTimer saveTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
        readonly List<string> undo=new List<string>(),redo=new List<string>();
        Hooks hooks;
        Pointer pointer;
        Grid root,body,head,footer;
        StackPanel macros,steps;
        ScrollViewer stepScroll;
        TextBox search;
        TextBlock status,saveLabel,summary,countLabel;
        Border marker,progressTrack,progressBar;
        Button start,stop,record,verify;
        readonly List<UIElement> editing=new List<UIElement>();
        readonly Dictionary<string,Border> indicators=new Dictionary<string,Border>();
        string filter="", statusText="準備完了", statusColor="Accent", saveText="自動保存", saveColor="Faint";
        int selected=-1,selectedList=-1;
        double scrollPos;
        bool closing,dirty,busy,recording,capturing,verifying;
        readonly List<Func<bool>> validators=new List<Func<bool>>();
        Library DB {get{return db;}}
        Macro Active {get{return db.Active;}}
        Step Current {get{return selected>=0 && selected<Active.Steps.Count?Active.Steps[selected]:null;}}
        bool Playlist {get{return db.PlaylistMode;}}
        bool Locked {get{return busy||recording||capturing||player!=null;}}
        public Studio(Store store,Library db,bool rendering,bool temporary=false) {
            this.store=store;this.db=db;previewMode=rendering;trial=temporary;
            demo=new SandboxDemo(Assembly.GetExecutingAssembly().Location,trial);
            Title="Mouse Macro Studio"+(trial?"  ｜  お試しモード":"");
            if(trial) {saveText="自動保存なし";saveColor="Gold";ShowActivated=false;}
            FontFamily=U.Font;FontSize=14;Background=U.Brush("Paper");
            UseLayoutRounding=true;SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Studio.ico"))
                Icon=BitmapDecoder.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames.Last();
            var area=SystemParameters.WorkArea;
            Width=Math.Min(1196,area.Width-34);Height=Math.Min(794,area.Height-38);
            MinWidth=Math.Min(924,area.Width-10);MinHeight=Math.Min(592,area.Height-10);
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            selected=Active.Steps.Count==0?-1:0;selectedList=db.Playlist.Count>0?0:-1;
            Build();
            saveTimer.Tick+=delegate{saveTimer.Stop();Save();};
            PreviewKeyDown+=Key;
            SourceInitialized+=delegate{
                if(previewMode)return;
                hooks=new Hooks(new WindowInteropHelper(this).Handle);
                hooks.Shortcut=HotKey;hooks.Click=Received;
                Keys();
                if(!String.IsNullOrWhiteSpace(store.Warning)) SetStatus(store.Warning,"Gold");
                else if(Active.Steps.Any(s=>s.Legacy)) SetStatus("旧マクロを読み込みました。対象を指定してください。","Gold");
            };
            if(trial) Loaded+=delegate{
                OS.SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(1),0,0,0,0,0x13);
            };
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs args) {
                if(closing) return;
                if(recording || capturing || player!=null || busy) {
                    args.Cancel=true;
                    Stop();SetStatus("停止処理が終わってから閉じてください。","Gold");return;
                }
                saveTimer.Stop();
                if(!previewMode && dirty && !Save() && MessageBox.Show(this,"変更を保存できません。保存せず終了しますか？",
                    Title,MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) {args.Cancel=true;return;}
                closing=true;
                if(hooks!=null)hooks.Dispose();
                if(pointer!=null)pointer.Close();
                demo.Dispose();
            };
        }
        void Build() {
            validators.Clear(); indicators.Clear();editing.Clear();
            Background=U.Brush("Paper");
            root=U.GridOf(new double[]{218,-1},new double[]{84,-1,110});
            root.Background=U.Brush("Paper");
            Content=root;
            var left=U.At(root,Sidebar());Grid.SetRowSpan(left,3);
            head=U.At(root,U.GridOf(new double[]{-1,0}),1);
            body=U.At(root,U.GridOf(null,new double[]{57,-1}),1,1);
            footer=U.At(root,U.GridOf(null,new double[]{1,4,65,40}),1,2);
            Header();Editor();Footer();
            UpdateLocks();
        }
        FrameworkElement Sidebar() {
            var g=U.GridOf(null,new double[]{70,48,51,35,-1,1,0});
            var icon=new Image{Source=Icon,Width=34,Height=34};
            RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
            var wordmark=U.Col(U.T("Mouse Macro",17.2,"Ink",true),U.T("S T U D I O",10,"Accent",true));
            var brand=U.Row(icon,U.Margin(wordmark,11));
            U.At(g,U.Margin(brand,6,6,0,0));
            var create=U.B("新規マクロ","plus",NewMacro,"main","マクロを新規作成  Ctrl+N");
            U.At(g,U.Margin(create,0,4,0,5),0,1);
            var input=U.GridOf(new double[]{31,-1});
            U.At(input,U.I("search",16,"Faint"));
            search=U.Input(filter,"マクロを検索",70);search.BorderThickness=new Thickness(0);search.Padding=new Thickness(1,4,1,4);
            search.Background=Brushes.Transparent;
            U.At(input,search,1);
            var placeholder=U.At(input,U.T("マクロを検索",13,"Faint"),1);
            placeholder.Margin=new Thickness(1,0,0,0);placeholder.IsHitTestVisible=false;
            placeholder.Visibility=filter==""?Visibility.Visible:Visibility.Collapsed;
            search.TextChanged+=delegate {filter=search.Text;placeholder.Visibility=filter==""?Visibility.Visible:Visibility.Collapsed;RefreshMacros();};
            U.At(g,U.Margin(U.Box(input,"Paper",8,"Stroke"),0,9,0,6),0,2);
            U.At(g,U.Margin(U.Pair(U.T("マクロ一覧",12,"Sub",true),U.T(db.Macros.Count.ToString(),12,"Sub",true)),6,3,9,2),0,3);
            macros=U.Col();RefreshMacros();
            U.At(g,U.Scroll(macros),0,4);
            U.At(g,U.Line(),0,5);
            var bottom=U.Col();
            bottom.Children.Add(Nav("練習画面で試す","video",StartPractice));
            bottom.Children.Add(Nav("実行履歴","history",History));
            bottom.Children.Add(Nav("読み込み・書き出し","open",Files));
            bottom.Children.Add(Nav("設定と使い方","prefs",Settings));
            U.At(g,U.Margin(bottom,0,10,0,15),0,6);
            var rail=U.Box(g,"Rail",0,"Stroke",15,0);
            rail.BorderThickness=new Thickness(0,0,1,0);
            editing.Add(rail);return rail;
        }
        Button Nav(string text,string icon,Action action) {
            var b=U.B(text,icon,action,"ghost");b.Height=39;b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Padding=new Thickness(9,0,3,0);return b;
        }
        void RefreshMacros() {
            macros.Children.Clear();
            foreach(var macro in db.Macros.Where(m=>m.Name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0)) {
                var m=macro;bool chosen=m==Active;
                string ink=chosen?"Strong":"Ink";
                var row=U.GridOf(new double[]{26,-1,0});
                U.At(row,U.I("bars",17,chosen?"Accent":"Faint"));
                U.At(row,U.Margin(U.T(m.Name,13.6,ink,chosen),2,0,5),1);
                U.At(row,U.T(m.Steps.Count.ToString(),12,chosen?"Accent":"Faint",true),2);
                var btn=U.Tile(U.Margin(row,5,0,12),delegate{
                    if(!ValidateFields())return;
                    db.Current=m.Id; selected=Active.Steps.Count>0?0:-1;scrollPos=0;Changed();Build();
                },m.Name,chosen?"Soft":"clear","clear",42);
                btn.ToolTip=m.Name;btn.Margin=new Thickness(0,1,0,2);
                macros.Children.Add(btn);
            }
            if(macros.Children.Count==0) macros.Children.Add(U.Margin(U.T("該当するマクロなし",13,"Faint"),7,10));
        }

        void Header() {
            head.Margin=new Thickness(27,0,26,0);
            var info=U.Col();info.VerticalAlignment=VerticalAlignment.Center;
            var rename=U.B(null,"pen",Rename,"ghost","名前とメモを編集");
            var name=U.T(Playlist?"再生リスト":Active.Name,23,"Ink",true);
            name.ToolTip=Playlist?null:Active.Memo;
            var title=U.Pair(name,U.Margin(rename,6),0,0);
            title.HorizontalAlignment=HorizontalAlignment.Left;
            rename.Visibility=Playlist?Visibility.Collapsed:Visibility.Visible;
            head.SizeChanged+=delegate{name.MaxWidth=Math.Max(110,head.ActualWidth-410);};
            info.Children.Add(title);
            summary=U.T("",12.5,"Sub");info.Children.Add(U.Margin(summary,0,2));
            U.At(head,info);
            var mode=U.Row(U.I("shield",16,db.Settings.Foreground?"Gold":"Strong"),
                          U.Margin(U.T(db.Settings.Foreground?"前面操作も許可":"バックグラウンド",12.5,db.Settings.Foreground?"Gold":"Strong",true),6));
            var badge=U.Box(mode,db.Settings.Foreground?"GoldSoft":"Soft",15,null,11,6);
            badge.ToolTip="物理カーソルは移動しません。設定で前面の扱いを変更できます。";
            record=U.B("記録  "+db.Settings.StartKey,"record",ToggleRecord,"record","クリックを順に記録");
            record.Height=38;
            var menu=U.B(null,"dots",MacroOptions,"ghost","マクロの管理");
            var tools=U.Row(badge,U.Margin(record,15),U.Margin(menu,7));
            U.At(head,tools,1);
            editing.Add(rename);editing.Add(menu);
            UpdateSummary();
        }
        void UpdateSummary() {
            long n=0,duration=0;
            Action<Macro,int> add=delegate(Macro m,int count) {
                if(m==null)return;
                foreach(var s in m.Steps) {
                    n+=(long)count*s.Times;
                    duration+=count*(s.Delay+(long)(s.Times-1)*s.Interval);
                }
            };
            if(!Playlist)add(Active,Active.Loops);
            else foreach(var row in db.Playlist) add(db.Macros.Find(m=>m.Id==row.MacroId),row.Loops*db.PlaylistLoops);
            string label=Playlist?db.Playlist.Count+" マクロ":Active.Steps.Count+" 手順";
            summary.Text=n==0?label+"   ·   未登録":label+"   ·   計 "+n.ToString("N0")+" 操作   ·   設定時間 "+Step.FormatTime((long)(duration/db.Settings.Speed));
            if(!Playlist && Active.Memo!="")summary.Text+="   /   "+Active.Memo;
            summary.ToolTip="設定時間は待ち時間と連打間隔の合計です。実際にはアプリの応答時間もかかります。";
        }
        TextBox Number(int value,string label,int min,int max,Action<int> change) {
            var box=U.Input(value.ToString(),label,9);
            box.HorizontalContentAlignment=HorizontalAlignment.Center;
            Func<bool> valid=delegate {
                int num;
                bool ok=Int32.TryParse(box.Text,out num) && num>=min && num<=max;
                box.BorderBrush=U.Brush(ok?"Stroke":"Red");
                box.ToolTip=ok?label:label+" は "+min+" 〜 "+max+" で入力";
                return ok;
            };
            box.TextChanged+=delegate {
                if(!valid()) return;
                change(Int32.Parse(box.Text));Changed();UpdateSummary();
            };
            box.GotKeyboardFocus+=delegate{box.SelectAll();};
            box.LostKeyboardFocus+=delegate{if(!valid()) SetStatus(label+" は "+min+" 〜 "+max+" で入力してください。","Red");};
            validators.Add(valid);return box;
        }
        bool ValidateFields() {
            if(validators.All(v=>v())) return true;
            SetStatus("赤い枠の数値を確認してください。","Red");return false;
        }
        void Footer() {
            U.At(footer,U.Line());
            progressTrack=U.At(footer,U.Box(null,"Rail"),0,1);
            progressBar=U.Box(null,"Accent",1);progressBar.HorizontalAlignment=HorizontalAlignment.Left;
            progressBar.Width=0;progressTrack.Child=progressBar;
            var control=U.GridOf(new double[]{-1,0});control.Margin=new Thickness(24,0,24,0);
            U.At(footer,control,0,2);
            var loops=Number(Playlist?db.PlaylistLoops:Active.Loops,"繰り返し回数",1,9999,n=>{if(Playlist)db.PlaylistLoops=n;else Active.Loops=n;});
            loops.Width=64;
            double[] rates={0.25,0.5,1,1.5,2,4};
            var speed=U.Options(rates.Select(n=>n.ToString("0.##")+" ×"),Array.IndexOf(rates,db.Settings.Speed),"再生速度",
                i=>{db.Settings.Speed=rates[i];Changed();UpdateSummary();});
            speed.Width=88;
            var group=U.Row(U.T(Playlist?"リスト全体":"繰り返し",13,"Sub",true),U.Margin(loops,9),U.Margin(U.T("回",13,"Sub"),7),
                U.Margin(U.T("速度",13,"Sub",true),20),U.Margin(speed,8));
            U.At(control,group);editing.Add(group);
            verify=U.B("確認","eye",()=>Play(true),"border","実際には押さず、現在の対象を確認");
            start=U.B("再生  "+db.Settings.PlayKey,"play",StartOrPause,"main");
            stop=U.B("停止  "+db.Settings.StopKey,"stop",Stop,"red","記録と再生をすぐに停止");
            start.MinWidth=122;stop.MinWidth=104;
            verify.Height=start.Height=stop.Height=40;
            U.At(control,U.Row(verify,U.Margin(start,9),U.Margin(stop,9)),1);
            marker=U.Box(null,statusColor,5);marker.Width=marker.Height=8;
            status=U.T(statusText,12.5,"Sub");
            status.ToolTip=statusText;
            saveLabel=U.T(saveText,12,saveColor);
            countLabel=U.T("",13,"Strong",true);
            var bottom=U.GridOf(new double[]{18,-1,0,0});
            U.At(bottom,marker);marker.HorizontalAlignment=HorizontalAlignment.Left;
            U.At(bottom,status,1);U.At(bottom,U.Margin(countLabel,12),2);U.At(bottom,U.Margin(saveLabel,13),3);
            U.At(footer,U.Box(bottom,"Well",0,null,26),0,3);
        }
        void SetStatus(string text,string color="Accent") {
            statusText=text;statusColor=color;
            if(status==null)return;
            status.Text=text;status.ToolTip=text;marker.Background=U.Brush(color);
            status.Foreground=U.Brush(color=="Red"||color=="Gold"?color:"Sub");
        }
        void SaveState(string text,string color) {
            saveText=text;saveColor=color;
            if(saveLabel!=null){saveLabel.Text=text;saveLabel.Foreground=U.Brush(color);}
        }
        void Changed() {
            if(previewMode || trial)return;
            dirty=true;
            SaveState("保存中…","Faint");
            saveTimer.Stop();saveTimer.Start();
        }
        bool Save() {
            if(previewMode || trial)return true;
            try {store.Save(db);dirty=false;SaveState("保存済み","Faint");return true;}
            catch(Exception e) {SaveState("未保存","Red");SetStatus("保存できません  "+e.Message,"Red");return false;}
        }
        void UpdateLocks() {
            foreach(var el in editing)el.IsEnabled=!Locked;
            bool possible=Playlist?db.Playlist.Count>0:Active.Steps.Count>0;
            start.IsEnabled=player!=null&&!verifying || (!Locked && possible);
            stop.IsEnabled=Locked && !busy;
            verify.IsEnabled=!Locked && possible;
            record.IsEnabled=recording || (!Locked&&!Playlist);
            record.Content=U.Row(U.I(recording?"stop":"record",17,"Red"),U.Margin(U.T(recording?"記録終了  "+db.Settings.EndKey:"記録  "+db.Settings.StartKey,13.5,"Red",true),7));
            string action=player==null?"再生  "+db.Settings.PlayKey:player.Paused?"再開":"一時停止";
            start.Content=U.Row(U.I(player==null || player.Paused?"play":"pause",17,"OnFill"),U.Margin(U.T(action,13.5,"OnFill",true),7));
            System.Windows.Automation.AutomationProperties.SetName(start,action);
            System.Windows.Automation.AutomationProperties.SetName(record,recording?"記録終了  "+db.Settings.EndKey:"記録  "+db.Settings.StartKey);
        }
        public void Fault(Exception ex) {
            if(closing)return;
            Stop();SetStatus(ex.GetBaseException().Message,"Red");
        }
    }
}
