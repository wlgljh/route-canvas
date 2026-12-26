using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace RouteCanvas
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            try
            {
                var app=new Application();
                using(var model=new Workbench())
                {
                    var desktop=new Desktop(model);
                    var area=SystemParameters.WorkArea;
                    var w=new Window {
                        Title="Route Canvas   ·   SQLite 路由工作台",Background=Ui.B(Ui.Back),
                        Foreground=Ui.B(Ui.Ink),WindowStartupLocation=WindowStartupLocation.CenterScreen,
                        Width=Math.Min(1480,area.Width*.95),Height=Math.Min(962,area.Height*.95),
                        MinWidth=Math.Min(1016,area.Width),MinHeight=Math.Min(650,area.Height),
                        WindowState=(area.Width<1340 || area.Height<830)?WindowState.Maximized:WindowState.Normal,
                        Content=desktop};
                    w.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){if(!desktop.ConfirmLeave())e.Cancel=true;};
                    app.Run(w);
                }
            }
            catch(Exception err)
            {
                string summary=err is DllNotFoundException || err is EntryPointNotFoundException ?
                   "当前系统缺少 Windows SQLite 组件。请在已更新的 64 位 Windows 10 或 11 上启动。" :
                   "启动遇到问题。请核对系统版本和 .NET Framework 4.8 环境。错误类型 "+err.GetType().Name;
                MessageBox.Show(summary,"Route Canvas",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
    }

    internal sealed partial class Desktop : Grid
    {
        private static readonly string[] Sections={"接线台","看数据","看代码","运行记录","使用说明"};
        private static readonly string[] Tools={"canvas","table","code","history","info"};
        private const string StartNote="点数据表左侧圆点设置参数，右侧设置返回字段。拖动标题可移动面板。";
        private readonly Workbench work;
        private readonly Border main = new Border(), details=new Border(), nav=new Border(), heading=new Border();
        private readonly TextBlock status=Ui.T(StartNote,12.3,Ui.Sub),indicator=Ui.T("",12,Ui.Sub,true,true);
        private readonly Border dot=Ui.Box(null,Ui.Aqua,"Transparent",5);
        private readonly List<TextBox> editors=new List<TextBox>();
        private int section;
        private bool painting,expanded;
        private double scrollOffset;
        private Graph graph;
        private TextBox target;
        private Border console;
        private Button undo,redo;
        private TextBlock scheme;
        private ScrollViewer sidebarScroll;
        private FrameworkElement filterAnchor,columnAnchor,methodAnchor;
        private Route R {get{return work.Plan;}}
        private Table Source {get{return work.Table;}}

        internal Desktop(Workbench w)
        {
            work=w;
            Focusable=true;FocusVisualStyle=null;Background=Ui.B(Ui.Back);
            UseLayoutRounding=true;
            FontOptions();
            SetScrollStyle();
            foreach (double z in new double[]{74,-1,317})ColumnDefinitions.Add(new ColumnDefinition{Width=Ui.Len(z)});
            foreach (double z in new double[]{66,-1,31})RowDefinitions.Add(new RowDefinition{Height=Ui.Len(z)});
            Ui.Put(this,heading,0,0,3);
            Ui.Put(this,nav,0,1);
            Ui.Put(this,main,1,1);
            Ui.Put(this,details,2,1);
            Ui.Put(this,Footer(),0,2,3);
            PreviewKeyDown+=Keys;
            Refresh();
        }
        private void FontOptions()
        {
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Auto);
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            FrameworkElement.SetFlowDirection(this,FlowDirection.LeftToRight);
        }
        private static Border Edge(UIElement child,Thickness side,string bg=Ui.Panel)
        {
            return new Border {Child=child,Background=Ui.B(bg),BorderBrush=Ui.B(Ui.Line),BorderThickness=side};
        }
        private UIElement Header()
        {
            var bar=Ui.G(new[]{0.0,-1,0});
            bar.Margin=Ui.M(18);
            var title=Ui.Meta("ROUTE CANVAS",Ui.Ink,18.5);
            var byline=Ui.T("SQLite 路由工作台",11.3,Ui.Sub);
            var brand=Ui.Stack(title,byline);
            brand.VerticalAlignment=VerticalAlignment.Center;
            Ui.Put(bar,Ui.Row(Ui.Icon("mark",Ui.Aqua,34),Ui.Gap(12),brand,Ui.Gap(23),
                new Border {Background=Ui.B(Ui.Line),Width=1,Height=30},Ui.Gap(18)));
            var info=Ui.G(new[]{-1.0},new[]{0.0,0});
            info.VerticalAlignment=VerticalAlignment.Center;info.Margin=new Thickness(0,0,14,0);
            var name=Ui.T(work.Database.Caption,13.5,Ui.Ink,true);
            name.ToolTip=work.Database.Caption;
            Ui.Put(info,name);scheme=Ui.Put(info,Ui.T("",11.5,Ui.Quiet),0,1);
            Ui.Put(bar,info,1);
            var buttons=Ui.Row(
                Ui.ActionButton("打开副本","database",OpenFile,false,"打开已关闭的 SQLite 独立副本  ·  Ctrl+O"),
                Ui.Gap(7),Ui.ActionButton("打开方案","open",OpenPlan),
                Ui.Gap(7),Ui.ActionButton("保存方案","save",()=>SavePlan(),false,"只保存字段、路由与布局  ·  Ctrl+S"),
                Ui.Gap(7),Ui.ActionButton("导出 Python","export",Export),
                Ui.Gap(15),Ui.ActionButton("运行  F5","run",Run,true,"执行当前 GET 查询  ·  F5"));
            Ui.Put(bar,buttons,2);
            return Edge(bar,new Thickness(0,0,0,1),"#111B27");
        }
        private UIElement Footer()
        {
            var g=Ui.G(new double[]{0,-1,0,0});
            g.Margin=Ui.M(16);
            dot.Width=7;dot.Height=7;dot.VerticalAlignment=VerticalAlignment.Center;dot.Margin=new Thickness(0,0,9,0);
            Ui.Put(g,dot);Ui.Put(g,status,1);indicator.Margin=Ui.M(13);Ui.Put(g,indicator,2);
            Ui.Put(g,Ui.Row(Ui.Icon("lock",Ui.Quiet,12),Ui.Gap(5),Ui.T("本地只读",11.7,Ui.Sub),Ui.Gap(12),Ui.Meta("v1.0",Ui.Quiet,11.5)),3);
            return Edge(g,new Thickness(0,1,0,0),"#0F1822");
        }
        private UIElement Rail()
        {
            var g=Ui.G(null,new double[]{-1,0});
            var stack=Ui.Stack(Ui.Gap(0,12));
            for(int i=0;i<Sections.Length;i++)
            {
                int ix=i;bool selected=section==ix;
                var icon=Ui.Icon(Tools[i],selected?Ui.Aqua:Ui.Sub,20);
                icon.HorizontalAlignment=HorizontalAlignment.Center;
                var lab=Ui.T(Sections[i],12.0,selected?Ui.Aqua:Ui.Sub,selected);
                lab.HorizontalAlignment=HorizontalAlignment.Center;
                var cell=Ui.Stack(icon,Ui.Gap(0,5),lab);
                var b=Ui.Click(cell,Sections[i],()=>Go(ix),selected?"#193640":"Transparent",selected?"#284C56":"Transparent",61,2);
                b.Margin=new Thickness(6,0,6,6);
                stack.Children.Add(b);
            }
            Ui.Put(g,stack);
            var reload=Ui.Click(Ui.Stack(Ui.Icon("rows",Ui.Quiet,17),Ui.Gap(0,4),Ui.T("载入样例",11.5,Ui.Sub)), "重新载入虚构的零件库存库",Sample,"Transparent","Transparent",58,2);
            reload.Margin=new Thickness(5,0,5,8);
            Ui.Put(g,reload,0,1);
            return Edge(g,new Thickness(0,0,1,0),"#0F1822");
        }
        internal void Go(int index)
        {
            if(index<0 || index>=Sections.Length) return;
            if(IsKeyboardFocusWithin) Focus();
            section=index;expanded=false;
            Refresh();
            Notice(index==0 ? StartNote : index==1?"预览只在本机显示。选择一行可用它的参数重新查询。":
                index==2?"导出后用 Python 3.10 或更高版本运行。真实数据库文件和当前请求值不会写入代码。":
                index==3?"仅保留本次打开该表时的近期记录。切换表或退出即清除。":"示例数据为虚构。操作前请先阅读快照要求。",false);
        }
        private void ResetMain()
        {
            section=0;scrollOffset=0;sidebarScroll=null;expanded=false;graph=null;
            Refresh();
        }
        private void Refresh()
        {
            if(painting)return;
            painting=true;
            try
            {
                if(sidebarScroll!=null) scrollOffset=sidebarScroll.VerticalOffset;
                editors.Clear();
                details.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;
                ColumnDefinitions[2].Width=new GridLength(expanded?0:317);
                int[] pageIds=graph==null?null:graph.PageSnapshot();
                target=null;console=null;graph=null;undo=null;redo=null;
                heading.Child=Header();nav.Child=Rail();
                switch(section)
                {
                    case 0:main.Child=CanvasPage();break;
                    case 1:main.Child=DataPage();break;
                    case 2:main.Child=CodePage();break;
                    case 3:main.Child=HistoryPage();break;
                    default:main.Child=HelpPage();break;
                }
                details.Child=Inspector();
                if(graph!=null)graph.RestorePages(pageIds);
                sidebarScroll.ScrollToVerticalOffset(scrollOffset);
                SyncStatus();
            }
            finally {painting=false;}
        }
        private void SyncStatus()
        {
            scheme.Text=(work.LastSaved??"临时方案")+(work.Dirty?"  ·  未保存":"");
            scheme.Foreground=Ui.B(work.Dirty?Ui.Gold:Ui.Quiet);
            indicator.Text=work.Database.IsSample?"DEMO  /  SQLite "+work.Database.Version:"SQLite "+work.Database.Version;
            if(undo!=null)undo.IsEnabled=work.CanUndo;
            if(redo!=null)redo.IsEnabled=work.CanRedo;
        }
        private void SyncParts()
        {
            if(painting) return;
            if(graph!=null)graph.InvalidateVisual();
            if(target!=null && target.Text!=work.Request)target.Text=work.Request;
            if(console!=null)console.Child=ConsoleView();
            if(section==2)main.Child=CodePage();
            if(section==1)main.Child=DataPage();
            SyncStatus();
        }
        private void Notice(string text,bool error)
        {
            status.Text=text;status.ToolTip=text;
            status.Foreground=Ui.B(error?Ui.Red:Ui.Sub);dot.Background=Ui.B(error?Ui.Red:Ui.Aqua);
        }
        private void Report(Exception ex)
        {
            if(ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is UnauthorizedAccessException)
                Notice(ex.Message,true);
            else Notice("操作未完成。请检查文件类型、可读性或输入设置。错误类型 "+ex.GetType().Name,true);
        }
        private void Change(string message,Action apply)
        {
            try{apply();Refresh();Notice(message,false);}
            catch(Exception ex){Report(ex);}
        }
        private void Undo(){if(work.CanUndo)Change("已撤销上一步。",work.Undo);}
        private void Redo(){if(work.CanRedo)Change("已恢复上一步。",work.Redo);}
        private void Keys(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.F5){Run();e.Handled=true;return;}
            if(e.Key==Key.Escape && expanded){expanded=false;Refresh();e.Handled=true;return;}
            if(Keyboard.Modifiers!=ModifierKeys.Control)return;
            switch(e.Key)
            {
                case Key.S:SavePlan();break;
                case Key.O:OpenFile();break;
                case Key.Z:if(Keyboard.FocusedElement is TextBox)return;Undo();break;
                case Key.Y:if(Keyboard.FocusedElement is TextBox)return;Redo();break;
                case Key.Enter:Run();break;
                default:return;
            }
            e.Handled=true;
        }
        private void Run()
        {
            if(IsKeyboardFocusWithin)Focus();
            string req=target==null?work.Request:target.Text;
            try
            {
                work.Run(req);section=0;expanded=false;
                Refresh(); var rs=work.Response;
                Notice(rs.Status==200?"查询成功。返回 "+rs.Detail+"，用时 "+rs.Millis.ToString("0.00",CultureInfo.InvariantCulture)+" ms。":rs.Detail,rs.Status!=200);
            }
            catch(Exception ex){Report(ex);}
        }
        internal bool ConfirmLeave()
        {
            if(IsKeyboardFocusWithin) Focus();
            if(!work.Dirty)return true;
            var reply=MessageBox.Show("保存当前路由和布局吗？请求值和查询结果不会写入方案。","Route Canvas",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            return reply==MessageBoxResult.No || (reply==MessageBoxResult.Yes && SavePlan());
        }
        private void Sample()
        {
            if(!ConfirmLeave()) return;
            try { work.Use(Store.Sample());ResetMain();Notice(StartNote,false); }
            catch(Exception e){Report(e);}
        }
        private void ChangeTable(string name)
        {
            if(name==Source.Name || !ConfirmLeave()) return;
            try {work.ChangeTable(name);ResetMain();Notice("已切换表。可从「看数据」选择一行试跑。",false);}
            catch(Exception e) {Report(e);}
        }
        private void OpenFile()
        {
            if(!ConfirmLeave())return;
            var pick=new OpenFileDialog {Title="仅选择本机可信、已关闭的独立 SQLite 副本",Filter="SQLite 数据库|*.sqlite;*.sqlite3;*.db;*.db3|所有文件|*.*",
                CheckFileExists=true,Multiselect=false,AddExtension=false};
            if(pick.ShowDialog()!=true)return;
            if(MessageBox.Show("请确认这是可信的独立快照，原应用不会再写入它。不要选择运行中的主库、网盘同步库或来源不明的附件。工作台将以只读方式访问。","打开 SQLite 副本",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
            try
            {
                work.Use(Store.OpenSnapshot(pick.FileName));
                ResetMain();
                Notice("已打开只读副本。先选数据表，再设置允许返回的字段。",false);
            }
            catch(Exception ex){Report(ex);}
        }
        private void OpenPlan()
        {
            if(!ConfirmLeave())return;
            var pick=new OpenFileDialog {Title="当前数据库需要包含方案对应的数据表",Filter="Route Canvas|*.route.json|JSON|*.json",CheckFileExists=true};
            if(pick.ShowDialog()!=true)return;
            try
            {
                if(new FileInfo(pick.FileName).Length>64000)throw new IOException("方案文件超过 64 KB。");
                work.Load(File.ReadAllBytes(pick.FileName));work.MarkSaved(pick.FileName);
                ResetMain();Notice("方案已打开。请确认请求值和返回字段，按 F5 查询。",false);
            }
            catch(Exception ex){Report(ex);}
        }
        private bool SavePlan()
        {
            if(IsKeyboardFocusWithin) Focus();
            try
            {
                byte[] plan=R.Pack(Source);
                var pick=new SaveFileDialog {Title="保存方案，不包含库路径、请求值或结果",FileName=R.Model+".route.json",
                    DefaultExt=".json",Filter="Route Canvas 方案|*.route.json",AddExtension=true,OverwritePrompt=true};
                if(pick.ShowDialog()!=true)return false;
                if(!pick.FileName.EndsWith(".json",StringComparison.OrdinalIgnoreCase))throw new IOException("方案文件需要 .json 后缀。");
                File.WriteAllBytes(pick.FileName,plan);
                work.MarkSaved(pick.FileName);SyncStatus();
                Notice("已保存字段、路由与布局。数据库路径、参数值和结果留在当前会话。",false);
                return true;
            }
            catch(Exception ex){Report(ex);return false;}
        }
        private void Export()
        {
            if(IsKeyboardFocusWithin)Focus();
            try
            {
                string script=Exporter.Python(R,Source,work.Database.IsSample);
                var pick=new SaveFileDialog {Title="导出单文件 Python 适配器",FileName="route_"+R.Method+".py",DefaultExt=".py",
                    Filter="Python 源文件|*.py",AddExtension=true,OverwritePrompt=true};
                if(pick.ShowDialog()!=true)return;
                if(!pick.FileName.EndsWith(".py",StringComparison.OrdinalIgnoreCase))throw new IOException("导出文件需要 .py 后缀。");
                File.WriteAllText(pick.FileName,script,Exporter.Utf8);
                section=2;expanded=false;Refresh();
                Notice("已导出 "+System.IO.Path.GetFileName(pick.FileName)+"。命令中的文件名请按实际名称替换。",false);
            }
            catch(Exception ex){Report(ex);}
        }
        private void Copy(string s)
        {
            try {Clipboard.SetText(s);Notice("已复制到系统剪贴板。分享前请检查内容。",false);}
            catch(Exception){Notice("系统剪贴板正忙，可选中文本手动复制。",true);}
        }
    }
}
