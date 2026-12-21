using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;

// Standalone WPF target for interaction tests across distinct UI frameworks.
class SecondApp : Window {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool SetProp(IntPtr h,string key,IntPtr value);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    IntPtr handle;
    int presses;

    [STAThread] static int Main(string[] args) {
        if(args.Length!=1)return 2;
        var owner=Process.GetProcessById(int.Parse(args[0]));
        var app=new Application();
        var win=new SecondApp();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=delegate {if(owner.HasExited)win.Close();};
        timer.Start();
        return app.Run(win);
    }
    SecondApp() {
        Title="操作テスト C  ｜  項目と選択";
        Width=330;Height=336;ShowInTaskbar=false;ShowActivated=false;
        WindowStartupLocation=WindowStartupLocation.Manual;Left=70;Top=160;
        Loaded+=delegate{
            handle=new WindowInteropHelper(this).Handle;
            SetWindowPos(handle,new IntPtr(1),0,0,0,0,0x13);
        };
        var box=new StackPanel{Margin=new Thickness(20)};
        Content=box;
        var check=new CheckBox{Content="確認マーク",Margin=new Thickness(0,10,0,10)};
        check.Checked+=delegate{Mark("MacroToggle",1);};
        check.Unchecked+=delegate{Mark("MacroToggle",2);};
        var list=new ListBox{Height=64,ItemsSource=new[]{"候補 A","候補 B"}};
        list.SelectionChanged+=delegate{Mark("MacroSelected",list.SelectedIndex+1);};
        var click=new Button{Content="カウント",Height=32,Margin=new Thickness(0,10,0,8)};
        click.Click+=delegate{Mark("MacroInvoked",++presses);};
        var pass=new PasswordBox{Height=26};
        AutomationProperties.SetName(pass,"保護された入力欄");
        box.Children.Add(check);box.Children.Add(list);box.Children.Add(click);box.Children.Add(pass);
        for(int i=0;i<2;i++)box.Children.Add(new Button{Content="同じ名前",Height=27});
        var field=new TextBox{Height=26};
        AutomationProperties.SetName(field,"受け取り欄");
        field.TextChanged+=delegate{Mark("MacroText",field.Text=="別アプリで入力"?1:2);};
        box.Children.Add(field);
    }
    void Mark(string key,int value) {SetProp(handle,key,new IntPtr(value));}
}
