using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace MouseMacro {
    public sealed partial class Studio {
        bool Popup(string title,UIElement content,string action="決定",Func<bool> validate=null,
                   double width=464,bool danger=false,FrameworkElement first=null) {
            var win=new Window{Owner=this,Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width-26),
                MaxHeight=SystemParameters.WorkArea.Height-46,SizeToContent=SizeToContent.Height,ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
                FontFamily=U.Font,Background=U.Brush("Paper"),Foreground=U.Brush("Ink"),UseLayoutRounding=true};
            var panel=U.GridOf(null,new[]{0d,-1,0});
            U.At(panel,U.Margin(U.T(title,19,"Ink",true),24,18,24,14));
            U.At(panel,U.Scroll(U.Box(content,"Paper",0,null,24)),0,1);
            var dismiss=U.B(action==null?"閉じる":"キャンセル",null,()=>win.DialogResult=false,"ghost");
            dismiss.IsCancel=true;
            var buttons=U.Row(dismiss);
            if(action!=null) {
                var go=U.B(action,null,()=>{if(validate==null || validate())win.DialogResult=true;},danger?"danger":"main");
                go.IsDefault=!danger;go.MinWidth=102;
                buttons.Children.Add(U.Margin(go,10));
            }
            buttons.HorizontalAlignment=HorizontalAlignment.Right;
            U.At(panel,U.Margin(buttons,24,20,24,20),0,2);
            win.Content=panel;
            if(first!=null)win.ContentRendered+=delegate{first.Focus();if(first is TextBox)((TextBox)first).SelectAll();};
            dialogs++;Keys();
            try {return win.ShowDialog()==true;}
            finally {dialogs--;Keys();}
        }
        int Choices(string title,params string[][] items) {
            int result=-1;
            var panel=U.Col();
            for(int i=0;i<items.Length;i++) {
                var a=items[i];int j=i;
                var content=U.Pair(U.I(a[0],21,a[0]=="trash"?"Red":"Accent"),
                    U.Pair(U.Col(U.T(a[1],14,"Ink",true),U.Margin(U.Wrap(a[2],12.5),0,3)),U.I("next",17)),38,-1);
                var item=U.Tile(U.Margin(content,8,11,14,11),delegate{result=j;Window.GetWindow(panel).Close();},a[1],"Paper","Stroke");
                panel.Children.Add(U.Margin(item,0,4,0,4));
            }
            Popup(title,panel,null);
            return result;
        }
        void NewMacro() {NameMacro(true);}
        void Rename() {NameMacro(false);}
        void NameMacro(bool create) {
            if(Locked || !ValidateFields())return;
            var name=U.Input(create?db.UniqueName("新しいマクロ"):Active.Name,"マクロ名",60);
            var memo=U.Input(create?"":Active.Memo,"メモ",160);
            var hint=U.Wrap("名前はほかのマクロと区別できるものにしてください。",12.5);
            var panel=U.Col(U.Field("マクロ名",name),U.Margin(hint,0,6),U.Margin(U.Field("メモ（任意）",memo),0,13));
            if(!Popup(create?"新規マクロ":"名前とメモを編集",panel,create?"作成":"保存",delegate{
                if(name.Text.Trim().Length>0 && !db.Macros.Any(m=>(create||m!=Active)&&m.Name==name.Text.Trim()))return true;
                hint.Foreground=U.Brush("Red");hint.Text="空欄または同名です。別の名前を入力してください。";name.Focus();return false;
            },464,false,name))return;
            Mark();
            if(create) {
                var m=new Macro();db.Macros.Add(m);db.Current=m.Id;db.PlaylistMode=false;selected=-1;scrollPos=0;
            }
            filter="";Active.Name=name.Text.Trim();Active.Memo=memo.Text.Trim();Commit(create?"マクロを作成しました":"名前とメモを保存しました");
        }
        void MacroOptions() {
            if(Locked || !ValidateFields())return;
            switch(Choices(Target.Short(Active.Name,24)+" の管理",
                new[]{"pen","名前とメモを編集","左側で選んだマクロの情報を編集します"},
                new[]{"copy","マクロを複製","すべての手順を新しい名前で複製します"},
                new[]{"list","再生リストに追加","マクロを順番にまとめて再生できます"},
                new[]{"trash","マクロを削除","再生リストからも外します"})) {
                case 0:Rename();break;
                case 1:
                    Mark();
                    var copy=new Macro{Name=db.UniqueName(Target.Short(Active.Name,53)+" のコピー"),Loops=Active.Loops,
                        Memo=Active.Memo,Steps=Active.Steps.Select(s=>s.Copy()).ToList()};
                    db.Macros.Add(copy);db.Current=copy.Id;selected=0;db.PlaylistMode=false;scrollPos=0;filter="";
                    Commit("マクロを複製しました");break;
                case 2:AddPlaylist();break;
                case 3:
                    if(!Popup("マクロを削除",U.Wrap("「"+Active.Name+"」の "+Active.Steps.Count+" 手順と、再生リスト内の参照を削除します。"),"削除",null,460,true))return;
                    Mark();db.Playlist.RemoveAll(p=>p.MacroId==db.Current);db.Macros.Remove(Active);
                    db.Ensure();selected=selectedList=0;filter="";Commit("削除しました  ·  Ctrl+Z で元に戻せます");break;
            }
        }
        void AddPlaylist() {
            if(Active.Steps.Count==0) {SetStatus("手順のあるマクロを左の一覧から選んでください。","Gold");return;}
            Mark();db.PlaylistMode=true;db.Playlist.Add(new PlaylistRow{MacroId=Active.Id});
            selectedList=db.Playlist.Count-1;scrollPos=double.MaxValue;Commit("「"+Active.Name+"」を再生リストに追加しました");
        }
        void History() {
            var panel=U.Col(U.Wrap("最近の40件をこのPCに保存します。操作を送った後の結果は、対象アプリでも確認してください。"));
            foreach(var log in db.History) {
                string tone=log.State=="中断"?"Red":log.State=="停止" || log.State=="要確認"?"Gold":"Accent";
                var head=U.Pair(U.T(log.Name,14,"Ink",true),U.Chip(log.State,tone,tone=="Accent"?"Soft":tone+"Soft"));
                var time=U.T(log.At.ToString("MM/dd  HH:mm:ss")+"    ·    "+log.Completed+" / "+log.Total+"    ·    "+Step.FormatTime(log.Duration),12,"Sub");
                var card=U.Box(U.Col(head,U.Margin(time,0,5),U.Margin(U.Wrap(log.Note,12.5),0,6)),"Well",10,"Stroke",15,11);
                panel.Children.Add(U.Margin(card,0,11));
            }
            if(db.History.Count==0)panel.Children.Add(U.Margin(U.T("まだ履歴はありません。",14,"Ink",true),0,18));
            Popup("実行履歴",panel,null,null,580);
        }
        void Files() {
            if(Locked || !ValidateFields())return;
            int choice=Choices("読み込み・書き出し",
                new[]{"open","JSON から読み込む","旧版にも対応。取り込んだマクロは実行前にご確認ください"},
                new[]{"save","「"+Target.Short(Active.Name,20)+"」を書き出す","入力する文字、タイトル、アプリのパス、目印画像を含みます"});
            if(choice<0)return;
            dialogs++;Keys();
            try {
                if(choice==0) {
                    var file=new OpenFileDialog{Title="マクロを追加",Filter="マクロ (*.json)|*.json",CheckFileExists=true};
                    if(file.ShowDialog(this)!=true)return;
                    var next=Store.Clone(db);
                    var m=Store.Import(next,file.FileName);next.Current=m.Id;next.PlaylistMode=false;
                    Mark();db=next;filter="";selected=0;scrollPos=0;
                    Commit(m.Steps.Any(s=>s.Legacy)?"旧版を読み込みました。各手順の「変更」で対象を指定してください。":"読み込みました。手順と操作先を確認してください。");
                } else {
                    string name=new string(Active.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).ToArray());
                    var file=new SaveFileDialog{Title="マクロを書き出す",FileName=name+".json",Filter="マクロ (*.json)|*.json",DefaultExt=".json",OverwritePrompt=true};
                    if(file.ShowDialog(this)!=true)return;
                    string path=Path.GetFullPath(file.FileName);
                    if(String.Equals(path,store.FilePath,StringComparison.OrdinalIgnoreCase) || String.Equals(path,store.FilePath+".bak",StringComparison.OrdinalIgnoreCase))
                        throw new IOException("自動保存ファイルとは別の名前を使用してください。");
                    Store.Export(path,db,Active);SetStatus("書き出しました。共有前に内容を確認してください。");
                }
            } catch(Exception ex){SetStatus("ファイル  "+ex.GetBaseException().Message,"Red");}
            finally{dialogs--;Keys();}
        }

        void Settings() {
            if(Locked || !ValidateFields())return;
            var s=db.Settings;
            var dark=U.Check("ダークモード",s.Dark);
            var pointerUI=U.Check("操作先に小さな仮想カーソルを表示",s.Pointer);
            var foreground=U.Check("対象が前面でも、入力が約 2 秒止まれば操作する",s.Foreground);
            var global=U.Check("ほかのアプリでも記録開始・再生キーを有効にする",s.GlobalKeys);
            var busyWait=U.Input(s.BusySeconds.ToString(),"使用中に待つ秒数",2);busyWait.Width=75;
            var keys=Enumerable.Range(1,24).Where(n=>n!=12).Select(n=>"F"+n).ToArray();
            var labels=new[]{"記録開始","記録終了","再生 / 休止","停止"};
            var initial=new[]{s.StartKey,s.EndKey,s.PlayKey,s.StopKey};
            var inputs=new List<ComboBox>();
            var grid=U.GridOf(new[]{-1d,-1,-1,-1});
            for(int i=0;i<4;i++) {
                var key=U.Options(keys,Array.IndexOf(keys,initial[i]),labels[i]);inputs.Add(key);
                U.At(grid,U.Margin(U.Field(labels[i],key),i==0?0:8),i);
            }
            var hint=U.Wrap("通常はこの画面で使えます。記録中の終了キーと作業中の停止キーは、ほかの画面でも使えます。",12.5);
            var panel=U.Col(dark,U.Margin(pointerUI,0,12),
                U.Margin(U.Line(),0,18,0,16),U.T("操作の競合",14,"Ink",true),
                U.Margin(foreground,0,12),
                U.Margin(U.Wrap("対象を手前で操作している間は待機します。アプリ自身がフォーカスを移す場合があります。",12.5),0,6),
                U.Margin(U.Row(U.T("使用中に待つ秒数",13,"Sub"),U.Margin(busyWait,12),U.Margin(U.T("秒（0〜60）",12.5,"Sub"),6)),0,10),
                U.Margin(U.Line(),0,16,0,14),grid,U.Margin(global,0,12),U.Margin(hint,0,7),
                U.Margin(U.Box(U.Col(U.T("使い方",13,"Strong",true),
                    U.Margin(U.Wrap("練習画面で動きを試す → 手順を追加 → 確認 → 再生。位置と画像は中心にマウスを合わせて取得します。",12.5),0,4),
                    U.Margin(U.Wrap("Ctrl+N  新規    Ctrl+D  行の複製    Ctrl+Z / Y  行操作の取り消し・やり直し",12),0,5)),
                    "Well",9,"Stroke",14,11),0,15),
                U.Margin(U.Wrap("Mouse Macro Studio  2.0.0    ·    保存先  %LOCALAPPDATA%\\MouseMacroStudio",11.8),0,9));
            int seconds=0;
            if(!Popup("設定と使い方",panel,"保存",delegate{
                if(!int.TryParse(busyWait.Text,out seconds) || seconds<0 || seconds>60){
                    busyWait.Focus();busyWait.BorderBrush=U.Brush("Red");return false;
                }
                if(inputs.Any(c=>c.SelectedIndex<0) || inputs.Select(c=>c.SelectedIndex).Distinct().Count()!=4) {
                    hint.Text="4つの操作には、それぞれ異なるキーを選んでください。";hint.Foreground=U.Brush("Red");return false;
                }
                return true;
            },560))return;
            s.Dark=dark.IsChecked==true;s.Pointer=pointerUI.IsChecked==true;s.Foreground=foreground.IsChecked==true;
            s.BusySeconds=seconds;s.GlobalKeys=global.IsChecked==true;
            s.UseShortcuts(inputs.Select(input=>(string)input.SelectedItem).ToArray());
            U.Theme(s.Dark);Commit("設定を更新しました");Keys();
        }
        void AddMenu() {
            if(Locked || !ValidateFields())return;
            if(Playlist){AddPlaylist();return;}
            switch(Choices("手順を追加",
                new[]{"cursor","ボタン・入力欄","ボタン、文字入力、チェック、リスト項目を選択"},
                new[]{"location","位置を指定","ウィンドウの内側に固定した位置をクリック"},
                new[]{"image","画像を探す","取得したアイコンと一致する場所をクリック"},
                new[]{"clock","時間を待つ","次の操作まで間を空ける"},
                new[]{"eye","表示を待つ","指定した項目が操作可能になるまで待機"})) {
                case 0:ChooseElement(false);break;
                case 1:BeginPick("point",false);break;
                case 2:BeginPick("image",false);break;
                case 3:PutStep(new Step{Action="delay",Delay=1000},null,false);break;
                case 4:ChooseElement(false,true);break;
            }
        }
        bool PickPrompt(string mode,ref int edge) {
            bool image=mode=="image";
            var panel=U.Col(U.Wrap("取得開始後、4 秒以内に対象の中央にマウスを合わせてください。クリックは不要です。"),
                U.Margin(U.Wrap("対象のウィンドウは表示したままにしてください。"+db.Settings.StopKey+" で中止できます。",12.5),0,9));
            int[] sizes={20,28,40,56,72,96};
            var choose=U.Options(sizes.Select(x=>x+" × "+x+" px"),2,"画像の範囲");
            if(image) {
                panel.Children.Add(U.Margin(U.Field("保存する目印の範囲",choose),0,16));
                panel.Children.Add(U.Margin(U.Wrap("小さな目印をこのPCに保存し、再生時にウィンドウ内から探します。周囲が変化する場合は小さめに。",12.5),0,8));
            }
            panel.Children.Add(U.Margin(U.Box(U.Wrap("背景クリックに対応したアプリ向けです。ゲームでは利用規約を確認し、まず1回だけお試しください。",12.5,"Gold"),"GoldSoft",9,null,13,9),0,13));
            if(!Popup(image?"画像を探す":"位置を指定",panel,"取得開始"))return false;
            edge=sizes[choose.SelectedIndex];return true;
        }

        T ChooseRow<T>(string title,string help,List<T> items,Func<T,string> caption,CheckBox extra=null) where T:class {
            var query=U.Input("","対象を絞り込み",120);
            var results=new ListBox{Height=282,Background=U.Brush("Well"),Foreground=U.Brush("Ink"),
                BorderThickness=new Thickness(1),BorderBrush=U.Brush("Stroke"),FontSize=14,Padding=new Thickness(5)};
            ScrollViewer.SetHorizontalScrollBarVisibility(results,ScrollBarVisibility.Disabled);
            var note=U.Wrap(help,12.5);
            Action refresh=delegate{
                results.Items.Clear();
                foreach(var row in items) {
                    string text=caption(row);
                    if(text.IndexOf(query.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
                    var item=new ListBoxItem{Content=text,Tag=row,Padding=new Thickness(9,8,9,8),ToolTip=text};
                    results.Items.Add(item);
                }
                note.Text=results.Items.Count==0?"一致する項目はありません。":help;
            };
            query.TextChanged+=delegate{refresh();};refresh();
            var panel=U.Col(U.Field("検索",query),U.Margin(results,0,10),U.Margin(note,0,8));
            if(extra!=null)panel.Children.Add(U.Margin(extra,0,12));
            if(!Popup(title,panel,"選択",delegate{
                if(results.SelectedItem!=null)return true;
                note.Text="一覧で対象を選んでください。";note.Foreground=U.Brush("Gold");return false;
            },624,false,query))return null;
            return (T)((ListBoxItem)results.SelectedItem).Tag;
        }
        LiveWindow PickWindow(CheckBox all=null) {
            var windows=LiveWindow.List();
            if(windows.Count==0) {SetStatus("対象アプリを開いてください。","Gold");return null;}
            return ChooseRow("操作するウィンドウ","同名の画面があるときは、末尾のプロセス番号とハンドルを確認してください。",windows,
                w=>w.Info.Caption+"   ·   "+w.Pid+" / "+w.H.ToInt64().ToString("X"),all);
        }
        async void ChooseElement(bool replace,bool wait=false) {
            if(Locked || !ValidateFields())return;
            if(replace && Current!=null && Current.Action=="wait")wait=true;
            var target=PickWindow();if(target==null)return;
            busy=true;UpdateLocks();Keys();
            try {
                SetStatus("アプリの項目を読み込んでいます…");
                var list=await Task.Run(delegate{
                    target.Check(true);return new Direct().Scan(target);
                });
                if(list.Count==0){SetStatus("使える項目が見つかりません。位置や画像で指定できます。","Gold");return;}
                var item=ChooseRow(wait?"表示を待つ項目":"操作する項目",
                    "操作可能な項目を最大 200 件表示します。入力する文字は後で設定できます。",list,
                    s=>s.Name+"    "+Target.Short(s.Description,44)+"    "+(String.IsNullOrEmpty(s.AutoId)?"":"#"+Target.Short(s.AutoId,25)+"    ")+s.X+", "+s.Y);
                if(item==null) {SetStatus("項目の選択を中止しました。");return;}
                if(wait)item.Action="wait";
                await Task.Run(delegate{
                    target.Check(true);
                    if(new Direct().Resolve(target,item)==null) throw new InvalidOperationException("項目が変わりました。選択し直してください。");
                });
                PutStep(item,target,replace);
            } catch(Exception e){SetStatus(e.GetBaseException().Message,"Red");}
            finally {busy=false;UpdateLocks();Keys();}
        }
        async void ChangeTarget() {
            if(Locked || Current==null || !ValidateFields())return;
            var old=Current;
            var linked=Active.Steps.Where(s=>s.UsesWindow && (old.Legacy?s.Legacy:!s.Legacy && s.TargetId==old.TargetId)).ToList();
            var option=linked.Count>1?U.Check(old.Legacy?"旧座標 "+linked.Count+" 件をまとめてこの画面に割り当てる":
                "このマクロで同じ画面を使う "+linked.Count+" 件をまとめて変更",false):null;
            var target=PickWindow(option);if(target==null)return;
            if(option==null || option.IsChecked!=true)linked=new List<Step>{old};
            busy=true;UpdateLocks();Keys();
            try {
                SetStatus("新しい対象を確認中…");
                var converted=await Task.Run(delegate{
                    target.Check(true);
                    var rows=new List<Step>();
                    foreach(var s in linked) {
                        if(s.Legacy) rows.Add(Capture.Migrate(s,target));
                        else {
                            var change=s.Copy();change.Id=s.Id;
                            if(change.Action=="point") {
                                var size=OS.Client(target.H);
                                if(change.Width!=size.Width || change.Height!=size.Height || change.Dpi!=(int)OS.GetDpiForWindow(target.H))
                                    throw new InvalidOperationException("サイズか倍率が変わりました。「再取得」で位置を指定してください。");
                                var child=OS.AtClient(target.H,new Pt(s.X,s.Y));
                                if(s.ChildClass!=OS.ClassName(child))
                                    throw new InvalidOperationException("指定位置の種類が変わりました。「再取得」をお使いください。");
                            }
                            rows.Add(change);
                        }
                    }
                    return rows;
                });
                Mark();string id=bindings.Register(db,target);
                for(int i=0;i<linked.Count;i++) {
                    converted[i].TargetId=id;Active.Steps[Active.Steps.IndexOf(linked[i])]=converted[i];
                }
                Commit(linked.Count+" 件の対象を更新しました。「確認」で手順を点検できます。");
            } catch(Exception ex){SetStatus(ex.GetBaseException().Message,"Red");}
            finally{busy=false;UpdateLocks();Keys();}
        }
    }
}
