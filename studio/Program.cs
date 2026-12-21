using System;
using System.IO;
using System.Windows;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Diagnostics;

[assembly:AssemblyTitle("Mouse Macro Studio")]
[assembly:AssemblyCompany("Mouse Macro")]
[assembly:AssemblyProduct("Mouse Macro Studio")]
[assembly:AssemblyDescription("ウィンドウをまたぐマクロと背景クリック")]
[assembly:AssemblyVersion("2.0.0.0")]
[assembly:AssemblyFileVersion("2.0.0.0")]

namespace MouseMacro {
    public static class Program {
        static Assembly Interop(object sender, ResolveEventArgs e) {
            if(new AssemblyName(e.Name).Name!="Access") return null;
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Access.dll"))
            using(var data=new MemoryStream()) {s.CopyTo(data);return Assembly.Load(data.ToArray());}
        }
        [STAThread]
        public static int Main(string[] args) {
            AppDomain.CurrentDomain.AssemblyResolve+=Interop;
            try {return Boot(args);}
            catch(Exception e) {
                #if PREVIEW
                Console.WriteLine(e.ToString());return 1;
                #else
                MessageBox.Show(e.GetBaseException().Message,"Mouse Macro Studio",MessageBoxButton.OK,MessageBoxImage.Warning);return 1;
                #endif
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Boot(string[] args) {
            if(args.Length>=3 && args[0]=="--practice") {
                int parent;
                if(!int.TryParse(args[2],out parent) || parent<=0) return 1;
                System.Windows.Forms.Application.EnableVisualStyles();
                System.Windows.Forms.Application.Run(new Practice(args[1]=="1",args.Length==4 && args[3]=="test",parent));
                return 0;
            }
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            U.Load();
            #if PREVIEW
            return Preview.Run(app,args);
            #else
            bool unique;
            using(var one=new Mutex(false,@"Local\MouseMacroStudio-2",out unique)) {
                if(!unique) {MessageBox.Show("Mouse Macro Studio は起動中です。タスクバーから開いてください。","Mouse Macro Studio");return 0;}
                var store=new Store(Store.Folder);
                bool trial=args.Length==1 && args[0]=="--trial";
                var db=trial?new Library():store.Load();
                db.Ensure();
                U.Theme(db.Settings.Dark);
                var main=new Studio(store,db,false,trial);
                app.DispatcherUnhandledException+=delegate(object s,System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e) {
                    main.Fault(e.Exception);e.Handled=true;
                };
                return app.Run(main);
            }
            #endif
        }
    }
}
