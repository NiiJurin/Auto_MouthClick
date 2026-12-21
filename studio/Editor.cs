using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;

namespace MouseMacro {
    public sealed partial class Studio {
        int Index {get{return Playlist?selectedList:selected;}}
        int Length {get{return Playlist?db.Playlist.Count:Active.Steps.Count;}}
        void SelectRow(int row) {if(Playlist)selectedList=row;else selected=row;}
        const string DragKey="MouseMacroStudio.LocalRow";
        readonly string sessionId=Guid.NewGuid().ToString("N");

        void Editor() {
            editing.Add(body);
            var bar=U.GridOf(new double[]{-1,0});
            var tabSteps=U.B("手順","bars",()=>Tab(false),Playlist?"ghost":"chosen");
            var tabPlay=U.B("再生リスト","list",()=>Tab(true),Playlist?"chosen":"ghost");
            U.At(bar,U.Row(tabSteps,U.Margin(tabPlay,4)));
            var u=U.B(null,"back",()=>Restore(false),"ghost","元に戻す  Ctrl+Z");
            var r=U.B(null,"forward",()=>Restore(true),"ghost","やり直す  Ctrl+Y");
            u.IsEnabled=undo.Count>0;r.IsEnabled=redo.Count>0;
            var add=U.B(Playlist?"選択中を追加":"手順を追加","plus",AddMenu,"border",Playlist?"左で選んだマクロを登録":"操作方法を選ぶ");
            U.At(bar,U.Row(u,r,U.Margin(add,10)),1);
            var frame=U.Box(bar,"Paper",0,"Stroke",24);
            frame.BorderThickness=new Thickness(0,1,0,1);
            U.At(body,frame);
            steps=null;stepScroll=null;
            if(Length==0) {
                U.At(body,Welcome(),0,1);return;
            }
            if(Index<0 || Index>=Length) SelectRow(0);
            var grid=U.GridOf(new double[]{-1,302});
            var list=U.GridOf(null,new double[]{43,-1,51});
            var caption=U.Pair(U.T(Playlist?"再生する順序":"操作の順序",13,"Sub",true),U.T("ドラッグで並べ替え",12,"Faint"));
            U.At(list,U.Margin(caption,23,3,20,0));
            steps=U.Col();
            stepScroll=U.Scroll(steps);
            RefreshRows();
            U.At(list,U.Margin(stepScroll,14,0,12,0),0,1);
            var tools=U.Row(U.B(null,"up",()=>Move(Index,Index-1),"ghost","上へ移動"),
                U.B(null,"down",()=>Move(Index,Index+1),"ghost","下へ移動"),
                U.B(null,"copy",CopyRow,"ghost","この行を複製"),
                U.B(null,"trash",DeleteRow,"ghost","この行を削除"));
            tools.Children[0].IsEnabled=Index>0;tools.Children[1].IsEnabled=Index<Length-1;
            var extras=Playlist?U.B("全て外す",null,ClearPlaylist,"ghost"):U.B("ここから再生","step",()=>Play(false,selected,false),"ghost","この行から末尾まで1回実行");
            U.At(list,U.Margin(U.Pair(tools,extras),15,0,14,2),0,2);
            U.At(grid,list);
            var detail=U.Box(U.Scroll(Playlist?ListDetail():StepDetail()),"Well",0,"Stroke");
            detail.BorderThickness=new Thickness(1,0,0,0);
            U.At(grid,detail,1);
            U.At(body,grid,0,1);
            var view=stepScroll;var row=steps.Children[Index];
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                if(view!=stepScroll)return;
                view.ScrollToVerticalOffset(scrollPos);
                var target=row as FrameworkElement;
                if(target!=null) target.BringIntoView();
            }));
        }
        UIElement Welcome() {
            var wrap=U.Col();wrap.VerticalAlignment=VerticalAlignment.Center;
            if(!Playlist) {
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Welcome.xaml"))
                    wrap.Children.Add((FrameworkElement)XamlReader.Load(stream));
            } else {
                var tile=U.Box(U.I("list",39,"Accent"),"Soft",18);
                tile.Width=tile.Height=74;tile.HorizontalAlignment=HorizontalAlignment.Center;
                wrap.Children.Add(tile);
            }
            var title=U.T(Playlist?"マクロを順番に再生":"最初の操作を追加しましょう",21,"Ink",true);
            title.HorizontalAlignment=HorizontalAlignment.Center;
            wrap.Children.Add(U.Margin(title,0,13));
            var desc=U.Wrap(Playlist?"左の一覧でマクロを選び、リストに追加してください。":
                "クリックを記録するか、下から対象の指定方法を選べます。",13.5);
            desc.HorizontalAlignment=HorizontalAlignment.Center;
            wrap.Children.Add(U.Margin(desc,0,7));
            if(Playlist) {
                var add=U.B("「"+Target.Short(Active.Name,20)+"」を追加","plus",AddMenu,"main");
                add.HorizontalAlignment=HorizontalAlignment.Center;wrap.Children.Add(U.Margin(add,0,23));
            } else {
                var options=U.GridOf(new double[]{-1,12,-1,12,-1});
                options.MaxWidth=679;
                U.At(options,Choice("cursor","ボタン・入力欄","アプリから項目を選択","Accent","Soft",()=>ChooseElement(false)));
                U.At(options,Choice("location","位置を指定","決まった場所を連打","Blue","BlueSoft",()=>BeginPick("point",false)),2);
                U.At(options,Choice("image","画像を探す","動くアイコンを追跡","Purple","PurpleSoft",()=>BeginPick("image",false)),4);
                wrap.Children.Add(U.Margin(options,10,24,10,0));
                var tryDemo=U.B("練習画面で試す","video",StartPractice,"link");
                tryDemo.HorizontalAlignment=HorizontalAlignment.Center;wrap.Children.Add(U.Margin(tryDemo,0,15));
            }
            return U.Scroll(U.Margin(wrap,7,8,7,9));
        }
        Button Choice(string icon,string title,string detail,string ink,string bg,Action click) {
            var sym=U.Box(U.I(icon,21,ink),bg,10);sym.Height=sym.Width=38;sym.HorizontalAlignment=HorizontalAlignment.Left;
            var line=U.Pair(sym,U.I("next",15,"Faint"));
            return U.Tile(U.Margin(U.Col(line,U.Margin(U.T(title,15,"Ink",true),0,9),U.Margin(U.T(detail,12.5,"Sub"),0,3)),16,14,16,15),
                          click,title,"Paper","Stroke");
        }
        void RefreshRows() {
            if(steps==null) return;
            steps.Children.Clear();indicators.Clear();
            for(int n=0;n<Length;n++) {
                int k=n;bool current=k==Index;
                var row=U.GridOf(new double[]{16,30,42,-1,0});
                U.At(row,U.I("grip",14,"Faint"));
                var no=U.T((k+1).ToString("00"),12,current?"Accent":"Faint",true);
                no.HorizontalAlignment=HorizontalAlignment.Center;U.At(row,no,1);
                var title=U.Col();title.VerticalAlignment=VerticalAlignment.Center;
                string name,detail,side,id;
                if(Playlist) {
                    var part=db.Playlist[k];
                    var m=db.Macros.Find(macro=>macro.Id==part.MacroId);
                    name=m==null?"参照エラー":m.Name;
                    detail=m==null?"選び直してください":m.Steps.Count+" 手順";
                    side="× "+part.Loops;id=part.Id;
                    var badge=U.Box(U.I("bars",19,"Accent"),"Soft",9);badge.Width=badge.Height=36;U.At(row,badge,2);
                } else {
                    var s=Active.Steps[k];id=s.Id;
                    U.At(row,U.Badge(s),2);
                    var target=db.FindTarget(s.TargetId);
                    name=s.Name;
                    detail=(target==null?"":target.App+"  ·  ")+s.Description;
                    if(s.Legacy) detail="対象の設定が必要です";
                    side=s.Times>1?"× "+s.Times+(s.Delay>0?"\n"+Step.FormatTime(s.Delay):""):s.Delay>0 && s.Action!="delay"?Step.FormatTime(s.Delay):"";
                }
                title.Children.Add(U.T(name,14,"Ink",true));
                title.Children.Add(U.Margin(U.T(detail,12.2,"Sub"),0,3));
                U.At(row,U.Margin(title,9,0,6,0),3);
                var counts=U.T(side,12,"Sub",true);counts.TextAlignment=TextAlignment.Right;U.At(row,counts,4);
                var bar=U.Box(null,current?"Accent":"clear",2);bar.Width=3;bar.Height=30;
                indicators[id]=bar;
                var content=U.Pair(bar,U.Margin(row,5,0,13),3,-1);
                var item=U.Tile(content,()=>Select(k),name,current?"Soft":"Paper",current?"Accent":"Stroke",68);
                item.ToolTip=detail;item.Margin=new Thickness(0,0,0,8);item.AllowDrop=true;
                Point down=new Point();
                item.PreviewMouseLeftButtonDown+=(o,e)=>{down=e.GetPosition(this);};
                item.PreviewMouseMove+=delegate(object sender,MouseEventArgs e) {
                    if(e.LeftButton==MouseButtonState.Pressed && item.IsMouseCaptured && Math.Abs(e.GetPosition(this).Y-down.Y)>7) {
                        item.ReleaseMouseCapture();
                        DragDrop.DoDragDrop(item,new DataObject(DragKey,sessionId+"-"+k),DragDropEffects.Move);
                    }
                };
                item.Drop+=delegate(object sender,DragEventArgs e){
                    if(!e.Data.GetDataPresent(DragKey,false))return;
                    var v=e.Data.GetData(DragKey,false) as string;
                    int src;
                    if(v!=null && v.StartsWith(sessionId+"-") && int.TryParse(v.Substring(sessionId.Length+1),out src)) Move(src,k);
                };
                steps.Children.Add(item);
            }
        }

        StackPanel ListDetail() {
            var part=db.Playlist[selectedList];
            var list=U.Col(U.T("リストの設定",16,"Ink",true));
            var choose=U.Options(db.Macros.Select(m=>m.Name),db.Macros.FindIndex(m=>m.Id==part.MacroId),"マクロ",
                n=>{Mark();part.MacroId=db.Macros[n].Id;Commit();});
            var loops=Number(part.Loops,"このマクロの回数",1,9999,n=>{part.Loops=n;RefreshRows();});
            list.Children.Add(U.Margin(U.Field("再生するマクロ",choose),0,21));
            list.Children.Add(U.Margin(U.Field("このマクロの回数",loops),0,17));
            list.Children.Add(U.Margin(U.Wrap("再生リスト全体の繰り返し回数は下のバーで設定します。"),0,18));
            list.Children.Add(U.Margin(U.B("このマクロを編集","pen",delegate{
                db.Current=part.MacroId;selected=0;Tab(false);
            }),0,20));
            return U.Margin(list,21,21,21,24);
        }
        StackPanel StepDetail() {
            var s=Current;
            var list=U.Col(U.Pair(U.T("手順の設定",16,"Ink",true),U.Chip((selected+1).ToString("00"))));
            var info=U.Row(U.Badge(s,31),U.Margin(U.T(s.Name,14,"Ink",true),8));
            list.Children.Add(U.Margin(info,0,18));
            if(s.UsesWindow) {
                var target=db.FindTarget(s.TargetId);
                var desc=U.T(target==null?"未設定":target.App,13.5,target==null?"Gold":"Ink",true);
                var change=U.B("変更",null,ChangeTarget,"link");change.Padding=new Thickness(5,2,5,2);change.MinHeight=26;
                var block=U.Col(U.Pair(desc,change),U.Margin(U.T(target==null?"操作先を指定してください":target.Title,12,"Sub"),0,3));
                var card=U.Box(block,"Paper",8,"Stroke",10,8);
                card.ToolTip=target==null?"対象を指定":target.Caption;
                list.Children.Add(U.Margin(card,0,12));
            }
            if(s.Legacy) {
                list.Children.Add(U.Margin(U.Wrap("旧版の画面座標  X "+s.X+"  Y "+s.Y+"。旧版と同じ位置に対象を置き「変更」で割り当てます。",12.5,"Gold"),0,14));
            }
            if(s.AtPoint) {
                if(s.Action=="point") {
                    var x=Number(s.X,"X 座標",s.Legacy?-99999:0,s.Width>0?s.Width-1:99999,n=>{s.X=n;RefreshRows();});
                    var y=Number(s.Y,"Y 座標",s.Legacy?-99999:0,s.Height>0?s.Height-1:99999,n=>{s.Y=n;RefreshRows();});
                    list.Children.Add(U.Margin(U.Pair(U.Field("X",x),U.Margin(U.Field("Y",y),10),-1,-1),0,13));
                } else {
                    try {
                        var frame=BitmapFrame.Create(new MemoryStream(Convert.FromBase64String(s.Picture)),BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                        var img=new Image{Source=frame,Width=46,Height=46,Stretch=Stretch.Uniform};
                        var match=U.Field("一致度（%）",Number(s.Threshold,"一致度",80,100,n=>{s.Threshold=n;RefreshRows();}));
                        var wait=U.Field("探索時間（ms）",Number(s.ImageWait,"画像の探索時間",0,600000,n=>s.ImageWait=n));
                        wait.ToolTip="画像が現れるまで待ちます。0 ならすぐ判定します。押した後の自動再送はしません。";
                        var tune=U.Pair(match,U.Margin(wait,9),-0.87,-1.2);
                        list.Children.Add(U.Margin(U.Pair(U.Box(img,"Paper",7,"Stroke",4,4),U.Margin(tune,10),0,-1),0,14));
                    } catch {list.Children.Add(U.Wrap("画像を再取得してください。",12,"Red"));}
                }
                var mouse=U.Options(new[]{"左クリック","右クリック","中クリック"},s.Mouse=="right"?1:s.Mouse=="middle"?2:0,"ボタン",
                    i=>{s.Mouse=new[]{"left","right","middle"}[i];Changed();RefreshRows();});
                var pick=U.B("再取得","location",()=>BeginPick(s.Action,true));
                list.Children.Add(U.Margin(U.Pair(mouse,U.Margin(pick,7)),0,11));
            } else if(s.UsesWindow) {
                var note=U.T(s.Description,13,"Sub");note.ToolTip=s.Description;
                var select=U.B(null,"pen",()=>ChooseElement(true),"ghost","項目を変更");
                list.Children.Add(U.Margin(U.Pair(note,select),0,9));
            }
            if(s.Action=="text") {
                var input=U.Input(s.Text,"入力する文字",4000);input.TextWrapping=TextWrapping.Wrap;
                input.AcceptsReturn=true;input.Height=68;input.VerticalContentAlignment=VerticalAlignment.Top;
                input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
                input.TextChanged+=delegate{s.Text=input.Text;Changed();};
                list.Children.Add(U.Margin(U.Field("入力する文字  ·  値を置き換えます",input),0,9));
                list.Children.Add(U.Margin(U.Wrap("保存されるため、パスワードや認証コードは入力しないでください。",11.8),0,6));
            }
            if(s.Action=="wait") {
                list.Children.Add(U.Margin(U.Field("制限時間（ms）",Number(s.Timeout,"制限時間",100,600000,n=>s.Timeout=n)),0,10));
            }
            var delay=Number(s.Delay,"待ち時間",s.Action=="delay"?1:0,86400000,n=>{s.Delay=n;RefreshRows();});
            if(s.Action=="delay" || s.Action=="wait") list.Children.Add(U.Margin(U.Field("待ち時間（ms）",delay),0,14));
            else {
                var interval=Number(s.Interval,"間隔",50,3600000,n=>s.Interval=n);
                interval.IsEnabled=s.Times>1;
                var times=Number(s.Times,"実行回数",1,9999,n=>{s.Times=n;interval.IsEnabled=n>1;RefreshRows();});
                list.Children.Add(U.Margin(U.Field("開始前の待ち時間（ms）",delay),0,14));
                list.Children.Add(U.Margin(U.Pair(U.Field("実行回数",times),U.Margin(U.Field("間隔（ms）",interval),10),-1,-1),0,12));
            }
            list.Children.Add(U.Margin(U.Line(),0,18));
            list.Children.Add(U.Margin(U.B("この手順だけ実行","play",()=>Play(false,selected,true)),0,14));
            return U.Margin(list,20,17,20,12);
        }
        void Tab(bool mode) {
            if(!ValidateFields())return;
            db.PlaylistMode=mode;scrollPos=0;Changed();Build();
        }
        void Select(int index) {
            if(Locked || !ValidateFields()) return;
            scrollPos=stepScroll==null?0:stepScroll.VerticalOffset;
            SelectRow(index);Build();
        }
        void Mark() {
            if(stepScroll!=null) scrollPos=stepScroll.VerticalOffset;
            undo.Add(Store.Json().Serialize(db));redo.Clear();
            while(undo.Count>25 || (undo.Count>1 && undo.Sum(t=>(long)t.Length)>16000000))undo.RemoveAt(0);
        }
        void Commit(string text="変更しました") {
            Changed();SetStatus(text);Build();
        }
        void Restore(bool forward) {
            if(Locked)return;
            var from=forward?redo:undo;var to=forward?undo:redo;
            if(from.Count==0)return;
            var prev=Store.Json().Deserialize<Library>(from.Last());
            prev.History=db.History;prev.Settings=db.Settings;
            to.Add(Store.Json().Serialize(db));from.RemoveAt(from.Count-1);
            db=prev;Commit(forward?"やり直しました":"元に戻しました");
        }
        void Move(int from,int to) {
            if(Locked || from<0 || from>=Length || to<0 || to>=Length || from==to || !ValidateFields())return;
            Mark();
            if(Playlist) {var item=db.Playlist[from];db.Playlist.RemoveAt(from);db.Playlist.Insert(to,item);}
            else {var item=Active.Steps[from];Active.Steps.RemoveAt(from);Active.Steps.Insert(to,item);}
            SelectRow(to);Commit("順序を変更しました");
        }
        void CopyRow() {
            if(Locked || Index<0 || Index>=Length || !ValidateFields())return;
            Mark();int to=Index+1;
            if(Playlist) {
                var p=db.Playlist[Index]; db.Playlist.Insert(to,new PlaylistRow{MacroId=p.MacroId,Loops=p.Loops});
            } else Active.Steps.Insert(to,Current.Copy());
            SelectRow(to);Commit("複製しました");
        }
        void DeleteRow() {
            if(Locked || Index<0 || Index>=Length)return;
            Mark();
            if(Playlist)db.Playlist.RemoveAt(Index);else Active.Steps.RemoveAt(Index);
            SelectRow(Math.Min(Index,Length-1)); Commit("行を削除しました  ·  Ctrl+Z で元に戻せます");
        }
        void ClearPlaylist() {
            if(Locked)return;Mark();db.Playlist.Clear();selectedList=-1;Commit("リストを空にしました");
        }
    }
}
