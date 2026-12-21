using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Text;

namespace MouseMacro {
    public sealed class Target {
        public string Id = Guid.NewGuid().ToString("N");
        public string Path = "", Class = "", Title = "";
        [ScriptIgnore] public string App { get { return System.IO.Path.GetFileNameWithoutExtension(Path); } }
        [ScriptIgnore] public string Caption { get { return Short(App, 28) + "  ·  " + Short(Title, 64); } }
        public static string Short(string value, int limit) {
            if (String.IsNullOrEmpty(value)) return "";
            return value.Length > limit ? value.Substring(0, limit-1) + "…" : value;
        }
        public bool Same(Target other) {
            return other != null && String.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase)
                && Class == other.Class && Title == other.Title;
        }
    }

    public sealed class Step {
        public string Id = Guid.NewGuid().ToString("N");
        public string TargetId = "", Action = "point", Mouse = "left";
        public string Label = "", AutoId = "", Text = "", Picture = "", ChildClass = "";
        public int X, Y, Width, Height, Dpi, Kind;
        public int Delay = 0, Times = 1, Interval = 500, Timeout = 5000, Threshold = 92, ImageWait = 0;
        public bool Legacy;
        [ScriptIgnore] public bool AtPoint { get { return Action == "point" || Action == "image"; } }
        [ScriptIgnore] public bool UsesWindow { get { return Action != "delay"; } }
        [ScriptIgnore] public string Name {
            get {
                switch (Action) {
                    case "invoke": return "ボタンを押す";
                    case "toggle": return "チェック切替";
                    case "select": return "項目を選択";
                    case "text": return "文字を入力";
                    case "image": return "画像をクリック";
                    case "wait": return "表示を待つ";
                    case "delay": return "時間を待つ";
                    default: return "位置をクリック";
                }
            }
        }
        [ScriptIgnore] public string MouseName { get { return Mouse=="right" ? "右" : Mouse=="middle" ? "中" : "左"; } }
        [ScriptIgnore] public string Description {
            get {
                if (Action=="delay") return FormatTime(Delay);
                if (Legacy) return "旧座標  " + X + ", " + Y + "  ·  対象を指定";
                if (Action=="point") return MouseName + "クリック  ·  X " + X + "   Y " + Y;
                if (Action=="image") return MouseName + "クリック  ·  一致 " + Threshold + "% 以上";
                return !String.IsNullOrWhiteSpace(Label) ? Label : !String.IsNullOrWhiteSpace(AutoId) ? AutoId : "項目を指定";
            }
        }
        public static string FormatTime(long ms) {
            if (ms >= 60000) return (ms/60000) + "分 " + ((ms%60000)/1000.0).ToString("0.#") + "秒";
            return (ms/1000.0).ToString("0.###") + "秒";
        }
        public Step Copy() { var s = (Step)MemberwiseClone(); s.Id = Guid.NewGuid().ToString("N"); return s; }
        public void Validate() {
            if (!(new[]{"invoke","toggle","select","text","point","image","wait","delay"}).Contains(Action)
                || !(new[]{"left","right","middle"}).Contains(Mouse)
                || Times<1 || Times>9999 || Delay<0 || Delay>86400000 || Interval<50 || Interval>3600000
                || Timeout<100 || Timeout>600000 || Threshold<80 || Threshold>100 || ImageWait<0 || ImageWait>600000
                || (Action=="delay" && (Delay<1 || Times!=1)) || (Action=="wait" && Times!=1))
                throw new InvalidDataException("操作の種類、回数、間隔を確認してください。");
            if ((Text??"").Length>4000 || (Text??"").Contains("\0") || (Picture??"").Length>90000
                || (Label??"").Length>500 || (AutoId??"").Length>500)
                throw new InvalidDataException("手順のデータが長すぎます。");
            if (Legacy || (UsesWindow && String.IsNullOrEmpty(TargetId)))
                throw new InvalidDataException("操作するウィンドウを指定してください。");
            if (Action=="text" && String.IsNullOrEmpty(Text))
                throw new InvalidDataException("入力する文字を設定してください。");
            if (Action=="image" && String.IsNullOrEmpty(Picture))
                throw new InvalidDataException("目印にする画像を取得してください。");
            if (Action=="point" && (X<0 || Y<0 || X>=Width || Y>=Height))
                throw new InvalidDataException("ウィンドウ内の位置を指定し直してください。");
            if (!AtPoint && UsesWindow && (Kind==0 || (String.IsNullOrEmpty(Label) && String.IsNullOrEmpty(AutoId))))
                throw new InvalidDataException("操作項目を選択してください。");
        }
    }

    public sealed class Macro {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "マイマクロ", Memo = "";
        public int Loops = 1;
        public List<Step> Steps = new List<Step>();
    }
    public sealed class PlaylistRow {
        public string Id = Guid.NewGuid().ToString("N");
        public string MacroId;
        public int Loops = 1;
    }
    public sealed class RunLog {
        public DateTime At = DateTime.Now;
        public string Name, State, Note;
        public long Completed, Total, Duration;
    }
    public sealed class Preferences {
        public bool Dark, Foreground, GlobalKeys;
        public bool Pointer = true;
        public double Speed = 1;
        public string StartKey = "F1", EndKey = "F2", PlayKey = "F3", StopKey = "F4";
        public int BusySeconds = 8;
        public bool UseShortcuts(params string[] values) {
            var allowed=Enumerable.Range(1,24).Where(i=>i!=12).Select(i=>"F"+i).ToArray();
            if(values.Length!=4 || values.Distinct().Count()!=4 || !values.All(k=>allowed.Contains(k)))return false;
            StartKey=values[0];EndKey=values[1];PlayKey=values[2];StopKey=values[3];
            return true;
        }
    }
    public sealed class Library {
        public int Version = 2;
        public string Current = "";
        public int PlaylistLoops = 1;
        public bool PlaylistMode, LegacyChecked;
        public Preferences Settings = new Preferences();
        public List<Target> Targets = new List<Target>();
        public List<Macro> Macros = new List<Macro>();
        public List<PlaylistRow> Playlist = new List<PlaylistRow>();
        public List<RunLog> History = new List<RunLog>();
        [ScriptIgnore] public Macro Active { get { return Macros.Find(m=>m.Id==Current); } }
        public Target FindTarget(string id) { return Targets.Find(t=>t.Id==id); }
        public void Ensure() {
            if (Version!=2 || Settings==null || Macros==null || Targets==null || Playlist==null || History==null
                || Macros.Any(m=>m==null || String.IsNullOrWhiteSpace(m.Id) || String.IsNullOrWhiteSpace(m.Name)
                    || m.Steps==null || m.Steps.Any(s=>s==null || String.IsNullOrWhiteSpace(s.Id))
                    || m.Steps.GroupBy(s=>s.Id).Any(g=>g.Count()!=1))
                || Targets.Any(t=>t==null || String.IsNullOrWhiteSpace(t.Id) || String.IsNullOrWhiteSpace(t.Path)
                    || t.Path.IndexOfAny(Path.GetInvalidPathChars())>=0 || t.Title==null || t.Class==null)
                || Playlist.Any(p=>p==null || String.IsNullOrWhiteSpace(p.Id) || String.IsNullOrWhiteSpace(p.MacroId))
                || History.Any(h=>h==null)
                || Macros.GroupBy(m=>m.Id).Any(g=>g.Count()!=1) || Targets.GroupBy(t=>t.Id).Any(g=>g.Count()!=1))
                throw new InvalidDataException("ライブラリの形式を確認してください。");
            if (Macros.Count==0) Macros.Add(new Macro());
            if (Active==null) Current=Macros[0].Id;
            if (Playlist.Count==0) PlaylistMode=false;
            if (!new[]{0.25,0.5,1,1.5,2,4}.Contains(Settings.Speed)) Settings.Speed=1;
            if(!Settings.UseShortcuts(Settings.StartKey,Settings.EndKey,Settings.PlayKey,Settings.StopKey))
                Settings.UseShortcuts("F1","F2","F3","F4");
            Settings.BusySeconds=Math.Max(0,Math.Min(60, Settings.BusySeconds));
        }
        public string UniqueName(string input) {
            string name = String.IsNullOrWhiteSpace(input) ? "新しいマクロ" : Target.Short(input.Trim(), 60);
            string result=name;
            for(int i=2; Macros.Any(m=>m.Name==result); i++) result = name + " " + i;
            return result;
        }
        public void Tidy() {
            var used = new HashSet<string>(Macros.SelectMany(m=>m.Steps.Select(s=>s.TargetId)));
            Targets.RemoveAll(t=>!used.Contains(t.Id));
            if (History.Count>40) History.RemoveRange(40,History.Count-40);
        }
    }

    public sealed class Store {
        public static string Folder { get { return System.IO.Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "MouseMacroStudio"); } }
        public readonly string FilePath;
        public bool Recovered;
        public string Warning="";
        public Store(string folder) { FilePath=Path.Combine(folder, "library.json"); }
        public static JavaScriptSerializer Json() { return new JavaScriptSerializer{ MaxJsonLength=32*1024*1024, RecursionLimit=40 }; }
        public static T Clone<T>(T value) { var j=Json(); return j.Deserialize<T>(j.Serialize(value)); }
        public static string ReadFile(string path) {
            if (new FileInfo(path).Length>32*1024*1024) throw new InvalidDataException("ファイルが大きすぎます。");
            return File.ReadAllText(path, Encoding.UTF8);
        }
        public static void WriteAtomic(string path, object obj, bool backup) {
            string folder=Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string tmp=Path.Combine(folder, ".studio-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                string data=Json().Serialize(obj);
                if (Encoding.UTF8.GetByteCount(data)>32*1024*1024) throw new InvalidDataException("保存容量の上限は32 MBです。");
                File.WriteAllText(tmp, data, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp,path,backup ? path+".bak" : null);
                else File.Move(tmp,path);
            } finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        public void Save(Library db) {
            var snapshot=Clone(db);
            snapshot.Tidy();
            snapshot.Ensure();
            WriteAtomic(FilePath,snapshot,!Recovered);
            Recovered=false;
        }
        public Library Load() {
            if (!File.Exists(FilePath) && !File.Exists(FilePath+".bak")) {
                var data=new Library();
                string old=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"MouseMacroCTK");
                if (Directory.Exists(Path.Combine(old,"macros"))) {
                    try { Legacy.ReadFolder(data,old); }
                    catch { Warning="旧版の一部を読めませんでした。JSON を個別に読み込めます。"; }
                }
                data.LegacyChecked=true;
                data.Ensure();
                return data;
            }
            foreach(string candidate in new[]{FilePath,FilePath+".bak"}) {
                try {
                    var j=Json();
                    var fields=j.Deserialize<Dictionary<string,object>>(ReadFile(candidate));
                    if(fields==null || !fields.ContainsKey("Version") || !fields.ContainsKey("Macros") ||
                       !fields.ContainsKey("Settings") || !fields.ContainsKey("Targets") || !fields.ContainsKey("Playlist"))
                        throw new InvalidDataException("ライブラリに必要な項目がありません。");
                    var data=j.ConvertToType<Library>(fields);
                    data.Ensure();
                    Recovered=candidate!=FilePath;
                    if (Recovered) Warning="前回のバックアップから復元しました。";
                    return data;
                } catch {}
            }
            throw new InvalidDataException("ライブラリとバックアップを読み込めません。ファイルを保護するため自動保存を中止しました。");
        }

        public static void Export(string path, Library db, Macro macro) {
            var bundle=new Library{ Current=macro.Id, Macros=new List<Macro>{macro},
                Targets=db.Targets.Where(t=>macro.Steps.Any(s=>s.TargetId==t.Id)).ToList() };
            WriteAtomic(path,bundle,false);
        }

        public static Macro Import(Library db, string path) {
            string text=ReadFile(path);
            var json=Json();
            var top=json.Deserialize<Dictionary<string,object>>(text);
            if (top==null) throw new InvalidDataException("マクロを読み込めません。");
            if (top.ContainsKey("clicks")) return Legacy.ReadMacro(db,text,Path.GetFileNameWithoutExtension(path));
            if (!top.ContainsKey("Version") || !top.ContainsKey("Macros")) throw new InvalidDataException("対応していない形式です。");
            var bundle=json.Deserialize<Library>(text);
            if (bundle.Macros.Count!=1 || bundle.Macros[0].Steps.Count>5000) throw new InvalidDataException("単体のマクロを指定してください。");
            bundle.Ensure();
            var macro=bundle.Macros[0];
            macro.Name=db.UniqueName(macro.Name);
            macro.Id=Guid.NewGuid().ToString("N");
            var ids=bundle.Targets.ToDictionary(t=>t.Id,t=>Guid.NewGuid().ToString("N"));
            foreach(var t in bundle.Targets) t.Id=ids[t.Id];
            foreach(var s in macro.Steps) {
                s.Id=Guid.NewGuid().ToString("N");
                s.TargetId=ids.ContainsKey(s.TargetId??"") ? ids[s.TargetId] : "";
                if (s.Action=="image") IconFinder.Decode(s.Picture).Dispose();
            }
            db.Targets.AddRange(bundle.Targets);
            db.Macros.Add(macro);
            return macro;
        }
    }

    public static class Legacy {
        public class Old { public List<object[]> clicks; }
        public class OldRow { public string name; public int loops=1; }
        public class Config {
            public string current_macro,play_mode,appearance_mode;
            public int loop_count=1, combo_outer_loop_count=1;
            public List<OldRow> combo_plan;
            public Dictionary<string,string> hotkeys;
        }
        static int Count(int i) { return Math.Max(1,Math.Min(i,9999)); }
        public static Macro ReadMacro(Library db, string text, string name) {
            var old=Store.Json().Deserialize<Old>(text);
            if(old==null || old.clicks==null || old.clicks.Count>5000) throw new InvalidDataException("旧マクロを読み取れません。");
            var m=new Macro{Name=db.UniqueName(name)};
            foreach(var values in old.clicks) {
                if (values==null || values.Length<3) throw new InvalidDataException("クリック情報が不足しています。");
                var s=new Step{ Delay=(int)Math.Round(Math.Min(86400000,Math.Max(0,Convert.ToDouble(values[0])*1000))),
                    X=Convert.ToInt32(values[1]), Y=Convert.ToInt32(values[2]), Legacy=true,
                    Mouse=values.Length>=4 ? Convert.ToString(values[3]) : "left",
                    Text=values.Length>=5 ? Convert.ToString(values[4]) : "" };
                if (s.Text.Length>0) s.Action="text";
                m.Steps.Add(s);
            }
            db.Macros.Add(m);
            return m;
        }
        public static void ReadFolder(Library db, string root) {
            foreach (var file in Directory.GetFiles(Path.Combine(root,"macros"),"*.json").OrderBy(f=>f)) {
                try {ReadMacro(db,Store.ReadFile(file),Path.GetFileNameWithoutExtension(file));} catch {continue;}
            }
            var config=Path.Combine(root,"config.json");
            if(!File.Exists(config)) return;
            var c=Store.Json().Deserialize<Config>(Store.ReadFile(config));
            var active=db.Macros.Find(m=>m.Name==c.current_macro);
            if(active!=null) db.Current=active.Id;
            foreach(var m in db.Macros) m.Loops=Count(c.loop_count);
            db.PlaylistLoops=Count(c.combo_outer_loop_count);
            db.Settings.Dark=c.appearance_mode=="dark";
            var names=new[]{"record_start","record_stop","replay_start","force_stop"};
            if(c.hotkeys!=null && names.All(k=>c.hotkeys.ContainsKey(k)))
                db.Settings.UseShortcuts(names.Select(k=>(c.hotkeys[k]??"").Trim().ToUpperInvariant()).ToArray());
            if (c.combo_plan!=null) foreach(var row in c.combo_plan) {
                var m=db.Macros.Find(a=>a.Name==row.name);
                if(m!=null) db.Playlist.Add(new PlaylistRow{MacroId=m.Id,Loops=Count(row.loops)});
            }
            db.PlaylistMode=c.play_mode=="playlist" && db.Playlist.Count!=0;
        }
    }
}
