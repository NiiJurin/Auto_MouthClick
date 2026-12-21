using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using K=System.Windows.Input.Key;

namespace MouseMacro {
    public sealed partial class Studio {
        Player player;
        CancellationTokenSource cancel;
        readonly List<Task<Captured>> taps=new List<Task<Captured>>();
        const int BeginKey=11,FinishKey=12,RunKey=13,AbortKey=14;
        int dialogs;
        bool ending;

        void Keys() {
            if(hooks==null || closing) return;
            hooks.ClearKeys();
            if(dialogs>0)return;
            var p=db.Settings;
            if((recording || capturing || player!=null) && !hooks.Register(AbortKey,p.StopKey))
                throw new InvalidOperationException(p.StopKey+" が他のアプリで使用中です。設定で停止キーを変更してください。");
            if(recording && !hooks.Register(FinishKey,p.EndKey))
                SetStatus("記録終了キーを登録できません。"+p.StopKey+" で終了します。","Gold");
            if(p.GlobalKeys && !Locked) {
                bool a=hooks.Register(BeginKey,p.StartKey), b=hooks.Register(RunKey,p.PlayKey);
                if(!a || !b) SetStatus("他のアプリとキーが重複しました。この画面のボタンを使えます。","Gold");
            }
        }
        void HotKey(int id) {
            if(closing || dialogs>0 || !IsEnabled || ending)return;
            if(id==AbortKey)Stop();
            else if(id==FinishKey && recording)ToggleRecord();
            else if(id==BeginKey && !Locked && !Playlist)ToggleRecord();
            else if(id==RunKey && !Locked)StartOrPause();
        }
        void Key(object sender,KeyEventArgs e) {
            if(dialogs>0 || closing || ending || !IsEnabled)return;
            var prefs=db.Settings;
            K k=e.Key;
            if(Keyboard.Modifiers==ModifierKeys.None) {
                int id=k.ToString()==prefs.StartKey?BeginKey:k.ToString()==prefs.EndKey?FinishKey:
                       k.ToString()==prefs.PlayKey?RunKey:k.ToString()==prefs.StopKey?AbortKey:0;
                if(id!=0) {
                    e.Handled=true;
                    if(e.IsRepeat || (hooks!=null && hooks.Registered(id))) return;
                    if(id==RunKey && player!=null)StartOrPause();else HotKey(id);
                    return;
                }
                if(k==K.Escape && Locked) {Stop();e.Handled=true;return;}
            }
            if(Locked || e.IsRepeat)return;
            if(Keyboard.Modifiers==ModifierKeys.Control && k==K.N) {NewMacro();e.Handled=true;return;}
            if(e.OriginalSource is TextBox || Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox) return;
            if(Keyboard.Modifiers==ModifierKeys.Control) {
                if(k==K.Z || k==K.Y) {Restore(k==K.Y);e.Handled=true;}
                if(k==K.D) {CopyRow();e.Handled=true;}
            }
            if(Keyboard.Modifiers==ModifierKeys.None && k==K.Delete) {DeleteRow();e.Handled=true;}
        }

        void StartOrPause() {
            if(player==null) {Play(false);return;}
            if(verifying || cancel.IsCancellationRequested)return;
            player.Paused=!player.Paused;
            if(player.Paused && pointer!=null)pointer.Clear();
            SetStatus(player.Paused?"一時停止中。再開で続きを実行します。":"再開しました",player.Paused?"Gold":"Accent");
            UpdateLocks();
        }
        void Stop() {
            if(recording) {ToggleRecord();return;}
            if(cancel!=null && !cancel.IsCancellationRequested) {
                cancel.Cancel();
                if(pointer!=null)pointer.Clear();
                SetStatus("停止中…  次の操作には進みません。","Gold");
                start.IsEnabled=false;stop.IsEnabled=false;
            }
        }
        void ShowProgress(Notice info) {
            if(player==null || player.Paused || cancel.IsCancellationRequested)return;
            SetStatus(info.Detail);
            countLabel.Text=info.Done+" / "+info.Total;
            progressBar.Width=progressTrack.ActualWidth*info.Done/Math.Max(1,info.Total);
            foreach(var e in indicators) e.Value.Background=U.Brush(e.Key==info.StepId?"Accent":"clear");
        }
        async void Play(bool check,int from=-1,bool one=false) {
            if(Locked || dialogs>0 || !ValidateFields()) return;
            RunLog log=null;
            try {
                var plan=Plan.Build(db,Playlist,from,one,check);
                cancel=new CancellationTokenSource();
                verifying=check;
                player=new Player(plan,bindings,cancel.Token,check);
                if(hooks!=null) {
                    Keys();hooks.WatchForeground();player.Visits=hooks.Visits;
                }
                var currentPlayer=player;
                player.Progress=notice=>Dispatcher.BeginInvoke(new Action(delegate {
                    if(currentPlayer==player) ShowProgress(notice);
                }));
                if(db.Settings.Pointer && !previewMode) {
                    if(pointer==null)pointer=new Pointer();
                    player.Pointer=pt=>Dispatcher.BeginInvoke(new Action(delegate{
                        if(currentPlayer==player && !player.Paused && !cancel.IsCancellationRequested)pointer.Indicate(pt);
                    }));
                }
                UpdateLocks();
                progressBar.Background=U.Brush("Accent");
                progressBar.Width=0;
                SetStatus(check?"操作先を確認中…":"再生を準備中…");
                log=await Task.Run(()=>currentPlayer.Run());
            } catch(Exception ex) {SetStatus(ex.GetBaseException().Message,"Red");}
            finally {
                if(hooks!=null)hooks.StopWatching();
                player=null;verifying=false;
                if(pointer!=null)pointer.Clear();
                if(cancel!=null) {cancel.Dispose();cancel=null;}
                if(log!=null) {
                    db.History.Insert(0,log);
                    if(db.History.Count>40)db.History.RemoveRange(40,db.History.Count-40);
                    Changed();
                    bool done=log.State=="確認済み" || log.State=="実行済み";
                    var color=done?"Accent":log.State=="中断"?"Red":"Gold";
                    progressBar.Background=U.Brush(color);
                    progressBar.Width=progressTrack.ActualWidth*log.Completed/Math.Max(1,log.Total);
                    countLabel.Text=log.Completed+" / "+log.Total+"   ·   "+Step.FormatTime(log.Duration);
                    SetStatus(log.State+"   "+log.Note,color);
                }
                RefreshRows(); UpdateLocks();Keys();
            }
        }

        void Received(Tap tap) {
            if(!recording || ending)return;
            if(taps.Count>=1000) {
                if(taps.Count==1000)Dispatcher.BeginInvoke(new Action(delegate{if(recording)ToggleRecord();}));
                return;
            }
            taps.Add(Task.Run(delegate{
                try {return Capture.Inspect(tap,"auto");}
                catch(Exception ex) {return new Captured{Error=ex.GetBaseException().Message};}
            }));
            Dispatcher.BeginInvoke(new Action(delegate{
                if(recording)countLabel.Text=taps.Count+" クリック";
            }));
        }
        async void ToggleRecord() {
            if(ending || Playlist || hooks==null || dialogs>0)return;
            if(recording) {
                ending=true;hooks.StopRecording();
                recording=false;busy=true;UpdateLocks();Keys();
                SetStatus("クリックを手順に変換しています…");
                try {
                    var result=await Task.WhenAll(taps);
                    var good=result.Where(c=>c.Step!=null).ToList();
                    if(good.Count>0) {
                        Mark();
                        foreach(var item in good) {
                            item.Step.TargetId=bindings.Register(db,item.Window);
                            Active.Steps.Add(item.Step);
                        }
                        selected=Active.Steps.Count-1;
                        Changed();scrollPos=double.MaxValue;
                    }
                    string text=good.Count+" 件を追加しました";
                    int missed=result.Length-good.Count;
                    if(missed!=0)text+="  ·  "+missed+"件を除外  "+result.First(c=>c.Step==null).Error;
                    else if(result.Length==0)text="クリックは記録されませんでした。";
                    else text+="。再生前に対象と位置を確認してください。";
                    SetStatus(text,missed>0?"Gold":"Accent");
                } catch(Exception ex) {SetStatus(ex.GetBaseException().Message,"Red");}
                finally {taps.Clear();busy=false;ending=false;Build();Keys();}
                return;
            }
            if(Locked || !ValidateFields())return;
            try {
                recording=true;taps.Clear();
                SetStatus("記録中  ·  ほかのアプリをクリックしてください。"+db.Settings.EndKey+" で終了。キー入力は記録しません。","Red");
                Keys();hooks.StartRecording();UpdateLocks();countLabel.Text="0 クリック";
            } catch(Exception ex) {
                hooks.StopRecording();recording=false;UpdateLocks();Keys();
                SetStatus(ex.Message,"Red");
            }
        }
        void PutStep(Step item,LiveWindow w,bool replace) {
            Mark();
            if(w!=null)item.TargetId=bindings.Register(db,w);
            if(replace && Current!=null) {
                var old=Current;
                item.Id=old.Id;item.Delay=old.Delay;
                item.Times=item.Action=="wait"?1:old.Times;
                item.Interval=old.Interval;item.Timeout=old.Timeout;
                if(item.Action=="text" && old.Action=="text")item.Text=old.Text;
                if(item.AtPoint && old.AtPoint)item.Mouse=old.Mouse;
                if(item.Action=="image" && old.Action=="image") {item.Threshold=old.Threshold;item.ImageWait=old.ImageWait;}
                Active.Steps[selected]=item;
            } else {
                Active.Steps.Add(item);
                selected=Active.Steps.Count-1;scrollPos=double.MaxValue;
            }
            Commit(item.Action=="text"?"右側の欄に入力する文字を設定してください。":replace?"手順を更新しました":"手順を追加しました");
        }
        async void BeginPick(string mode,bool replace) {
            if(Locked || Playlist || !ValidateFields())return;
            int size=40;
            if(!PickPrompt(mode,ref size))return;
            capturing=true;cancel=new CancellationTokenSource();
            try {
                Keys();UpdateLocks();
                var guide=new PickGuide(mode=="image"?size:0);
                try {
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    int prior=0;Pt p;
                    while(watch.ElapsedMilliseconds<4000) {
                        int i=4-(int)(watch.ElapsedMilliseconds/1000);
                        if(i!=prior) {
                            SetStatus(i+" 秒後に取得します。対象の中央にマウスを合わせてください。"+db.Settings.StopKey+" で中止。","Gold");
                            countLabel.Text=i+" 秒";prior=i;
                            if(!OS.DesktopReady())throw new InvalidOperationException("デスクトップが使用できません。");
                        }
                        if(OS.GetCursorPos(out p))guide.PointAt(p,i,db.Settings.StopKey);
                        await Task.Delay(26,cancel.Token);
                    }
                } finally {guide.Close();}
                cancel.Token.ThrowIfCancellationRequested();
                var tap=Capture.UnderPointer();
                SetStatus("位置を確認中…");countLabel.Text="";
                var hit=await Task.Run(()=>Capture.Inspect(tap,mode,size));
                cancel.Token.ThrowIfCancellationRequested();
                PutStep(hit.Step,hit.Window,replace);
            } catch(OperationCanceledException) {SetStatus("位置の取得を中止しました。","Gold");}
            catch(Exception ex) {SetStatus(ex.GetBaseException().Message,"Red");}
            finally {
                countLabel.Text="";cancel.Dispose();cancel=null;capturing=false;UpdateLocks();Keys();
            }
        }
        async void StartPractice() {
            if(Locked || !ValidateFields())return;
            busy=true;UpdateLocks();Keys();SetStatus("練習用に入力画面と星の画面を開いています…");
            try {
                await demo.Open();
                var data=Store.Clone(db);
                var result=await Task.Run(()=>demo.Steps(data,bindings));
                Mark();
                db.Targets=data.Targets;
                var macro=new Macro{Name=db.UniqueName("星を集める"),Memo="練習用の 2 画面を往復",Steps=result};
                db.Macros.Add(macro);db.Current=macro.Id;db.PlaylistMode=false;selected=2;scrollPos=0;filter="";
                Commit("準備完了。「再生」で文字入力、ボタン、移動する星の順に試せます。");
            } catch(Exception e) {SetStatus("練習画面  "+e.GetBaseException().Message,"Red");}
            finally {busy=false;UpdateLocks();Keys();}
        }
    }
}
