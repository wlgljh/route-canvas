using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace RouteCanvas
{
    internal sealed class RunItem
    {
        internal DateTime At;
        internal Route Plan;
        internal Dictionary<string,string> Values;
        internal Result Response;
        internal string Target;
    }

    internal sealed class Workbench : IDisposable
    {
        internal Store Database { get; private set; }
        internal Table Table { get; private set; }
        internal Route Plan { get; private set; }
        internal Result Response { get; private set; }
        internal Dictionary<string,string> Values { get; private set; }
        internal string Request { get; private set; }
        internal List<RunItem> Runs = new List<RunItem>();
        private List<RunItem> past = new List<RunItem>(), future = new List<RunItem>();
        internal bool CanUndo { get { return past.Count>0; } }
        internal bool CanRedo { get { return future.Count>0; } }
        internal bool Dirty { get; private set; }
        internal string LastSaved { get; private set; }

        internal Workbench() { Use(Store.Sample()); }
        public void Dispose()
        {
            if(Database!=null) {Database.Dispose(); Database=null;}
            Runs.Clear();
            past.Clear();future.Clear();
            if(Values!=null) Values.Clear();
        }
        internal void Use(Store chosen)
        {
            if (chosen==null) throw new ArgumentNullException("chosen");
            Table t;
            Route r;
            try
            {
                t=chosen.Describe(chosen.Names.First());
                r=Route.Default(t,chosen.IsSample);
                r.Validate(t);
            }
            catch { chosen.Dispose(); throw; }
            if(Database!=null) Database.Dispose();
            Database=chosen;
            Reset(t,r);
        }
        internal void ChangeTable(string name)
        {
            var t=Database.Describe(name);
            var r=Route.Default(t,Database.IsSample);
            r.Validate(t); Reset(t,r);
        }
        private void Reset(Table t, Route r)
        {
            Table=t;
            Plan=r;
            Values=new Dictionary<string,string>();
            Runs.Clear();past.Clear();future.Clear();
            if (Database.IsSample)
            {
                var first=Database.Preview(t,1);
                if(first.Count>0)
                    for(int i=0;i<first[0].Length;i++) Values[t.Fields[i].Name]=Convert.ToString(first[0][i],CultureInfo.InvariantCulture);
            }
            Request=Plan.MakeTarget(Values); Response=null; Dirty=false; LastSaved=null;
            if (Database.IsSample) Run(Request);
        }
        internal void Load(byte[] bytes)
        {
            Route r=Route.Unpack(bytes);
            var t=Database.Describe(r.TableName);
            r.Validate(t);
            Reset(t,r);
        }
        internal void MarkSaved(string path) {Dirty=false;LastSaved=Path.GetFileName(path);}
        internal static Route Clone(Route r)
        {
            return new Route {
                Format=r.Format, TableName=r.TableName, Model=r.Model, Method=r.Method, Path=r.Path, Many=r.Many,
                Inputs=r.Inputs.Select(w=>new Wire(w.Column,w.Key,w.Op)).ToList(),
                Outputs=r.Outputs.Select(w=>new Wire(w.Column,w.Key,w.Op)).ToList(),
                Layout=r.Layout==null?null:r.Layout.Select(q=>new PointSpec {X=q.X,Y=q.Y,Folded=q.Folded}).ToList()
            };
        }
        private RunItem Capture()
        {
            return new RunItem {At=DateTime.Now,Plan=Clone(Plan),Values=new Dictionary<string,string>(Values),Target=Request,Response=Response};
        }
        private void Restore(RunItem item)
        {
            Plan=Clone(item.Plan);
            Values=new Dictionary<string,string>(item.Values);
            Request=item.Target;
            Response=item.Response;
            Dirty=true;
        }
        private void Remember()
        {
            past.Add(Capture()); if(past.Count>40) past.RemoveAt(0); future.Clear();
        }
        internal void Undo()
        {
            if(!CanUndo) return;
            future.Add(Capture());
            Restore(past.Last());past.RemoveAt(past.Count-1);
        }
        internal void Redo()
        {
            if(!CanRedo) return;
            past.Add(Capture());
            Restore(future.Last());future.RemoveAt(future.Count-1);
        }
        internal void Edit(Action<Route> update, bool layoutOnly=false)
        {
            Route clone=Clone(Plan);
            update(clone);
            clone.Validate(Table);
            Remember();Plan=clone; Dirty=true;
            if(!layoutOnly)
            {
                Request=Plan.MakeTarget(Values);
                Response=null;
            }
        }
        internal void Map(string column, bool input, int replaceIndex)
        {
            if(!Table.Fields.Any(f=>f.Name==column)) throw new ArgumentException("字段不存在。");
            Edit(delegate(Route r) {
                var wires=input?r.Inputs:r.Outputs;
                var match=wires.FindIndex(w=>w.Column==column);
                if(replaceIndex>=0)
                {
                    if(replaceIndex>=wires.Count) throw new ArgumentException("请选择有效连线。");
                    if(match>=0) wires[match].Column=wires[replaceIndex].Column;
                    wires[replaceIndex].Column=column;
                }
                else if(match>=0) wires.RemoveAt(match);
                else wires.Add(new Wire(column,Route.Alias(column,wires),input?"=":null));
            });
        }
        internal void Value(string column,string text)
        {
            if (text==null || text.Length>512 || text.Any(Char.IsControl)) throw new ArgumentException("值过长或包含控制符。");
            string old;
            if(Values.TryGetValue(column,out old) && old==text) return;
            Remember();
            Values[column]=text; Request=Plan.MakeTarget(Values); Response=null;
        }
        internal void UseRow(object[] row)
        {
            var next=new Dictionary<string,string>(Values);
            foreach (Wire wire in Plan.Inputs)
            {
                int i=Table.Fields.FindIndex(f=>f.Name==wire.Column);
                if (i<0 || i>=row.Length) throw new ArgumentException("该参数不在当前预览列中。");
                if (row[i]==null || (row[i] is string && ((string)row[i]).StartsWith("base64:",StringComparison.Ordinal)))
                    throw new ArgumentException("预览行的参数是空值或二进制格式。请选择其他字段。");
                string v=Convert.ToString(row[i],CultureInfo.InvariantCulture);
                if (v.Length>512 || v.Any(Char.IsControl)) throw new ArgumentException("参数包含控制符或超出长度限制。");
                next[wire.Column]=v;
            }
            Remember();Values=next;Request=Plan.MakeTarget(Values);Response=null;
        }
        internal void Run(string target)
        {
            Request=target;
            Response=Result.Run(Database,Table,Plan,target);
            if(Response.Status!=400)
            {
                string[] values=Plan.Parse(target);
                for(int i=0;i<values.Length;i++) Values[Plan.Inputs[i].Column]=values[i];
            }
            var entry=Capture();
            Runs.Insert(0,entry);
            while (Runs.Count>16 || Runs.Sum(r=>(long)r.Response.Json.Length)>2000000L && Runs.Count>1)
                Runs.RemoveAt(Runs.Count-1);
        }
        internal void Recall(RunItem item)
        {
            if(!Runs.Contains(item)) throw new ArgumentException("记录已失效。");
            Remember(); Restore(item); Run(Request);
        }
        internal string ValueFor(string col)
        {
            string v;return Values.TryGetValue(col,out v)?v:"";
        }
    }
}
