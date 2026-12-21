using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Drawing;

namespace MouseMacro {
    [StructLayout(LayoutKind.Sequential)]
    public struct Pt {
        public int X,Y;
        public Pt(int x,int y) { X=x; Y=y; }
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct Box {
        public int Left,Top,Right,Bottom;
        public int Width { get {return Right-Left;} }
        public int Height { get {return Bottom-Top;} }
        public bool Contains(Pt p) {return p.X>=Left && p.Y>=Top && p.X<Right && p.Y<Bottom;}
    }
    public static class OS {
        const string U="user32.dll";
        public delegate bool EnumProc(IntPtr h,IntPtr arg);
        [DllImport(U)] public static extern bool EnumWindows(EnumProc cb,IntPtr lp);
        [DllImport(U,CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder text,int len);
        [DllImport(U,CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder text,int len);
        [DllImport(U)] public static extern bool GetClientRect(IntPtr h,out Box rect);
        [DllImport(U)] public static extern bool GetWindowRect(IntPtr h,out Box rect);
        [DllImport(U)] public static extern bool ScreenToClient(IntPtr h,ref Pt pt);
        [DllImport(U)] public static extern bool ClientToScreen(IntPtr h,ref Pt pt);
        [DllImport(U)] public static extern IntPtr WindowFromPoint(Pt pt);
        [DllImport(U)] public static extern IntPtr ChildWindowFromPointEx(IntPtr h,Pt pt,uint flags);
        [DllImport(U)] public static extern IntPtr GetAncestor(IntPtr h,int flags);
        [DllImport(U)] public static extern IntPtr GetWindow(IntPtr h,int cmd);
        [DllImport(U)] public static extern bool IsWindow(IntPtr h);
        [DllImport(U)] public static extern bool IsWindowEnabled(IntPtr h);
        [DllImport(U)] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport(U)] public static extern bool IsIconic(IntPtr h);
        [DllImport(U)] public static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport(U)] public static extern bool GetCursorPos(out Pt point);
        [DllImport(U)] public static extern IntPtr GetForegroundWindow();
        [DllImport(U)] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport(U)] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport(U)] public static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport(U)] public static extern int GetWindowLong(IntPtr hwnd,int key);
        [DllImport(U)] public static extern int SetWindowLong(IntPtr hwnd,int key,int value);
        [DllImport(U)] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
        [DllImport(U)] public static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport(U)] public static extern uint GetClipboardSequenceNumber();
        [DllImport(U)] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        public static void FinishPaint(IntPtr h) {
            // Some window procedures reply to WM_PRINT before their last GDI+
            // draw. Keep the destination DC alive until the UI thread is free.
            UIntPtr ignored;
            if(SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,0x23,400,out ignored)==IntPtr.Zero)
                throw new TimeoutException("画面が描画中です。");
            GdiFlush();
        }
        [DllImport(U,SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out UIntPtr result);
        [DllImport(U)] static extern IntPtr OpenInputDesktop(int flags,bool inherit,int access);
        [DllImport(U,CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h,int type,StringBuilder value,int size,out int length);
        [DllImport(U)] static extern bool CloseDesktop(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p,int flags,StringBuilder path,ref int length);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct Last {public uint Size,Tick;}
        [DllImport(U)] static extern bool GetLastInputInfo(ref Last info);
        public static uint InputTick() { var last=new Last{Size=8}; if(!GetLastInputInfo(ref last)) throw new InvalidOperationException("入力状態を確認できません。"); return last.Tick; }
        public static int Pid(IntPtr h) { int n; GetWindowThreadProcessId(h,out n); return n; }
        public static readonly int Mine=Process.GetCurrentProcess().Id;
        public static string Image(int pid) {
            IntPtr p=OpenProcess(0x1000,false,pid);
            if (p==IntPtr.Zero) return "";
            try {int n=32768; var sb=new StringBuilder(n); return QueryFullProcessImageName(p,0,sb,ref n) ? sb.ToString() : "";}
            finally {CloseHandle(p);}
        }
        public static string Title(IntPtr h) {var b=new StringBuilder(1024);GetWindowText(h,b,1024);return b.ToString();}
        public static string ClassName(IntPtr h) {var b=new StringBuilder(300);GetClassName(h,b,300);return b.ToString();}
        public static bool DesktopReady() {
            var desk=OpenInputDesktop(0,false,1);
            if (desk==IntPtr.Zero) return false;
            try {
                var name=new StringBuilder(128); int n;
                if (!GetUserObjectInformation(desk,2,name,256,out n) || !String.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase)) return false;
                var fg=GetForegroundWindow();
                if (fg==IntPtr.Zero) return false;
                string exe=Path.GetFileName(Image(Pid(fg))).ToLowerInvariant();
                return exe!="lockapp.exe" && exe!="logonui.exe" && exe!="consent.exe";
            } finally {CloseDesktop(desk);}
        }
        public static bool IsTarget(IntPtr h,IntPtr root) {
            return h==root || GetAncestor(h,2)==root || GetAncestor(h,3)==root;
        }
        public static Pt ToScreen(IntPtr h,Pt p) {
            if(!ClientToScreen(h,ref p)) throw new InvalidOperationException("画面上の位置が変わりました。");
            return p;
        }
        public static Pt ToLocal(IntPtr h,Pt p) {
            if(!ScreenToClient(h,ref p)) throw new InvalidOperationException("対象の位置を確認できません。");
            return p;
        }
        public static Box Client(IntPtr h) {
            Box b; if(!GetClientRect(h,out b) || b.Width<1 || b.Height<1) throw new InvalidOperationException("ウィンドウが表示されていません。");
            return b;
        }
        public static IntPtr AtClient(IntPtr root,Pt p) {
            if (!Client(root).Contains(p)) throw new InvalidOperationException("クリック位置が対象画面の外です。");
            var pt=ToScreen(root,p);
            IntPtr parent=root;
            for(int i=0;i<32;i++) {
                var child=ChildWindowFromPointEx(parent,ToLocal(parent,pt),1|4);
                if(child==IntPtr.Zero || child==parent) break;
                if (GetAncestor(child,2)!=root || Pid(child)!=Pid(root)) throw new InvalidOperationException("別のアプリの領域に重なっています。");
                parent=child;
            }
            if(!IsWindowEnabled(parent) || !IsWindowVisible(parent) || !Client(parent).Contains(ToLocal(parent,pt)))
                throw new InvalidOperationException("指定位置は操作できません。");
            return parent;
        }
        // Only the addressed HWND receives client messages. No OS mouse or keyboard events.
        public static void ClientClick(IntPtr child,Pt p,string button) {
            if (p.X<0 || p.Y<0 || p.X>32767 || p.Y>32767 || !Client(child).Contains(p))
                throw new InvalidOperationException("位置が操作範囲を外れました。");
            uint down=button=="right" ? 0x204u : button=="middle" ? 0x207u : 0x201u;
            int key=button=="right"?2:button=="middle"?16:1;
            IntPtr coords=new IntPtr((p.Y<<16) | p.X);
            UIntPtr res;
            bool ok=SendMessageTimeout(child,down,new IntPtr(key),coords,0x23,650,out res)!=IntPtr.Zero;
            // Always pair the release with the same down, including after a timeout/stop.
            bool up=SendMessageTimeout(child,down+1,IntPtr.Zero,coords,0x23,650,out res)!=IntPtr.Zero;
            if (!ok || !up) throw new InvalidOperationException("画面から応答がありません。結果を確認してください。");
        }
    }
}
