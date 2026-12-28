using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RouteCanvas
{
    internal sealed partial class Desktop
    {
        private UIElement TitleStrip(string icon,string title,UIElement right=null)
        {
            var top=Ui.G(new double[]{0,-1,0});top.Margin=Ui.M(17);
            Ui.Put(top,Ui.Row(Ui.Icon(icon,Ui.Aqua,18),Ui.Gap(9),Ui.T(title,15.2,Ui.Ink,true)));
            if(right!=null)Ui.Put(top,right,2);
            return Edge(top,new Thickness(0,0,0,1));
        }
        private UIElement CanvasPage()
        {
            var root=Ui.G(null,new double[]{51,-72,51,expanded?0:-28});
            root.RowDefinitions[1].MinHeight=226;
            root.RowDefinitions[3].MinHeight=expanded?0:130;
            var top=Ui.G(new double[]{0,-1,0});top.Margin=Ui.M(16);
            var chooser=Ui.Select(Source.Name,"选择数据表",work.Database.Names,ChangeTable,31);
            chooser.Width=171;
            Ui.Put(top,Ui.Row(Ui.Icon("database",Ui.Violet,17),Ui.Gap(7),Ui.T("数据表",12.6,Ui.Sub),Ui.Gap(9),chooser));
            undo=Ui.Tool("back","撤销  Ctrl+Z",Undo);redo=Ui.Tool("forward","重做  Ctrl+Y",Redo);
            var reset=Ui.Click(Ui.Row(Ui.Icon("arrange",Ui.Sub,15),Ui.Gap(5),Ui.T("整理布局",12.2,Ui.Sub)),"恢复默认布局并展开全部节点",
                ()=>{if(R.Layout!=null)Change("已整理布局。",()=>work.Edit(r=>r.Layout=null,true));else Notice("当前为默认布局。",false);});
            var zoom=Ui.Tool(expanded?"shrink":"zoom",expanded?"退出放大  Esc":"放大画布",()=>{expanded=!expanded;Refresh();Notice(expanded?"按 Esc 退出放大。F5 运行后自动恢复结果区。":StartNote,false);},expanded?Ui.Aqua:Ui.Sub);
            Ui.Put(top,Ui.Row(undo,Ui.Gap(3),redo,Ui.Gap(10),new Border {Background=Ui.B(Ui.Line),Width=1,Height=17},Ui.Gap(7),reset,Ui.Gap(5),zoom),2);
            Ui.Put(root,Edge(top,new Thickness(0,0,0,1)));
            var stage=Ui.G(null);stage.Background=Ui.B("#0C141F");
            Ui.Put(stage,new Border{Background=Ui.Dots(),Opacity=.78});
            graph=new Graph(work,Change,FocusPanel,Notice);
            TextOptions.SetTextFormattingMode(graph,TextFormattingMode.Ideal);
            var view=new Viewbox {Child=graph,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.Both,Margin=new Thickness(4,1,4,1)};
            Ui.Put(stage,view);Ui.Put(root,stage,0,1);
            var request=Ui.G(new double[]{0,-1,0});request.Margin=Ui.M(16);
            Ui.Put(request,Ui.Row(Ui.Badge("GET",Ui.Aqua,"#1C3C42"),Ui.Gap(10)));
            target=Ui.Input(work.Request,"只在本机执行。按 Enter 或 F5 请求。");
            target.MaxLength=8192;target.FontSize=14.5;
            target.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;Run();}};
            Ui.Put(request,target,1);
            Ui.Put(request,Ui.Row(Ui.Gap(9),Ui.Tool("copy","复制当前请求",()=>Copy(target.Text)),
                Ui.Tool("run","执行本机查询  ·  F5",Run,Ui.Aqua,16)),2);
            Ui.Put(root,Edge(request,new Thickness(0,1,0,1),"#13202C"),0,2);
            console=new Border{Child=ConsoleView(),Visibility=expanded?Visibility.Collapsed:Visibility.Visible};
            Ui.Put(root,console,0,3);
            return root;
        }
        private UIElement ConsoleView()
        {
            var both=Ui.G(new double[]{-1,1,-1});
            var rs=work.Response;
            var sql=R.Sql(Source);
            Ui.Put(both,Terminal("terminal","参数化 SQL",Ui.Badge("SQLite",Ui.Sub,"#21303F"),sql,Ui.Sub,()=>Copy(sql)));
            Ui.Put(both,new Border{Background=Ui.B(Ui.Line)},1);
            string hue=rs==null?Ui.Quiet:rs.Status==200?Ui.Green:Ui.Red;
            var label=rs==null ? "待执行":rs.Status==200?"200 OK":rs.Status.ToString(CultureInfo.InvariantCulture);
            string info=rs==null?"":rs.Millis.ToString("0.00",CultureInfo.InvariantCulture)+" ms";
            var tag=Ui.Row(Ui.T(info,11.7,Ui.Sub,false,true),Ui.Gap(8),Ui.Badge(label,hue,rs==null?"#1E2C37":rs.Status==200?"#1D382F":"#422B31"));
            Ui.Put(both,Terminal("response","返回 JSON",tag,rs==null?"按 F5 查询，结果显示在这里。":rs.Json,
                rs==null?Ui.Quiet:rs.Status==200?"#C7EFD9":"#F7B3A9",rs==null?null:(Action)(()=>Copy(rs.Json))),2);
            return both;
        }
        private static UIElement Terminal(string icon,string title,UIElement meta,string code,string color,Action copy)
        {
            var root=Ui.G(null,new double[]{39,-1});root.Background=Ui.B("#0F1824");
            var bar=Ui.G(new double[]{0,-1,0});bar.Margin=Ui.M(16);
            Ui.Put(bar,Ui.Row(Ui.Icon(icon,Ui.Sub,15),Ui.Gap(7),Ui.T(title,12.6,Ui.Ink,true)));
            var btn=Ui.Tool("copy","复制"+title,copy,Ui.Quiet,14);btn.IsEnabled=copy!=null;
            Ui.Put(bar,Ui.Row(meta,Ui.Gap(5),btn),2);
            Ui.Put(root,bar);
            var text=Ui.Read(code,13.7,color);text.Margin=new Thickness(16,0,10,9);
            Ui.Put(root,text,0,1);
            return root;
        }
        private UIElement DataPage()
        {
            var page=Ui.G(null,new double[]{51,62,-1,44});
            var choose=Ui.Select(Source.Name,"选择预览表",work.Database.Names,ChangeTable,31);choose.Width=204;
            Ui.Put(page,TitleStrip("table","数据预览",choose));
            var summary=Ui.G(new double[]{-1,0});summary.Margin=Ui.M(19);
            Ui.Put(summary,Ui.T(Source.Name+"   /   "+Source.Fields.Count+" 个字段",14.4,Ui.Ink,true,true));
            Ui.Put(summary,Ui.Badge("只读快照",Ui.Aqua,"#183B40"),1);
            Ui.Put(page,summary,0,1);
            List<object[]> rows;
            try { rows=work.Database.Preview(Source,20); }
            catch(Exception ex){var msg=Ui.Para(ex.Message,14,Ui.Red);msg.Margin=new Thickness(20);Ui.Put(page,msg,0,2);return page;}
            var fields=Source.Fields.Take(32).ToList();
            var sizes=new List<double>{94};
            foreach(var f in fields) sizes.Add(Math.Max(134,Math.Min(210,f.Name.Length*8+39)));
            var grid=Ui.G(sizes.ToArray(),Enumerable.Repeat(40.0,rows.Count+1).ToArray());
            grid.VerticalAlignment=VerticalAlignment.Top;grid.HorizontalAlignment=HorizontalAlignment.Left;
            for(int row=0;row<=rows.Count;row++)
            {
                string bg=row==0?"#1A293A":(row%2==0?"#101924":"#121E2B");
                var back=new Border {Background=Ui.B(bg),BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ui.B(Ui.Line)};
                Ui.Put(grid,back,0,row,sizes.Count);
                if(row==0) Ui.Put(grid,Ui.T("  试跑此行",12,Ui.Sub));
                else
                {
                    object[] record=rows[row-1];
                    var action=Ui.Click(Ui.Row(Ui.Icon("run",Ui.Aqua,12),Ui.Gap(5),Ui.T("查询",12,Ui.Aqua)),"将本行的参数填入当前路由后查询",
                        delegate {try{work.UseRow(record);RunWithValues();}catch(Exception ex){Report(ex);}},"#153137","#2A5157",26);
                    action.Margin=Ui.M(10);
                    Ui.Put(grid,action,0,row);
                }
                for(int c=0;c<fields.Count;c++)
                {
                    var field=fields[c];
                    string s=row==0?field.Name:Convert.ToString(rows[row-1][c]??"NULL",CultureInfo.InvariantCulture);
                    string hue=row>0?Ui.Ink:field.Primary?Ui.Gold:Ui.Sub;
                    var cell=Ui.T(s.Length>140?s.Substring(0,139)+"…":s,13.5,hue,row==0,true);
                    cell.Margin=Ui.M(9);
                    cell.ToolTip=row==0?field.Name+"  /  "+field.Type:s.Length>360?s.Substring(0,359)+"…":s;
                    Ui.Put(grid,cell,c+1,row);
                }
            }
            var scroll=Ui.Scroll(grid);scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;scroll.Margin=Ui.M(18);
            Ui.Put(page,scroll,0,2);
            var foot=Ui.T("显示前 20 行、前 32 列。仅把已配置的参数带入请求。",12.4,Ui.Quiet);foot.Margin=Ui.M(20);
            Ui.Put(page,foot,0,3);
            return page;
        }
        private void RunWithValues()
        {
            work.Run(work.Request);section=0;Refresh();
            Notice(work.Response.Status==200?"已按所选行的参数执行查询。":work.Response.Detail,work.Response.Status!=200);
        }
        private UIElement CodePage()
        {
            var page=Ui.G(null,new double[]{51,0,1,-1});
            string source=Exporter.Python(R,Source,work.Database.IsSample);
            string call=Exporter.Call(R,Source,work.Database.IsSample);
            string cmd=Exporter.Command(R,Source,work.Database.IsSample);
            var actions=Ui.Row(
                Ui.ActionButton("复制命令","copy",()=>Copy(cmd),false,"复制终端命令"),
                Ui.Gap(7),Ui.ActionButton("复制调用","code",()=>Copy(call),false,"复制项目调用示例，放入同目录的另一个 .py 文件"),
                Ui.Gap(7),Ui.ActionButton("复制源码","copy",()=>Copy(source),false,"复制完整 Python 源码"));
            Ui.Put(page,TitleStrip("code","Python 单文件",actions));
            var example=Ui.Read(cmd,13.4,Ui.Aqua);example.MinHeight=22;example.MaxHeight=62;
            string hint=work.Database.IsSample
                ? "命令使用内置样例。点「复制调用」，把示例粘到同目录的另一个 .py 文件即可运行。"
                : "请替换 snapshot.sqlite 和 VALUE。点「复制调用」，把示例放在同目录的另一个 .py 文件里。";
            var note=Ui.Stack(Ui.T("终端运行   /   Python 3.10+",13.4,Ui.Ink,true),Ui.Gap(0,7),example,Ui.Gap(0,5),
                Ui.Para(hint+" 导出时改过文件名，请同步修改命令和导入名。",12.3,Ui.Sub));
            note.Margin=new Thickness(19,13,16,12);
            Ui.Put(page,note,0,1);Ui.Put(page,Ui.Hair(),0,2);
            var text=Ui.Read(source,13.2,"#BDD0E1",false);text.Margin=new Thickness(18,14,4,4);
            Ui.Put(page,text,0,3);return page;
        }
        private UIElement HistoryPage()
        {
            var page=Ui.G(null,new double[]{51,-1});
            Ui.Put(page,TitleStrip("history","运行记录",Ui.ActionButton("清空记录","clear",()=>{work.Runs.Clear();Refresh();Notice("已清空运行记录。",false);})));
            var list=Ui.Stack();list.Margin=new Thickness(19,17,19,10);
            list.Children.Add(Ui.Para("仅保存在本次会话内。回放会恢复当时的映射并重新查询当前快照。最多保留 16 条。",13));
            list.Children.Add(Ui.Gap(0,15));
            if(work.Runs.Count==0)list.Children.Add(Ui.T("暂无记录。按 F5 发起一次查询。",14,Ui.Sub));
            foreach(var item in work.Runs)
            {
                var entry=item;var rs=entry.Response;
                var row=Ui.G(new double[]{-1,94});
                var top=Ui.Row(Ui.Badge(rs.Status.ToString(CultureInfo.InvariantCulture),rs.Status==200?Ui.Green:Ui.Red,"#1D313A"),
                    Ui.Gap(10),Ui.T(item.At.ToString("HH:mm:ss",CultureInfo.InvariantCulture),12.6,Ui.Sub,false,true),Ui.Gap(12),Ui.T(rs.Millis.ToString("0.00",CultureInfo.InvariantCulture)+" ms",12.6,Ui.Quiet,false,true));
                Ui.Put(row,Ui.Stack(top,Ui.Gap(0,9),Ui.T("GET "+item.Target,14,Ui.Ink,true,true),Ui.Gap(0,4),Ui.T(item.Plan.Signature+"   /   "+rs.Detail,12.6,Ui.Sub,false,true)));
                Ui.Put(row,Ui.ActionButton("回放","run",()=>{try{work.Recall(entry);Go(0);}catch(Exception ex){Report(ex);}}),1);
                list.Children.Add(Ui.Box(row,Ui.Panel,Ui.Line,7,14));list.Children.Add(Ui.Gap(0,10));
            }
            Ui.Put(page,Ui.Scroll(list),0,1);
            return page;
        }
        private UIElement HelpPage()
        {
            var page=Ui.G(null,new double[]{51,-1});
            Ui.Put(page,TitleStrip("info","使用说明",Ui.ActionButton("载入样例","rows",Sample)));
            var column=Ui.Stack();column.Margin=new Thickness(25,22,30,28);
            string[][] topics={
               new[]{"01  /  用样例验证一条真实查询","样例在内存中建立两张 SQLite 表。把 site 从 SHA 改成 SZX，按 F5。零件 B-204 的 available 从 128 变为 42。点击数据表左侧 depot 圆点移除仓库条件，单条模式会返回 409。切到列表模式再次执行，可见两个仓库。"},
               new[]{"02  /  接线与配置","点击数据表左侧圆点增减筛选条件，右侧圆点增减输出。拖动已连接的参数或返回名端口到表内新字段，可以改接。目标字段已有连线时会交换位置。也可以在右侧选择字段、运算符，重命名参数和返回名。每个方案至少保留一条输入和一条输出。"},
               new[]{"03  /  移动与还原","拖动面板标题换位置，用右上角箭头折叠，点整理布局回到默认排布。保存方案会记录布局与字段，不保存文件路径、参数值和数据。重新打开方案前先打开对应的 SQLite 副本。"},
               new[]{"04  /  接入自己的数据","只打开可信的本机独立 SQLite 副本，确保它在使用期间不会再被写入。不要打开生产主库。若有 WAL、SHM 或 journal 文件，请在原应用导出一致副本。工作台仅列普通表，最多 512 张。预览会显示未选择的列，截图前请遮挡敏感信息。"},
               new[]{"05  /  查询规则","参数作为文本绑定，比较遵循 SQLite 列亲和性。多个条件以 AND 连接。空字符串与 NULL 不同。仅接受带参数的 GET 相对路径。单条匹配 0 行返回 404，多行返回 409。列表最多展示前 50 行并标明 hasMore，不保证排序。"},
               new[]{"06  /  导出和隐私","Python 导出含表名、列名、路由与代码。内置样例另附虚构行。真实数据副本需要运行时单独传入。桌面端不启动服务器。导出脚本的 --serve 会在 127.0.0.1 临时开放只读接口，请保管打印出的地址。复制会写入系统剪贴板。"},
               new[]{"07  /  快捷键","Ctrl+O 打开数据库副本，Ctrl+S 保存方案，F5 或 Ctrl+Enter 运行。焦点离开文本框后，Ctrl+Z 撤销，Ctrl+Y 重做。可用 Tab 逐项进入配置，Enter 确认文字修改。"}
            };
            foreach(string[] item in topics)
            {
                column.Children.Add(Ui.T(item[0],15.5,Ui.Aqua,true));column.Children.Add(Ui.Gap(0,7));
                column.Children.Add(Ui.Para(item[1],13.9,Ui.Sub));column.Children.Add(Ui.Gap(0,22));
            }
            Ui.Put(page,Ui.Scroll(column),0,1);return page;
        }
    }
}
