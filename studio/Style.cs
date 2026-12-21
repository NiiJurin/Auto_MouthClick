using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Reflection;
using System.Windows.Markup;
using Path=System.Windows.Shapes.Path;

namespace MouseMacro {
    internal static partial class U {
        public static bool Dark;
        public static readonly FontFamily Font=new FontFamily("Segoe UI Variable Text, Yu Gothic UI, Meiryo UI");
        public static Brush Brush(string key) {
            if (key=="clear") return Brushes.Transparent;
            if (key.StartsWith("#")) return new SolidColorBrush((Color)ColorConverter.ConvertFromString(key));
            return (Brush)Application.Current.Resources[key];
        }
        public static void Load() {
            var asm=Assembly.GetExecutingAssembly();
            using (var stream=asm.GetManifestResourceStream("Theme.xaml"))
                Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
        }
        public static void Theme(bool dark) {
            Dark=dark;
            var keys="Paper Rail Well Stroke Ink Sub Faint Accent Strong Soft Tint Red RedSoft Blue BlueSoft Gold GoldSoft Purple PurpleSoft Fill OnFill".Split(' ');
            var colors=(dark?
                "1C222A 141A21 171D25 333D49 ECF1F3 A6B3BF 8696A8 67DCC2 7BE3CF 183C39 FFFFFF FF9197 432E36 8FBAFF 233857 F0BF77 423527 BDA9FE 373250 168673 FFFFFF":
                "FFFFFF F4F7F8 F8FAFB DDE4E7 162A36 566A77 70808D 087966 056A5D DFF4EC 042D38 C44350 FCEBED 3568BA EAF1FF A45B0B FFF1D7 7450B8 F2EDFF 087966 FFFFFF").Split(' ');
            for(int i=0;i<keys.Length;i++) Application.Current.Resources[keys[i]]=Brush("#"+colors[i]);
            Application.Current.Resources["Muted"]=Brush("Rail");
        }
        static readonly Dictionary<string,string> paths=new Dictionary<string,string>{
            {"plus","M12,5 V19 M5,12 H19"}, {"minus","M5,12 H19"},
            {"down","M6,9 L12,15 18,9"},{"up","M6,15 L12,9 18,15"},{"next","M9,5 L16,12 9,19"},
            {"close","M6,6 L18,18 M6,18 L18,6"},{"check","M4,12 L10,18 20,6"},
            {"search","M17,10 A7,7 0 1 1 3,10 A7,7 0 1 1 17,10 M15,15 L21,21"},
            {"record","M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12"},
            {"video","M5,4 H19 Q21,4 21,6 V18 Q21,20 19,20 H5 Q3,20 3,18 V6 Q3,4 5,4 M10,9 L15,12 10,15 Z"},
            {"play","M7,4 L20,12 7,20 Z"},{"stop","M6,5 H18 Q19,5 19,6 V18 Q19,19 18,19 H6 Q5,19 5,18 V6 Q5,5 6,5 Z"},
            {"pause","M6,5 H9 V19 H6 Z M15,5 H18 V19 H15 Z"},
            {"clock","M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,7 V12 L15,14"},
            {"history","M3,5 V10 H8 M3.5,10 A8.7,8.7 0 1 1 5,18 M12,7 V12 L15,14"},
            {"list","M4,6 H20 M4,12 H13 M4,18 H13 M16,11 L22,15 16,19 Z"},
            {"bars","M4,6 H5 M9,6 H20 M4,12 H5 M9,12 H20 M4,18 H5 M9,18 H20"},
            {"copy","M9,9 H20 V20 H9 Z M15,6 V4 H4 V15 H6"},
            {"trash","M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,20 H17 L18,6 M10,10 V16 M14,10 V16"},
            {"pen","M5,15 L16,4 Q17,3 18,4 L20,6 Q21,7 20,8 L9,19 4,20 Z M14,6 L18,10"},
            {"cursor","M4,4 L20,10 13,13 10,20 Z M13,13 L20,20"},
            {"location","M3,12 H7 M17,12 H21 M12,3 V7 M12,17 V21 M19,12 A7,7 0 1 1 5,12 A7,7 0 1 1 19,12 M12,12 L12.1,12"},
            {"image","M5,4 H19 Q21,4 21,6 V18 Q21,20 19,20 H5 Q3,20 3,18 V6 Q3,4 5,4 M3,16 L9,11 16,19 M14,16 L17,13 21,17 M17,9 A1.5,1.5 0 1 1 14,9 A1.5,1.5 0 1 1 17,9"},
            {"text","M4,8 V5 H20 V8 M12,5 V19 M8,19 H16"},
            {"repeat","M4,11 V9 Q4,6 7,6 H20 L17,3 M20,6 L17,9 M20,13 V15 Q20,18 17,18 H4 L7,21 M4,18 L7,15"},
            {"display","M3,4 H21 V17 H3 Z M8,21 H16 M12,17 V21"},
            {"back","M9,6 L4,11 9,16 M4,11 H14 Q20,11 20,17 V18"},
            {"forward","M15,6 L20,11 15,16 M20,11 H10 Q4,11 4,17 V18"},
            {"save","M12,3 V15 L7,10 M12,15 L17,10 M4,15 V20 H20 V15"},
            {"open","M12,16 V4 L7,9 M12,4 L17,9 M4,15 V20 H20 V15"},
            {"prefs","M3,7 H7 M11,7 H21 M3,17 H13 M17,17 H21 M11,7 A2,2 0 1 1 7,7 A2,2 0 1 1 11,7 M17,17 A2,2 0 1 1 13,17 A2,2 0 1 1 17,17"},
            {"help","M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M9,9 A3,3 0 1 1 13,11.8 Q12,12 12,14 M12,17 L12,17.1"},
            {"dots","M5,12 L5.1,12 M12,12 L12.1,12 M19,12 L19.1,12"},
            {"grip","M9,6 H9.1 M15,6 H15.1 M9,12 H9.1 M15,12 H15.1 M9,18 H9.1 M15,18 H15.1"},
            {"eye","M2,12 Q12,-2 22,12 Q12,26 2,12 M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12"},
            {"bolt","M13,2 L4,14 H11 L10,22 20,9 H13 Z"},
            {"shield","M12,3 L20,6 V12 Q20,18 12,22 Q4,18 4,12 V6 Z M8,12 L11,15 16,9"},
            {"note","M5,3 H19 V16 L14,21 H5 Z M14,21 V16 H19 M9,8 H15 M9,12 H14"},
            {"step","M5,5 L16,12 5,19 Z M19,5 V19"}
        };
    }
}
