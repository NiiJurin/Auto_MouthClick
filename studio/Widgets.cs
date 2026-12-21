using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Input;
using System.Linq;
using System.Collections.Generic;
using Path=System.Windows.Shapes.Path;

namespace MouseMacro {
    internal static partial class U {
        internal static FrameworkElement I(string key,double size=18,string color="Sub") {
            var c=new Canvas{Width=24,Height=24};
            var ink=Brush(color);
            var path=new Path{Data=Geometry.Parse(paths[key]),Stroke=ink,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                StrokeThickness=(key=="dots" || key=="grip" ? 3.2 : 1.85)};
            if(key=="play" || key=="stop" || key=="pause") path.Fill=ink;
            c.Children.Add(path);
            return new Viewbox{Width=size,Height=size,Child=c,VerticalAlignment=VerticalAlignment.Center};
        }
        internal static TextBlock T(string text,double size=14,string color="Ink",bool bold=false) {
            return new TextBlock{Text=text,FontFamily=Font,FontSize=size,Foreground=Brush(color),
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        internal static TextBlock Wrap(string text,double size=13,string color="Sub") {
            var t=T(text,size,color);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=size*1.62;t.TextTrimming=TextTrimming.None;return t;
        }
        internal static StackPanel Row(params UIElement[] elements) {
            var s=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            foreach(var e in elements) if(e!=null)s.Children.Add(e);return s;
        }
        internal static StackPanel Col(params UIElement[] elements) {
            var s=new StackPanel();foreach(var e in elements) if(e!=null)s.Children.Add(e);return s;
        }
        internal static Border Box(UIElement child,string color="clear",double radius=0,string stroke=null,double px=0,double py=0) {
            return new Border{Background=Brush(color),CornerRadius=new CornerRadius(radius),Child=child,
                BorderThickness=new Thickness(stroke==null?0:1),BorderBrush=Brush(stroke??"clear"),
                Padding=new Thickness(px,py,px,py)};
        }
        internal static Border Chip(string title,string ink="Accent",string bg="Soft") {
            var b=Box(T(title,12,ink,true),bg,6,null,8,4);
            b.HorizontalAlignment=HorizontalAlignment.Left;b.VerticalAlignment=VerticalAlignment.Center;return b;
        }
        internal static Border Line() {return new Border{Height=1,Background=Brush("Stroke")};}
        internal static Border Gap(double w=0,double h=0) {return new Border{Width=w,Height=h};}
        internal static TItem Margin<TItem>(TItem item,double left=0,double top=0,double right=0,double bottom=0) where TItem:FrameworkElement {
            item.Margin=new Thickness(left,top,right,bottom);return item;
        }
        static GridLength Len(double d) {return d<0?new GridLength(-d,GridUnitType.Star):d==0?GridLength.Auto:new GridLength(d);}
        internal static Grid GridOf(double[] widths,double[] heights=null) {
            var g=new Grid();
            if(widths!=null)foreach(var d in widths) g.ColumnDefinitions.Add(new ColumnDefinition{Width=Len(d)});
            if(heights!=null)foreach(var d in heights) g.RowDefinitions.Add(new RowDefinition{Height=Len(d)});
            return g;
        }
        internal static TItem At<TItem>(Grid g,TItem el,int x=0,int y=0,int span=1) where TItem:UIElement {
            Grid.SetRow(el,y);Grid.SetColumn(el,x);Grid.SetColumnSpan(el,span);g.Children.Add(el);return el;
        }
        internal static Grid Pair(UIElement left,UIElement right,double w1=-1,double w2=0) {
            var g=GridOf(new[]{w1,w2});At(g,left);At(g,right,1);return g;
        }
        internal static ScrollViewer Scroll(UIElement child) {
            return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                Content=child,CanContentScroll=false,Focusable=false};
        }
        internal static Button B(string title,string icon,Action click,string style="border",string tip=null) {
            var bg="Paper";var ink="Ink";var border="Stroke";
            switch(style) {
                case "main": bg="Fill";ink="OnFill";border="Fill";break;
                case "ghost": bg="clear";ink="Sub";border="clear";break;
                case "link": bg="clear";ink="Accent";border="clear";break;
                case "chosen": bg="Soft";ink="Strong";border="clear";break;
                case "red": bg="RedSoft";ink="Red";border="clear";break;
                case "danger": bg="#BE3442";ink="#FFFFFF";border="clear";break;
                case "record": bg="Paper";ink="Red";border="Stroke";break;
            }
            var content=Row(icon!=null?I(icon,18,ink):null,!String.IsNullOrEmpty(title)?Margin(T(title,13.5,ink,true),icon==null?0:7):null);
            var b=new Button{Background=Brush(bg),Foreground=Brush(ink),BorderBrush=Brush(border),Content=content,
                Padding=new Thickness(String.IsNullOrEmpty(title)?7:12,7,String.IsNullOrEmpty(title)?7:12,7),MinHeight=34,ToolTip=tip};
            if(tip!=null || title!=null) AutomationProperties.SetName(b,title??tip);
            if(click!=null) b.Click+=delegate{click();};
            return b;
        }
        internal static Button Tile(UIElement content,Action click,string name,string bg="clear",string border="clear",double h=0) {
            var b=new Button{Content=content,Padding=new Thickness(0),Background=Brush(bg),BorderBrush=Brush(border),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
            if(h>0) b.Height=h;
            if(click!=null)b.Click+=delegate{click();};
            AutomationProperties.SetName(b,name??"");
            return b;
        }
        internal static TextBox Input(string value,string name,int max=200) {
            var t=new TextBox{Text=value??"",MaxLength=max,FontFamily=Font,FontSize=14};
            AutomationProperties.SetName(t,name);return t;
        }
        internal static ComboBox Options<TItem>(IEnumerable<TItem> items,int selected,string name,Action<int> changed=null) {
            var c=new ComboBox{ItemsSource=items.ToArray(),SelectedIndex=selected,FontSize=13.5,FontFamily=Font};
            AutomationProperties.SetName(c,name);
            if(changed!=null)c.SelectionChanged+=delegate{if(c.SelectedIndex>=0)changed(c.SelectedIndex);};
            return c;
        }
        internal static CheckBox Check(string label,bool value) {
            return new CheckBox{Content=T(label,13.5),IsChecked=value,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,0,0,0)};
        }
        internal static StackPanel Field(string label,UIElement control) {
            return Col(Margin(T(label,12.5,"Sub",true),0,0,0,6),control);
        }
        internal static string IconFor(Step step) {
            switch(step.Action) {
                case "image":return "image";case "wait":case "delay":return "clock";
                case "text":return "text";case "select":case "toggle":return "check";
                case "point":return "location";default:return "cursor";
            }
        }
        internal static FrameworkElement Badge(Step step,double n=36) {
            string key=IconFor(step);
            string color=key=="image"?"Purple":key=="clock"?"Gold":key=="text"?"Blue":"Accent";
            var b=Box(I(key,n*0.53,color),color=="Accent"?"Soft":color+"Soft",9);
            b.Width=n;b.Height=n;b.VerticalAlignment=VerticalAlignment.Center;return b;
        }
    }
}
