using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace RouteCanvas
{
    internal sealed class Graph : FrameworkElement
    {
        internal const double W=1032,H=456;
        private static readonly string[] Colors={Ui.Aqua,Ui.Violet,Ui.Gold,Ui.Green};
        private static readonly string[] Icons={"link","database","method","response"};
        private static readonly string[] Labels={"请求参数","数据表","查询方法","返回类"};
        private static readonly string[] English={"IN","SQL","FN","OUT"};
        private static readonly double[] Widths={250,298,250,263};
        private readonly Workbench work;
        private readonly Action<string,Action> change;
        private readonly Action<int> focus;
        private readonly Action<string,bool> status;
        private readonly List<int> layers=new List<int>{0,1,2,3};
        private readonly List<Hit> hits=new List<Hit>();
        private readonly int[] pages={0,0,0,0};
        private readonly PointSpec[] pos = new PointSpec[4];
        private static readonly int[] PerPage={3,8,1,5};
        private static readonly Typeface UiFont=new Typeface(Ui.TextFace,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        private static readonly Typeface UiBold=new Typeface(Ui.TextFace,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        private static readonly Typeface Mono=new Typeface(Ui.CodeFace,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        private static readonly Typeface MonoBold=new Typeface(Ui.CodeFace,FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        private static readonly CultureInfo Locale=CultureInfo.GetCultureInfo("zh-CN");
        private double dpi=1;
        private Hit hover,action;
        private Point last,down,origin;
        private bool moved;
        private int active=-1;
        private Route R {get{return work.Plan;}}
        private List<Field> Fields {get{return work.Table.Fields;}}
        private sealed class Hit
        {
            internal string Kind,Tip;
            internal int Panel,Row;
            internal Rect Area;
        }
        internal Graph(Workbench model,Action<string,Action> commit,Action<int> select,Action<string,bool> notice)
        {
            work=model;change=commit;focus=select;status=notice;
            Width=W; Height=H; SnapsToDevicePixels=false;ClipToBounds=true;Focusable=true;FocusVisualStyle=null;
            for(int i=0;i<4;i++)
            {
                var p=R.Layout==null?null:R.Layout[i];
                pos[i]=p==null?DefaultPoint(i):new PointSpec{X=p.X,Y=p.Y,Folded=p.Folded};
            }
            MouseLeave+=delegate{if (action==null) {hover=null; InvalidateVisual();}};
            LostMouseCapture+=delegate{if(action!=null){RestoreDrag();action=null;moved=false;InvalidateVisual();}};
        }
        internal void SelectPanel(int i) { active=i;InvalidateVisual(); }
        internal int[] PageSnapshot(){return (int[])pages.Clone();}
        internal void RestorePages(int[] next)
        {
            if(next!=null && next.Length==pages.Length)
                for(int i=0;i<pages.Length;i++) pages[i]=Math.Max(0,Math.Min(next[i],PageCount(i)-1));
        }
        private int Total(int panel) {return panel==0?R.Inputs.Count:panel==1?Fields.Count:panel==3?R.Outputs.Count:0;}
        private int Visible(int panel) {return Math.Min(PerPage[panel],Total(panel));}
        private int Start(int panel) {return pages[panel]*PerPage[panel];}
        private int PageCount(int panel) {return Math.Max(1,(Total(panel)+PerPage[panel]-1)/PerPage[panel]);}
        private double FullHeight(int i)
        {
            if(i==0) return 103+39*Visible(i);
            if(i==1) return 117+36*Visible(i);
            if(i==2) return 133;
            return 123+43*Visible(i);
        }
        private PointSpec DefaultPoint(int i)
        {
            double[] left={25,366,25,746},top={36,(H-FullHeight(1))/2,283,(H-FullHeight(3))/2};
            return new PointSpec{X=left[i]/(W-Widths[i]),Y=top[i]/(H-FullHeight(i))};
        }
        private Rect Bounds(int panel)
        {
            double height=pos[panel].Folded?43:FullHeight(panel);
            return new Rect(Math.Round(pos[panel].X*(W-Widths[panel])),
                Math.Round(pos[panel].Y*(H-height)),Widths[panel],height);
        }
        private void SavePlace(string message)
        {
            var next=pos.Select(p=>new PointSpec{X=p.X,Y=p.Y,Folded=p.Folded}).ToList();
            change(message,()=>work.Edit(r=>r.Layout=next,true));
        }
        private static double Clamp(double n) {return Math.Min(1,Math.Max(0,n));}
        private void Move(int i,Point topLeft)
        {
            Rect b=Bounds(i);
            pos[i].X=Clamp(topLeft.X/(W-b.Width));
            pos[i].Y=Clamp(topLeft.Y/(H-b.Height));
        }
        private void RestoreDrag()
        {
            if(action!=null && action.Kind=="drag")Move(action.Panel,origin);
        }
        private static Pen Stroke(string color,double w=1)
        {return new Pen(Ui.B(color),w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};}
        private static void Label(DrawingContext dc,string text,double x,double y,double width,double size,string color,bool mono=false,bool bold=false,double dpi=1,TextAlignment align=TextAlignment.Left)
        {
            string s=text??"";
            if(s.Length>230) s=s.Substring(0,Char.IsHighSurrogate(s[227])?227:228)+"…";
            var fmt=new FormattedText(s.Replace('\r',' ').Replace('\n',' ').Replace('\t',' '),Locale,FlowDirection.LeftToRight,
                mono?(bold?MonoBold:Mono):(bold?UiBold:UiFont),size,Ui.B(color),dpi);
            fmt.MaxTextWidth=Math.Max(1,width);fmt.MaxLineCount=1;fmt.Trimming=TextTrimming.CharacterEllipsis;fmt.TextAlignment=align;
            dc.DrawText(fmt,new Point(x,y-fmt.Height/2));
        }
        private void Txt(DrawingContext d,string text,double x,double y,double width,double size,string color,bool code=false,bool bold=false)
        { Label(d,text,x,y,width,size,color,code,bold,dpi); }
        private void End(DrawingContext d,string text,double x,double y,double width,double size,string color,bool code=true,bool bold=false)
        { Label(d,text,x,y,width,size,color,code,bold,dpi,TextAlignment.Right); }
        private void Glyph(DrawingContext d,string name,double x,double y,double size,string color)
        {
            d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(size/24,size/24));
            d.DrawGeometry(null,Stroke(color,2),Geometry.Parse(Ui.Glyphs[name]));d.Pop();d.Pop();
        }
        private static void Line(DrawingContext d,Point a,Point b,string color,double width=1)
        {d.DrawLine(Stroke(color,width),a,b);}
        private void Area(string kind,int i,int row,Rect r,string tip)
        {hits.Add(new Hit{Kind=kind,Panel=i,Row=row,Area=r,Tip=tip});}
        private Hit At(Point p)
        {return hits.LastOrDefault(h=>h.Area.Contains(p));}
        private bool Hot(string kind,int i,int row)
        {return hover!=null && hover.Kind==kind && hover.Panel==i && hover.Row==row;}
        private double RowY(int panel,int index)
        {
            var b=Bounds(panel);int j=index-Start(panel);
            if (pos[panel].Folded || j<0 || j>=PerPage[panel]) return b.Top+21;
            return b.Top+(panel==0?108+j*39:panel==1?106+j*36:109+j*43);
        }
        private Point Anchor(int panel,int idx,bool right)
        {
            Rect b=Bounds(panel);
            return new Point(right?b.Right:b.Left,RowY(panel,idx));
        }
        private static void Cable(DrawingContext d,Point from,Point to,string color,bool hot,bool dash=false)
        {
            double off=Math.Max(28,Math.Min(165,Math.Abs(to.X-from.X)*.46));
            var curve=new StreamGeometry();
            using(var ctx=curve.Open())
            {
                ctx.BeginFigure(from,false,false);
                ctx.BezierTo(new Point(from.X+off,from.Y),new Point(to.X-off,to.Y),to,true,true);
            }
            curve.Freeze();
            var stroke=Stroke(color,hot?3:1.8);
            if(dash)stroke.DashStyle=new DashStyle(new double[]{3,4},0);
            d.PushOpacity(hot?.24:.09);d.DrawGeometry(null,Stroke(color,hot?11:7),curve);d.Pop();
            d.PushOpacity(hot?1:.82);
            d.DrawGeometry(null,stroke,curve);d.Pop();
            if (to.X>from.X+55 && !dash)
            {
                Point mid,dir;
                curve.GetFlattenedPathGeometry().GetPointAtFractionLength(.55,out mid,out dir);
                Vector heading=new Vector(dir.X,dir.Y);
                if(heading.Length>0)
                {
                    heading.Normalize();
                    Vector normal=new Vector(-dir.Y,dir.X);
                    d.DrawLine(Stroke(color,1.8),mid-heading*4+normal*3,mid+heading*1.6);
                    d.DrawLine(Stroke(color,1.8),mid-heading*4-normal*3,mid+heading*1.6);
                }
            }
        }
        private bool OnPage(int p,int n){return n>=Start(p) && n<Start(p)+PerPage[p];}
        private void Wires(DrawingContext d,bool input)
        {
            var set=input ? R.Inputs : R.Outputs;
            int p=input?0:3;
            for(int row=0;row<set.Count;row++)
            {
                int field=Fields.FindIndex(f=>f.Name==set[row].Column);
                if(field<0 || (!pos[p].Folded && !OnPage(p,row)) || (!pos[1].Folded && !OnPage(1,field))) continue;
                Point a=input ? Anchor(p,row,true) : Anchor(1,field,true);
                Point b=input ? Anchor(1,field,false) : Anchor(p,row,false);
                bool hi=hover!=null && ((hover.Panel==1 && hover.Row==field) || (hover.Panel==p && hover.Row==row));
                Cable(d,a,b,input ? Ui.Aqua:Ui.Green,hi);
            }
        }
        private void Port(DrawingContext d,int panel,int row,bool right,bool on,string hue)
        {
            Point p=Anchor(panel,row,right);
            string kind=panel==1?(right?"dbOut":"dbIn"):(panel==0?"param":"alias");
            bool hi=Hot(kind,panel,row);
            d.DrawEllipse(Ui.B(Ui.Back),Stroke(on||hi?hue:"#546678",1.7),p,hi?7.6:5.5,hi?7.6:5.5);
            if(on || hi) d.DrawEllipse(Ui.B(hue),null,p,hi?4.4:2.9,hi?4.4:2.9);
            else
            {
                Line(d,new Point(p.X-2,p.Y),new Point(p.X+2,p.Y),Ui.Quiet);
                Line(d,new Point(p.X,p.Y-2),new Point(p.X,p.Y+2),Ui.Quiet);
            }
            string tip=panel==1 ? (on?"点击移除":"点击连接")+(right?"返回字段":"请求参数")+" · "+Fields[row].Name :
                "从此处拖到数据表的"+(panel==0?"左":"右")+"端口，替换映射";
            Area(kind,panel,row,new Rect(p.X-12,p.Y-12,24,24),tip);
        }
        private void Frame(DrawingContext d,int i)
        {
            Rect r=Bounds(i);double x=r.X,y=r.Y,w=r.Width;string hue=Colors[i];
            bool lit=active==i || (action!=null && action.Panel==i && moved);
            d.PushOpacity(.3);d.DrawRoundedRectangle(Ui.B("#02070C"),null,new Rect(x+2,y+6,w,r.Height),10,10);d.Pop();
            d.DrawRoundedRectangle(Ui.B("#141F2C"),Stroke(lit?hue:"#3A4B5C",lit?1.5:1.1),r,8,8);
            var head=new Rect(x+1,y+1,w-2,41);
            d.DrawRoundedRectangle(Ui.B("#1B2B39"),null,head,7,7);
            if(!pos[i].Folded)
            {
                d.DrawRectangle(Ui.B("#1B2B39"),null,new Rect(x+1,y+29,w-2,13));
                Line(d,new Point(x,y+43),new Point(x+w,y+43),"#324458");
            }
            Line(d,new Point(x+12,y+.1),new Point(x+52,y+.1),hue,2);
            Glyph(d,Icons[i],x+14,y+11,20,hue);
            Txt(d,Labels[i],x+42,y+21.5,w-120,16,Ui.Ink,false,true);
            End(d,English[i],r.Right-92,y+22,52,12.8,hue,true,true);
            Glyph(d,pos[i].Folded?"down":"up",r.Right-29,y+14,15,Ui.Sub);
            Area("body",i,-1,r,"打开"+Labels[i]+"设置");
            Area("drag",i,-1,head,"拖动"+Labels[i]+"面板");
            Area("fold",i,-1,new Rect(r.Right-37,y+2,35,39),pos[i].Folded?"展开面板":"折叠面板");
        }
        private void PageTools(DrawingContext d,int i)
        {
            int n=PageCount(i); if (n<2) return;
            var r=Bounds(i);double x=r.Right-86,y=r.Top+67;
            Glyph(d,"left",x,y-8,16,pages[i]>0?Ui.Aqua:Ui.Quiet);
            End(d,(pages[i]+1)+"/"+n,x+16,y,33,12,Ui.Sub);
            Glyph(d,"right",x+55,y-8,16,pages[i]<n-1?Ui.Aqua:Ui.Quiet);
            Area("previous",i,-1,new Rect(x-4,y-14,25,28),"上一页");
            Area("next",i,-1,new Rect(x+50,y-14,26,28),"下一页");
        }
        private void Rows(DrawingContext d,int panel)
        {
            var b=Bounds(panel);double x=b.X,y=b.Y,w=b.Width;
            if(pos[panel].Folded)return;
            int start=Start(panel),end=Math.Min(start+PerPage[panel],Total(panel));
            if(panel==0)
            {
                Txt(d,"GET",x+16,y+67,38,14,Ui.Aqua,true,true);
                Txt(d,R.Path,x+54,y+67,w-(PageCount(0)>1?144:67),16,Ui.Ink,true,true);
                for(int k=start;k<end;k++)
                {
                    var a=R.Inputs[k];double cy=RowY(0,k);
                    d.DrawRoundedRectangle(Ui.B(Hot("row",0,k)?"#274354":"#101B28"),null,new Rect(x+10,cy-16,w-20,32),4,4);
                    Txt(d,a.Key,x+18,cy,85,15,Ui.Sub,true);
                    End(d,a.Op,x+103,cy,20,13.5,Ui.Aqua);
                    End(d,work.ValueFor(a.Column),x+128,cy,w-149,15,Ui.Ink,true,true);
                    Area("row",0,k,new Rect(x+12,cy-17,w-24,34),a.Key+"  →  "+a.Column);
                    Port(d,0,k,true,true,Ui.Aqua);
                }
            }
            else if(panel==1)
            {
                Txt(d,R.TableName,x+17,y+67,w-(PageCount(1)>1?110:32),17,Ui.Ink,true,true);
                for(int k=start;k<end;k++)
                {
                    var f=Fields[k];double cy=RowY(1,k);
                    bool a=R.Inputs.Any(t=>t.Column==f.Name),z=R.Outputs.Any(t=>t.Column==f.Name);
                    if(a || z || Hot("row",1,k))d.DrawRoundedRectangle(Ui.B(Hot("row",1,k)?"#2D3851":a?"#17333E":"#1B3232"),null,new Rect(x+9,cy-15,w-18,30),4,4);
                    if(f.Primary)Glyph(d,"key",x+17,cy-8,16,Ui.Gold);
                    else d.DrawEllipse(Ui.B("#53687B"),null,new Point(x+25,cy),2.2,2.2);
                    Txt(d,f.Name,x+42,cy,w-139,15.2,(a||z)?Ui.Ink:Ui.Sub,true);
                    End(d,f.Type,x+w-95,cy,75,12.8,Ui.Sub);
                    Area("row",1,k,new Rect(x+14,cy-17,w-27,34),f.Name+"  /  "+f.Type);
                    Port(d,1,k,false,a,Ui.Aqua);Port(d,1,k,true,z,Ui.Green);
                }
                Txt(d,Fields.Count+" 个字段",x+17,b.Bottom-17,112,12.6,Ui.Sub);
                End(d,"SQLite  "+work.Database.Version,x+112,b.Bottom-17,w-130,12.5,Ui.Quiet);
            }
            else if(panel==2)
            {
                Txt(d,R.Method+"()",x+16,y+70,w-32,16.5,Ui.Ink,true,true);
                var mode=R.Many?"列表 · 最多 50 条":"单条 · 冲突时停止";
                Txt(d,mode,x+16,y+105,w-64,13.5,Ui.Sub);
                Glyph(d,"arrow",b.Right-35,y+96,18,Ui.Gold);
            }
            else
            {
                Txt(d,R.Model+(R.Many?"[]":""),x+16,y+67,w-(PageCount(3)>1?106:32),17,Ui.Ink,true,true);
                var response=work.Response;
                bool available=response!=null && response.Status==200 && response.Records.Count>0;
                for(int k=start;k<end;k++)
                {
                    var o=R.Outputs[k];double cy=RowY(3,k);
                    string v=Fields.First(f=>f.Name==o.Column).Type;
                    if (available) v=Convert.ToString(response.Records[0][o.Key]??"null",CultureInfo.InvariantCulture);
                    d.DrawRoundedRectangle(Ui.B(Hot("row",3,k)?"#264751":"#10212B"),null,new Rect(x+10,cy-18,w-20,36),4,4);
                    Txt(d,o.Key,x+19,cy,102,14.8,Ui.Sub,true);
                    End(d,v,x+125,cy,w-146,14.5,available?Ui.Green:Ui.Quiet,true,true);
                    Area("row",3,k,new Rect(x+13,cy-19,w-26,38),o.Column+"  →  "+o.Key);
                    Port(d,3,k,false,true,Ui.Green);
                }
                Txt(d,available?(R.Many?"首条结果预览":"最近一次查询"):"字段类型",x+16,b.Bottom-18,w-95,12.5,Ui.Sub);
                End(d,"JSON",x+w-84,b.Bottom-18,65,12.5,Ui.Green);
            }
            PageTools(d,panel);
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            hits.Clear();
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,W,H));
            for(int i=0;i<4;i++)pages[i]=Math.Min(pages[i],PageCount(i)-1);
            var method=Bounds(2);var table=Bounds(1);
            Point tip=new Point(table.Left,table.Bottom-(pos[1].Folded?20:17));
            var src=new Point(method.Right,method.Top+(pos[2].Folded?21:71));
            Cable(dc,src,tip,Ui.Gold,false,true);
            Wires(dc,true);Wires(dc,false);
            foreach(int i in layers) {Frame(dc,i);Rows(dc,i);}
            dc.DrawEllipse(Ui.B(Ui.Gold),null,src,3,3);
            dc.DrawEllipse(Ui.B(Ui.Gold),null,tip,3,3);
            if(action!=null && moved && IsWire(action))
            {
                bool forward=action.Kind=="param" || action.Kind=="dbOut";
                var p=Anchor(action.Panel,action.Row,forward);
                Cable(dc,forward?p:last,forward?last:p,(action.Kind=="param"||action.Kind=="dbIn")?Ui.Aqua:Ui.Green,true);
            }
        }
        private static bool IsWire(Hit h)
        {return h.Kind=="dbOut" || h.Kind=="dbIn" || h.Kind=="param" || h.Kind=="alias";}
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            if(!BeginGesture(e.GetPosition(this)))return;
            CaptureMouse(); InvalidateVisual();e.Handled=true;
        }
        internal bool BeginGesture(Point p)
        {
            down=last=p;action=At(down);moved=false;
            if(action==null)return false;
            origin=Bounds(action.Panel).TopLeft;
            layers.Remove(action.Panel);layers.Add(action.Panel);
            return true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);ContinueGesture(e.GetPosition(this));
        }
        internal void ContinueGesture(Point p)
        {
            last=p;
            if(action!=null && (last-down).Length>4)moved=true;
            if(action!=null && action.Kind=="drag" && moved) Move(action.Panel,origin+(last-down));
            var next=At(last);
            if (next!=hover || action!=null)
            {
                hover=next;
                Cursor=hover==null?Cursors.Arrow:hover.Kind=="drag"?Cursors.SizeAll:IsWire(hover)?Cursors.Cross:Cursors.Hand;
                ToolTip=hover==null?null:hover.Tip;
                InvalidateVisual();
            }
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if(action==null)return;
            e.Handled=true;EndGesture(e.GetPosition(this));
        }
        internal void EndGesture(Point p)
        {
            Hit from=action,to=At(p);bool drag=moved;
            action=null;moved=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
            InvalidateVisual();if(from==null)return;
            if(from.Kind=="drag" && drag){SavePlace("面板位置已调整，保存方案可保留布局。");return;}
            if(drag && IsWire(from))
            {
                if(to!=null && (IsWire(to)||to.Kind=="row"))
                {
                    Hit field=from.Panel==1?from:to;
                    Hit target=from.Panel==1?to:from;
                    if(field.Panel==1 && (target.Panel==0 || target.Panel==3) &&
                        (field.Kind=="row" || field.Kind==(target.Panel==0?"dbIn":"dbOut")))
                    {
                        Connect(field.Row,target.Panel==0,target.Row);return;
                    }
                }
                status("参数连到表左侧，返回名连到表右侧。也可以直接点表两侧的圆点。",false);return;
            }
            if(to==null || drag || from.Kind!=to.Kind || from.Panel!=to.Panel || from.Row!=to.Row)return;
            switch(from.Kind)
            {
                case "fold":
                    var top=Bounds(from.Panel).TopLeft;
                    pos[from.Panel].Folded=!pos[from.Panel].Folded;
                    Move(from.Panel,top);
                    SavePlace("面板显示方式已更新。");break;
                case "next":pages[from.Panel]=Math.Min(PageCount(from.Panel)-1,pages[from.Panel]+1);break;
                case "previous":pages[from.Panel]=Math.Max(0,pages[from.Panel]-1);break;
                case "dbIn":case "dbOut":Connect(from.Row,from.Kind=="dbIn",-1);break;
                case "alias":case "param":status(from.Tip,false);break;
                default:focus(from.Panel);break;
            }
        }
        internal void Connect(int field,bool input,int replace)
        {
            string name=Fields[field].Name;
            change("映射已更新。按 F5 重新查询。",delegate{
                work.Map(name,input,replace);
                int p=input?0:3;
                var set=input?R.Inputs:R.Outputs;
                int n=set.FindIndex(w=>w.Column==name);
                if(n>=0) pages[p]=n/PerPage[p];
            });
        }
    }
}
