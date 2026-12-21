// Generate the client declarations from the system UIA typelib. Build tool only.
using System;
using System.Runtime.InteropServices;
using System.Reflection;
using System.IO;

class MakeInterop : ITypeLibImporterNotifySink {
    [DllImport("oleaut32.dll", CharSet=CharSet.Unicode, PreserveSig=false)]
    static extern void LoadTypeLibEx(string path, int regkind, [MarshalAs(UnmanagedType.Interface)] out object lib);

    public void ReportEvent(ImporterEventKind kind, int code, string msg) {
        if (kind == ImporterEventKind.ERROR_REFTOINVALIDTYPELIB) Console.WriteLine(msg);
    }
    public Assembly ResolveRef(object reference) { return null; }

    static void Main() {
        object lib;
        LoadTypeLibEx(Path.Combine(Environment.SystemDirectory, "UIAutomationCore.dll"), 2, out lib);
        var asm = new TypeLibConverter().ConvertTypeLibToAssembly(lib, "Access.dll",
            TypeLibImporterFlags.None, new MakeInterop(), null, null, "Access", null);
        asm.Save("Access.dll");
    }
}
