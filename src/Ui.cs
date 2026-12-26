using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RouteCanvas
{
    internal static class Ui
    {
        internal const string Back="#0B1018", Panel="#111A25", FieldBg="#0D151F", Line="#293847",
            PanelTop="#172431", Ink="#EAF2F9", Sub="#A1B3C6", Quiet="#8CA1B5",
            Aqua="#63E6E0", Green="#85E3A2", Violet="#B79BF8", Gold="#FABC74", Red="#FF9188";
        private static readonly Dictionary<string,SolidColorBrush> Palette=new Dictionary<string,SolidColorBrush>();
        internal static readonly FontFamily TextFace=new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        internal static readonly FontFamily CodeFace=new FontFamily("Consolas, Microsoft YaHei UI, Microsoft YaHei");
        internal static readonly FontFamily LabelFace=new FontFamily("Bahnschrift, Segoe UI Semibold, Microsoft YaHei UI");
        internal static Brush B(string hex)
        {
            SolidColorBrush brush;
            if (!Palette.TryGetValue(hex,out brush))
            {
                brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                brush.Freeze();Palette[hex]=brush;
            }
            return brush;
        }
        internal static Thickness M(double x,double y=0) { return new Thickness(x,y,x,y); }
        internal static TextBlock T(string text,double size=13,string color=Ink,bool strong=false,bool code=false)
        {
            return new TextBlock {Text=text??"",FontSize=size,Foreground=B(color),FontFamily=code?CodeFace:TextFace,
                FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal, VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap};
        }
        internal static TextBlock Meta(string text,string color=Quiet,double size=11.5)
        {
            var t=T(text,size,color,true);t.FontFamily=LabelFace;return t;
        }
        internal static TextBlock Para(string text,double size=13,string color=Sub)
        {
            var t=T(text,size,color);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=size*1.64;t.TextTrimming=TextTrimming.None;return t;
        }
        internal static Border Box(UIElement child,string bg=Panel,string stroke=Line,double radius=5,double pad=0)
        {
            return new Border {Child=child,Background=B(bg),BorderBrush=B(stroke),BorderThickness=new Thickness(stroke=="Transparent"?0:1),
                CornerRadius=new CornerRadius(radius),Padding=new Thickness(pad)};
        }
        internal static GridLength Len(double n) { return n<0?new GridLength(-n,GridUnitType.Star):n==0?GridLength.Auto:new GridLength(n); }
        internal static Grid G(double[] cols, double[] rows=null)
        {
            var g=new Grid {SnapsToDevicePixels=true};
            if(cols!=null)foreach(double c in cols) g.ColumnDefinitions.Add(new ColumnDefinition{Width=Len(c)});
            if(rows!=null)foreach(double r in rows) g.RowDefinitions.Add(new RowDefinition{Height=Len(r)});
            return g;
        }
        internal static TChild Put<TChild>(Panel g,TChild child,int col=0,int row=0,int span=1) where TChild:UIElement
        {
            Grid.SetColumn(child,col);Grid.SetRow(child,row);
            if(span>1) Grid.SetColumnSpan(child,span);
            g.Children.Add(child);return child;
        }
        internal static StackPanel Row(params UIElement[] e)
        {
            var row = new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            foreach(var el in e)row.Children.Add(el);
            return row;
        }
        internal static StackPanel Stack(params UIElement[] e)
        {
            var s=new StackPanel();foreach(var el in e)s.Children.Add(el);return s;
        }
        internal static Border Gap(double w=0,double h=0) { return new Border {Width=w,Height=h}; }
        internal static Border Hair(string color=Line)
        { return new Border {Height=1,Background=B(color),VerticalAlignment=VerticalAlignment.Center}; }
        internal static UIElement Dot(string color,double d=7)
        { return new Ellipse {Width=d,Height=d,Fill=B(color),VerticalAlignment=VerticalAlignment.Center}; }
        internal static Border Badge(string text,string ink,string bg)
        {
            var b=Box(T(text,11.5,ink,true,true),bg,"Transparent",4);
            b.VerticalAlignment=VerticalAlignment.Center;b.HorizontalAlignment=HorizontalAlignment.Left;b.Padding=M(7,3);return b;
        }
        internal static readonly Dictionary<string,string> Glyphs=new Dictionary<string,string>{
            {"mark","M3,6 L12,1 L21,6 L21,16 L12,22 L3,16 Z M3,6 L12,12 L21,6 M12,12 L12,22 M7,9 L16,4"},
            {"canvas","M3,3 H10 V10 H3 Z M14,14 H21 V21 H14 Z M6.5,10 V16 Q6.5,18 9,18 H14 M10,6 H16 Q18,6 18,8 V14"},
            {"table","M4,4 H20 Q21,4 21,6 V18 Q21,20 19,20 H5 Q3,20 3,18 V6 Q3,4 4,4 M3,9 H21 M3,14.5 H21 M9,9 V20"},
            {"database","M3,6 C3,1 21,1 21,6 C21,11 3,11 3,6 Z M3,6 V18 C3,23 21,23 21,18 V6 M3,12 C3,17 21,17 21,12"},
            {"code","M8,6 L2,12 8,18 M16,6 L22,12 16,18 M14,3 L10,21"},
            {"request","M3,6 H16 Q20,6 20,10 V15 Q20,18 17,18 H4 M9,13 L4,18 9,23 M3,2 L7,6 3,10"},
            {"history","M3,10 A9,9 0 1 1 5,18 M3,4 V10 H9 M12,7 V12 L16,15"},
            {"info","M12,2 A10,10 0 1 0 12.01,2 M9,10 H12 V17 M9,17 H15 M12,6 V7"},
            {"open","M3,7 V4 H10 L12,6 H20 V10 M2,9 H22 L19,20 H5 Z"},
            {"save","M4,3 H16 L21,8 V21 H3 V3 H4 M7,3 V10 H16 V3 M8,21 V14 H16 V21"},
            {"export","M12,16 V3 M7,8 L12,3 17,8 M4,13 V20 H20 V13"},
            {"run","M6,3 L21,12 6,21 Z"},
            {"copy","M8,8 H20 V21 H8 Z M4,15 V3 H15"},
            {"check","M4,12 L9,17 20,6"},
            {"down","M5,9 L12,16 19,9"},
            {"up","M5,15 L12,8 19,15"},
            {"close","M6,6 L18,18 M6,18 L18,6"},
            {"plus","M4,12 H20 M12,4 V20"},
            {"back","M9,5 L3,11 9,17 M3,11 H15 C21,11 21,19 21,20"},
            {"forward","M15,5 L21,11 15,17 M21,11 H9 C3,11 3,19 3,20"},
            {"arrange","M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M3,15 V21 H9 M8,8 H16 V16 H8 Z"},
            {"zoom","M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M3,15 V21 H9"},
            {"shrink","M3,9 H9 V3 M15,3 V9 H21 M21,15 H15 V21 M3,15 H9 V21"},
            {"method","M4,18 L7,18 Q10,18 10,14 V8 Q10,4 14,4 H16 M6,11 H14 M15,14 L21,20 M15,20 L21,14"},
            {"response","M9,3 H7 Q5,3 5,6 V9 Q5,12 2,12 Q5,12 5,15 V18 Q5,21 8,21 H9 M15,3 H17 Q19,3 19,6 V9 Q19,12 22,12 Q19,12 19,15 V18 Q19,21 16,21 H15"},
            {"preferences","M3,6 H8 M12,6 H21 M3,12 H15 M19,12 H21 M3,18 H5 M9,18 H21 M8,4 H12 V8 H8 Z M15,10 H19 V14 H15 Z M5,16 H9 V20 H5 Z"},
            {"clear","M4,6 H20 M9,3 H15 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17"},
            {"arrow","M4,12 H20 M13,5 L20,12 13,19"},
            {"lock","M5,10 H19 V21 H5 Z M8,10 V7 A4,4 0 0 1 16,7 V10 M12,14 V17"},
            {"link","M9,15 L15,9 M8,11 L5,14 A4,4 0 0 0 10,20 L14,16 M10,8 L14,4 A4,4 0 0 1 20,10 L17,13"},
            {"left","M15,5 L8,12 15,19"},
            {"right","M9,5 L16,12 9,19"},
            {"key","M10,14 A5,5 0 1 0 7,17 L13,11 M11,13 L20,4 M16,8 L19,11 M19,5 L22,8"},
            {"rows","M3,5 H21 V10 H3 Z M3,14 H21 V19 H3 Z"},
            {"terminal","M3,5 L10,12 3,19 M12,19 H21"}
        };
        internal static Viewbox Icon(string name,string color=Sub,double size=16)
        {
            var icon=new Path {Data=Geometry.Parse(Glyphs[name]),Stroke=B(color),StrokeThickness=1.75,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            if (name=="run") icon.Fill=B(color);
            var frame=new Canvas {Width=24,Height=24};frame.Children.Add(icon);
            return new Viewbox {Child=frame,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        }
        private static ControlTemplate button,entry;
        private static ControlTemplate ButtonStyle
        {
            get
            {
                if (button==null) button=(ControlTemplate)XamlReader.Parse(
                    @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
                    <Border x:Name='box' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='5' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
                    <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                     <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#5D8A9A'/></Trigger>
                     <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#FCE08C'/></Trigger>
                     <Trigger Property='IsPressed' Value='True'><Setter TargetName='box' Property='Opacity' Value='0.64'/></Trigger>
                     <Trigger Property='IsEnabled' Value='False'><Setter TargetName='box' Property='Opacity' Value='0.42'/></Trigger>
                    </ControlTemplate.Triggers></ControlTemplate>");
                return button;
            }
        }
        internal static Button Click(UIElement content,string label,Action action,string bg="Transparent",string edge="Transparent",double h=32,double pad=7)
        {
            var b=new Button { Content=content,Template=ButtonStyle, Background=B(bg),BorderBrush=B(edge),Height=h,
                VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Padding=M(pad),Cursor=Cursors.Hand,ToolTip=label,FocusVisualStyle=null};
            AutomationProperties.SetName(b,label);
            if (action!=null) b.Click+=delegate{action();};
            return b;
        }
        internal static Button ActionButton(string text, string icon,Action action,bool primary=false,string tip=null)
        {
            string color=primary?"#062428":Ink;
            UIElement view=Row(Icon(icon,primary?color:Sub,16),Gap(7),T(text,13,color,primary));
            return Click(view,tip??text,action,primary?Aqua:PanelTop,primary?Aqua:"#314353",34,11);
        }
        internal static Button Tool(string icon,string text,Action fn,string color=Sub,double size=16)
        {var b=Click(Icon(icon,color,size),text,fn,"Transparent","Transparent",28,3); b.Width=28;return b;}
        internal static TextBox Input(string text,string label,bool compact=false)
        {
            if (entry==null) entry=(ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>
                  <Border x:Name='box' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='4' Padding='{TemplateBinding Padding}'>
                    <ScrollViewer x:Name='PART_ContentHost' Focusable='False' VerticalAlignment='Center'/>
                  </Border><ControlTemplate.Triggers>
                   <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#557287'/></Trigger>
                   <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#63E6E0'/></Trigger>
                   <Trigger Property='Validation.HasError' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#F5978B'/></Trigger>
                  </ControlTemplate.Triggers></ControlTemplate>");
            var b = new TextBox {Template=entry,Text=text??"",Height=compact?29:33,Padding=M(compact?7:9),VerticalAlignment=VerticalAlignment.Center,
                CaretBrush=B(Aqua),SelectionBrush=B("#27676D"),FontFamily=CodeFace,FontSize=compact?13:14,
                Background=B(FieldBg),BorderBrush=B("#304153"),Foreground=B(Ink),ToolTip=label,VerticalContentAlignment=VerticalAlignment.Center};
            AutomationProperties.SetName(b,label);
            return b;
        }
        internal static TextBox Read(string text,double size=13.2,string color=Ink,bool wrap=true)
        {
            var t=new TextBox {Text=text??"",IsReadOnly=true,IsUndoEnabled=false,AcceptsReturn=true,
                FontFamily=CodeFace,FontSize=size,Foreground=B(color),Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                HorizontalScrollBarVisibility=wrap?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top,
                SelectionBrush=B("#296475"),TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,Padding=new Thickness(0)};
            TextBlock.SetLineHeight(t,size*1.46);
            AutomationProperties.SetName(t,"文本预览");
            return t;
        }
        internal static ScrollViewer Scroll(UIElement child)
        {
            return new ScrollViewer {Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};
        }
        internal static Button Select(string current,string label,IEnumerable<string> options,Action<string> choose,double height=30)
        {
            var grid=G(new[]{-1.0,18});
            var shown=Put(grid,T(current,13,Ink,false,true));shown.ToolTip=current;
            Put(grid,Icon("down",Sub,13),1);
            var b=Click(grid,label+"  ·  "+current,null,FieldBg,"#304153",height,7);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Click+=delegate {
                var holder=new StackPanel();
                var popup=new Popup {PlacementTarget=b,Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,VerticalOffset=3};
                var scroll=Scroll(holder);scroll.MaxHeight=320;
                var body=Box(scroll,PanelTop,"#3B5162",6,5);body.Width=Math.Max(168,Math.Min(375,b.ActualWidth+72));
                popup.Child=body;
                Button selected=null;
                foreach (string original in options)
                {
                    string name=original;
                    var pick=Click(T(name,13,name==current?Aqua:Ink,false,true),name,delegate {popup.IsOpen=false;choose(name);},name==current?"#17383F":"Transparent","Transparent",29,8);
                    pick.HorizontalContentAlignment=HorizontalAlignment.Left;
                    holder.Children.Add(pick);
                    if (name==current) selected=pick;
                }
                body.PreviewKeyDown+=delegate(object s,KeyEventArgs e){
                    if(e.Key==Key.Escape) {popup.IsOpen=false;b.Focus();e.Handled=true;}
                    if(e.Key==Key.Down || e.Key==Key.Up)
                    {
                        var focus=Keyboard.FocusedElement as UIElement;
                        if(focus!=null)focus.MoveFocus(new TraversalRequest(e.Key==Key.Up?FocusNavigationDirection.Previous:FocusNavigationDirection.Next));
                        e.Handled=true;
                    }
                };
                popup.Opened+=delegate{if(selected!=null){selected.Focus();selected.BringIntoView();}};
                popup.IsOpen=true;
            };
            return b;
        }
        internal static DrawingBrush Dots()
        {
            var d=new GeometryDrawing(B("#28394C"),null,new EllipseGeometry(new Point(1,1),.95,.95));
            var brush=new DrawingBrush(d) { TileMode=TileMode.Tile, Viewport=new Rect(0,0,21,21),
                Viewbox=new Rect(0,0,21,21),ViewportUnits=BrushMappingMode.Absolute,ViewboxUnits=BrushMappingMode.Absolute };
            brush.Freeze();return brush;
        }
    }
}
