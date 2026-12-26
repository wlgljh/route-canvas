using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RouteCanvas
{
    internal sealed partial class Desktop
    {
        private void FocusPanel(int panel)
        {
            if(panel==1){Go(1);return;}
            if(expanded){expanded=false;Refresh();}
            if(graph!=null)graph.SelectPanel(panel);
            var anchor=panel==0?filterAnchor:panel==3?columnAnchor:methodAnchor;
            if(anchor!=null)anchor.BringIntoView();
            Notice(panel==0?"在右侧修改请求名称和测试值。":panel==3?"返回名会同步写入 SQL 别名和 JSON 键。":"可在右侧修改方法名和返回方式。",false);
        }
        private TextBox Edit(string value,string title,Action<string> apply,int max=48,bool compact=true)
        {
            var control=Ui.Input(value,title,compact);
            control.MaxLength=max;editors.Add(control);
            string before=value;
            control.LostKeyboardFocus+=delegate {
                if(painting || !editors.Contains(control) || before==control.Text)return;
                try
                {
                    apply(control.Text);
                    before=control.Text;SyncParts();
                    Notice("设置已更新。按 F5 查询。",false);
                }
                catch(Exception ex)
                {
                    control.Text=before;Report(ex);
                }
            };
            control.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Escape){control.Text=before;Focus();e.Handled=true;}
                if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None){Focus();e.Handled=true;}
            };
            return control;
        }
        private static UIElement SectionTitle(string icon,string name,string hue,string note)
        {
            var line=Ui.G(new double[]{0,-1,0});line.Height=27;
            Ui.Put(line,Ui.Row(Ui.Icon(icon,hue,16),Ui.Gap(7),Ui.T(name,13.4,Ui.Ink,true)));
            Ui.Put(line,Ui.Meta(note,Ui.Quiet,11.5),2);
            return line;
        }
        private UIElement Mode(bool many,string title)
        {
            bool on=R.Many==many;
            return Ui.Click(Ui.T(title,12.4,on?Ui.Aqua:Ui.Sub,on),many?"返回最多 50 条，超过时带 hasMore":"多条匹配返回 409",
                ()=>{if(!on)Change("返回方式已切换，按 F5 查询。",()=>work.Edit(r=>r.Many=many));},on?"#193A41":Ui.FieldBg,on?"#35666B":Ui.Line,30);
        }
        private UIElement Inspector()
        {
            var root=Ui.G(null,new double[]{51,-1});
            var title=Ui.G(new double[]{0,-1,0});title.Margin=Ui.M(17);
            Ui.Put(title,Ui.Row(Ui.Icon("preferences",Ui.Aqua,17),Ui.Gap(9),Ui.T("配置",15,Ui.Ink,true)));
            Ui.Put(title,Ui.Meta("ROUTE  /  01",Ui.Quiet,11.8),2);
            Ui.Put(root,Edge(title,new Thickness(0,0,0,1)));
            var content=Ui.Stack();content.Margin=new Thickness(16,15,16,19);
            var targetPath=Edit(R.Path,"GET 路径",v=>work.Edit(r=>r.Path=v),100,false);
            var label=Ui.Badge("GET",Ui.Aqua,"#193D42");
            var route=Ui.G(new double[]{51,-1});Ui.Put(route,label);Ui.Put(route,targetPath,1);
            methodAnchor=route;
            content.Children.Add(route);content.Children.Add(Ui.Gap(0,12));
            var names=Ui.G(new double[]{-1,8,-1});
            Ui.Put(names,Ui.Stack(Ui.T("类名",12,Ui.Sub),Ui.Gap(0,6),Edit(R.Model,"返回类名",v=>work.Edit(r=>r.Model=v))));
            Ui.Put(names,Ui.Stack(Ui.T("方法名",12,Ui.Sub),Ui.Gap(0,6),Edit(R.Method,"查询方法名",v=>work.Edit(r=>r.Method=v))),2);
            content.Children.Add(names);content.Children.Add(Ui.Gap(0,10));
            var modes=Ui.G(new double[]{-1,6,-1});
            Ui.Put(modes,Mode(false,"单条返回"));Ui.Put(modes,Mode(true,"列表返回"),2);
            content.Children.Add(modes);
            content.Children.Add(Ui.Gap(0,16));content.Children.Add(Ui.Hair());content.Children.Add(Ui.Gap(0,9));
            var filters=WireBlock(true);filterAnchor=filters;content.Children.Add(filters);
            content.Children.Add(Ui.Gap(0,14));content.Children.Add(Ui.Hair());content.Children.Add(Ui.Gap(0,9));
            var fields=WireBlock(false);columnAnchor=fields;content.Children.Add(fields);
            content.Children.Add(Ui.Gap(0,15));
            content.Children.Add(Ui.Para("多个筛选条件按 AND 组合。保存方案时会保留字段和布局，测试值留在本次会话。",12,Ui.Quiet));
            sidebarScroll=Ui.Scroll(content);
            Ui.Put(root,sidebarScroll,0,1);
            return Edge(root,new Thickness(1,0,0,0));
        }
        private FrameworkElement WireBlock(bool input)
        {
            var wires=input?R.Inputs:R.Outputs;string hue=input?Ui.Aqua:Ui.Green;
            int max=input?8:24;
            var block=Ui.Stack(SectionTitle(input?"link":"response",input?"请求参数":"返回字段",hue,wires.Count+"  /  "+max),Ui.Gap(0,7));
            var head=Ui.G(new double[]{-1,23,-1,27});head.Margin=new Thickness(2,0,0,6);
            Ui.Put(head,Ui.T("数据库列",11.7,Ui.Quiet));
            Ui.Put(head,Ui.T(input?"请求名":"返回名",11.7,Ui.Quiet),2);block.Children.Add(head);
            for(int i=0;i<wires.Count;i++)
            {
                int index=i;Wire wire=wires[i];
                string label=input?"参数":"返回字段";
                var row=Ui.G(new double[]{-1,23,-1,27});
                var cols=Ui.Select(wire.Column,label+"源列",Source.Fields.Select(f=>f.Name),v=>{
                    if(v==wire.Column)return;
                    Change("已重新连接字段。",()=>work.Map(v,input,index));
                });
                Ui.Put(row,cols);Ui.Put(row,Ui.Icon("arrow",hue,13),1);
                Ui.Put(row,Edit(wire.Key,label+"名称",v=>work.Edit(r=>(input?r.Inputs:r.Outputs)[index].Key=v)),2);
                var remove=Ui.Tool("close","断开 "+wire.Column,()=>Change("已断开字段。",()=>work.Map(wire.Column,input,-1)),Ui.Quiet,14);
                remove.IsEnabled=wires.Count>1;
                remove.Width=25;Ui.Put(row,remove,3);
                block.Children.Add(row);
                if(input)
                {
                    block.Children.Add(Ui.Gap(0,5));
                    var values=Ui.G(new double[]{60,10,-1,27});
                    Ui.Put(values,Ui.Select(wire.Op,"运算符",Route.Operators,v=>{
                        if(v!=wire.Op)Change("比较条件已更新。",()=>work.Edit(r=>r.Inputs[index].Op=v));
                    },28));
                    var box=Edit(work.ValueFor(wire.Column),"测试值 · "+wire.Column,v=>work.Value(wire.Column,v),512);
                    box.Foreground=Ui.B(Ui.Aqua);
                    Ui.Put(values,box,2);
                    block.Children.Add(values);
                }
                block.Children.Add(Ui.Gap(0,input?12:7));
            }
            var available=Source.Fields.Select(f=>f.Name).Where(c=>!wires.Any(w=>w.Column==c)).ToArray();
            if (wires.Count<max && available.Length>0)
            {
                var b=Ui.Select(input?"+ 添加参数":"+ 添加字段",input?"从未选列中增加参数":"从未选列中增加返回字段",
                    available,v=>Change("已添加 "+v+"。",()=>work.Map(v,input,-1)),28);
                b.BorderBrush=Ui.B(Ui.Line);b.Background=Ui.B("#172532");b.Margin=new Thickness(0,0,27,0);
                block.Children.Add(b);
            }
            return block;
        }
    }
}
