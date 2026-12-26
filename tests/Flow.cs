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
using System.Windows.Media.Imaging;

namespace RouteCanvas
{
    internal static partial class Probe
    {
        private static void TestFlow()
        {
            using(var model=new Workbench())
            {
                Check(model.Response.Status==200 && model.Runs.Count==1, "default preview");
                string original=model.Request;
                var route=model.Plan;
                model.Value("depot","SZX");
                Check(!model.Dirty && model.Response==null && model.Request.EndsWith("SZX"),"request-only edit");
                model.Run(model.Request);
                Check((long)model.Response.Records[0]["available"]==42,"stock changes with site");
                model.Map("depot",true,-1);
                Check(model.Dirty && model.Request=="/stock?sku=B-204" && model.Response==null,"unlink site");
                model.Run(model.Request);
                Check(model.Response.Status==409,"conflicting single");
                model.Edit(p=>p.Many=true);
                model.Run(model.Request);
                Check(model.Response.Records.Count==2,"list mode");
                model.Undo();Check(!model.Plan.Many && model.Response.Status==409,"undo");
                model.Redo();Check(model.Plan.Many && model.Response.Records.Count==2,"redo");
                model.Map("depot",true,-1);
                Check(model.Request=="/stock?sku=B-204&depot=SZX","add reuses value by column");
                model.Map("sku",true,1);
                Check(model.Plan.Inputs[0].Column=="depot" && model.Plan.Inputs[1].Column=="sku","exchange wires");
                model.Undo();model.Undo();model.Undo();model.Undo();
                Check(model.Plan.Inputs.Count==2,"undo to first mapping");
                model.Recall(model.Runs.Last());
                Check(model.Request==original && model.Response.Status==200,"restore and replay");
                model.UseRow(model.Database.Preview(model.Table,6)[3]);model.Run(model.Request);
                Check(model.Response.Status==200 && (long)model.Response.Records[0]["available"]==0,"use selected row");
                Fails(()=>model.UseRow(new object[]{"X"}),"row incomplete");
                Fails(()=>model.Edit(p=>p.Method="class"),"invalid edit");
                Check(model.Plan.Method==route.Method,"invalid edit atomic");
                var packed=model.Plan.Pack(model.Table);
                Check(!Encoding.UTF8.GetString(packed).Contains("K-319"),"no request values in files");
                model.ChangeTable("depots");
                Check(model.Table.Name=="depots" && model.Runs.Count==1 && !model.CanUndo,"table reset");
                model.Load(packed);
                Check(model.Table.Name==Store.SampleTable && model.Response.Status==200 && !model.CanUndo,"reload plan");
                for(int i=0;i<21;i++)model.Run(original);
                Check(model.Runs.Count==16,"history bounded");
                Console.WriteLine("Plan edit, undo, redo, reload and replay passed");
            }
        }
        private static void TestWires()
        {
            using(var model=new Workbench())
            {
                int selected=-1;
                var board=new Graph(model,(s,action)=>action(),p=>selected=p,(s,failed)=>{});
                var background=new Border{Background=Ui.B(Ui.Back),Child=board};
                Draw(background,1032,456,"out/graph.png");
                Action<int,int,int,int> gesture=(x,y,xx,yy)=>{
                    Check(board.BeginGesture(new Point(x,y)),"graph hit test "+x+","+y);
                    board.ContinueGesture(new Point(xx,yy));board.EndGesture(new Point(xx,yy));
                };
                gesture(366,186,366,186);
                Check(model.Plan.Inputs.Count==1 && model.Plan.Inputs[0].Column=="sku","click to unlink");
                gesture(366,186,366,186);
                Check(model.Plan.Inputs.Count==2,"click to link");
                gesture(275,144,366,221);
                Check(model.Plan.Inputs.First().Column=="part_name","drag input to new column");
                gesture(746,211,664,330);
                Check(model.Plan.Outputs.First().Column=="unit_price","drag output to new column");
                gesture(416,60,453,89);
                Check(model.Plan.Layout.Count==4 && model.Plan.Layout[1].X>.535,"move table");
                Draw(background,1032,456,"out/moved.png");
                gesture(681,94,681,94);
                Check(model.Plan.Layout[1].Folded,"collapse table");
                gesture(66,346,66,346);
                Check(selected==2,"inspect method");
                var layout=model.Plan.Pack(model.Table);
                model.Load(layout);
                Check(model.Plan.Layout[1].Folded && model.Plan.Layout[1].X>.535,"reload layout");
                Console.WriteLine("Graph port routing, dragging, folding and persisted layout passed");
            }
        }
    }
}
