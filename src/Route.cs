using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace RouteCanvas
{
    [DataContract]
    public sealed class Wire
    {
        [DataMember(Name="column",Order=0,IsRequired=true)] public string Column;
        [DataMember(Name="key",Order=1,IsRequired=true)] public string Key;
        [DataMember(Name="operator",Order=2,EmitDefaultValue=false)] public string Op;
        internal Wire() {}
        internal Wire(string field,string key,string op) {Column=field;Key=key;Op=op;}
    }
    [DataContract]
    public sealed class PointSpec
    {
        [DataMember(Name="x",Order=0)] public double X;
        [DataMember(Name="y",Order=1)] public double Y;
        [DataMember(Name="folded",Order=2)] public bool Folded;
    }
    [DataContract]
    public sealed class Route
    {
        [DataMember(Name="format",Order=0,IsRequired=true)] public string Format = "route-canvas/1";
        [DataMember(Name="table",Order=1,IsRequired=true)] public string TableName;
        [DataMember(Name="class",Order=2,IsRequired=true)] public string Model;
        [DataMember(Name="method",Order=3,IsRequired=true)] public string Method;
        [DataMember(Name="path",Order=4,IsRequired=true)] public string Path;
        [DataMember(Name="many",Order=5,IsRequired=true)] public bool Many;
        [DataMember(Name="inputs",Order=6,IsRequired=true)] public List<Wire> Inputs = new List<Wire>();
        [DataMember(Name="outputs",Order=7,IsRequired=true)] public List<Wire> Outputs = new List<Wire>();
        [DataMember(Name="layout",Order=8,EmitDefaultValue=false)] public List<PointSpec> Layout;

        internal static readonly string[] Operators = { "=", ">=", "<=", ">", "<", "!=" };
        private static readonly Regex KeyRule=new Regex(@"^[A-Za-z][A-Za-z0-9_]{0,47}\z", RegexOptions.CultureInvariant);
        private static readonly Regex PathRule=new Regex(@"^/[A-Za-z0-9_-]+(?:/[A-Za-z0-9_-]+)*\z",RegexOptions.CultureInvariant);
        private static readonly HashSet<string> Reserved = new HashSet<string>(
            ("False None True and as assert async await break class continue def del elif else except finally for from global if import in is lambda nonlocal not or pass raise return try while with yield self cls match case " +
             "object int float str list dict set tuple bool bytes type len range property classmethod staticmethod super format help eval exec print open globals locals getattr setattr" ).Split(' '),StringComparer.Ordinal);
        internal static bool GoodKey(string s)
        {
            return s!=null && KeyRule.IsMatch(s) && !Reserved.Contains(s);
        }
        internal static string Alias(string name,IEnumerable<Wire> existing)
        {
            string b=Regex.Replace(name??"","[^A-Za-z0-9_]+","_").Trim('_');
            if (b.Length>42) b=b.Substring(0,42);
            if (b.Length==0) b="field";
            if (!GoodKey(b)) b="col_"+b;
            string next=b;
            int n=2;
            while(existing.Any(w=>String.Equals(w.Key,next,StringComparison.OrdinalIgnoreCase))) next=b+"_"+(n++);
            return next;
        }
        internal void Validate(Table t)
        {
            if (Format!="route-canvas/1") throw new ArgumentException("方案版本不支持。");
            if (t==null || t.Name!=TableName) throw new ArgumentException("请先选择与方案相同的数据表。");
            if (!GoodKey(Model) || !GoodKey(Method) || Model==Method) throw new ArgumentException("类名与方法名要不同。以英文字母开头，最多 48 位，避开 Python 保留字。");
            if (String.IsNullOrWhiteSpace(Path) || Path.Length>100 || !PathRule.IsMatch(Path)) throw new ArgumentException("路径示例 /v1/parts。只接受英文字母、数字、短横线、下划线和分段斜杠。");
            CheckWires(t,Inputs,true);
            CheckWires(t,Outputs,false);
            if (Layout!=null)
            {
                if (Layout.Count!=4 || Layout.Any(p=>p==null || !(p.X>=0 && p.X<=1 && p.Y>=0 && p.Y<=1)))
                    throw new ArgumentException("面板位置超出范围。");
            }
        }
        private static void CheckWires(Table t,List<Wire> wires,bool input)
        {
            int bound=input ? 8 : 24;
            if (wires==null || wires.Count==0 || wires.Count>bound)
                throw new ArgumentException(input?"需要 1 至 8 个请求参数。":"需要 1 至 24 个返回字段。");
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var columns=new HashSet<string>(StringComparer.Ordinal);
            foreach (Wire w in wires)
            {
                if (w==null || !t.Fields.Any(f=>f.Name==w.Column)) throw new ArgumentException("方案引用了当前表中不存在的字段。");
                if (!columns.Add(w.Column)) throw new ArgumentException("同一栏内每个字段只能连一次。");
                if (!GoodKey(w.Key) || !keys.Add(w.Key))
                    throw new ArgumentException("参数名和返回名需要唯一，以英文字母开头，最多 48 位，避开 Python 保留字。");
                if (input ? !Operators.Contains(w.Op) : w.Op!=null) throw new ArgumentException("不支持的过滤运算符。");
            }
        }
        internal static Route Default(Table t,bool sample)
        {
            var r=new Route {TableName=t.Name,Model="Record",Method="find",Path="/lookup"};
            if (sample && t.Name==Store.SampleTable)
            {
                r.Model="PartStock"; r.Method="find_stock"; r.Path="/stock";
                r.Inputs.Add(new Wire("sku","sku","=")); r.Inputs.Add(new Wire("depot","site","="));
                r.Outputs.Add(new Wire("part_name","name",null));
                r.Outputs.Add(new Wire("available","available",null));
                r.Outputs.Add(new Wire("reserved","reserved",null));
            }
            else
            {
                var keys=t.Fields.Where(f=>f.Primary).Take(8).ToList();
                if (keys.Count==0) { keys.Add(t.Fields.First()); r.Many=true; }
                foreach (var f in keys) r.Inputs.Add(new Wire(f.Name,Alias(f.Name,r.Inputs),"="));
                foreach (var f in t.Fields.Where(f=>!f.Type.Contains("BLOB")).Take(sample?4:1))
                    r.Outputs.Add(new Wire(f.Name,Alias(f.Name,r.Outputs),null));
                if (r.Outputs.Count==0) r.Outputs.Add(new Wire(t.Fields[0].Name,Alias(t.Fields[0].Name,r.Outputs),null));
            }
            return r;
        }
        internal string Sql(Table table)
        {
            Validate(table);
            string fields=String.Join(", ",Outputs.Select(w=>"t."+Store.Quote(w.Column)+" AS "+Store.Quote(w.Key)));
            string filters=String.Join(" AND ",Inputs.Select(w=>"t."+Store.Quote(w.Column)+" "+w.Op+" ?"));
            return "SELECT "+fields+"\nFROM "+Store.Quote(TableName)+" AS t\nWHERE "+filters+"\nLIMIT "+(Many ? "51" : "2");
        }
        internal string Signature
        {
            get {return Model+"."+Method+"("+String.Join(", ",Inputs.Select(w=>w.Key))+")";}
        }
        internal string MakeTarget(IDictionary<string,string> values)
        {
            return Path+"?"+String.Join("&",Inputs.Select(delegate(Wire w) {
                string v;
                if (!values.TryGetValue(w.Column,out v) || v==null) v="";
                return Uri.EscapeDataString(w.Key??"")+"="+Uri.EscapeDataString(v);
            }));
        }
        private static string Decode(string text)
        {
            List<byte> data=new List<byte>();
            var enc=new UTF8Encoding(false,true);
            string s=text.Replace('+',' ');
            int cur=0;
            for (int i=0;i<s.Length;i++)
            {
                if (s[i]!='%') continue;
                if(i>cur) data.AddRange(enc.GetBytes(s.Substring(cur,i-cur)));
                byte num;
                if(i+2>=s.Length || !Byte.TryParse(s.Substring(i+1,2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out num))
                    throw new ArgumentException("百分号后需要两位十六进制数。");
                data.Add(num); i+=2; cur=i+1;
            }
            if(cur<s.Length) data.AddRange(enc.GetBytes(s.Substring(cur)));
            string val=enc.GetString(data.ToArray());
            if(val.Length>512 || val.Any(c=>char.IsControl(c))) throw new ArgumentException("参数值不能有控制符，最多 512 个 UTF-16 单元。");
            return val;
        }
        internal string[] Parse(string target)
        {
            if (String.IsNullOrEmpty(target) || target.Length>8192 || target.Contains("#") || target.Any(c=>char.IsControl(c)))
                throw new ArgumentException("请填写相对路径，最长 8192 字符，不含片段或控制符。");
            string[] req=target.Split(new[]{'?'},2);
            if (req[0]!=Path) throw new ArgumentException("当前方案匹配 "+Path+"。");
            if (req.Length!=2 || String.IsNullOrEmpty(req[1])) throw new ArgumentException("请填入请求参数。");
            var data=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string pair in req[1].Split('&'))
            {
                string[] bits=pair.Split(new[]{'='},2);
                if (bits.Length!=2) throw new ArgumentException("每个请求参数都需要等号。");
                string key=Decode(bits[0]);
                if (!Inputs.Any(w=>w.Key==key)) throw new ArgumentException("请求含未映射的参数，请从配置重新生成路径。");
                if (data.ContainsKey(key)) throw new ArgumentException("请求中重复提供了参数 "+key+"。");
                data.Add(key,Decode(bits[1]));
            }
            foreach (Wire w in Inputs) if (!data.ContainsKey(w.Key)) throw new ArgumentException("缺少参数 "+w.Key+"。");
            return Inputs.Select(w=>data[w.Key]).ToArray();
        }
        internal byte[] Pack(Table table)
        {
            Validate(table);
            using (var stream=new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Route)).WriteObject(stream,this);
                return stream.ToArray();
            }
        }
        internal static Route Unpack(byte[] bytes)
        {
            if(bytes==null || bytes.Length==0 || bytes.Length>64000) throw new InvalidDataException("请选择 64 KB 以内的方案文件。");
            try
            {
                using(var ms=new MemoryStream(bytes,false))
                using(var reader=System.Runtime.Serialization.Json.JsonReaderWriterFactory.CreateJsonReader(ms,
                    new System.Xml.XmlDictionaryReaderQuotas {MaxDepth=12,MaxStringContentLength=4096,MaxArrayLength=256,MaxBytesPerRead=4096,MaxNameTableCharCount=8192}))
                {
                    var ser=new DataContractJsonSerializer(typeof(Route),new DataContractJsonSerializerSettings{MaxItemsInObjectGraph=512});
                    Route r=(Route)ser.ReadObject(reader);
                    if (r==null || r.Format!="route-canvas/1" || String.IsNullOrEmpty(r.TableName)) throw new SerializationException();
                    return r;
                }
            }
            catch (Exception ex)
            {
                if (ex is OutOfMemoryException) throw;
                throw new InvalidDataException("无法解析方案，请选择由 Route Canvas 保存的 .route.json 文件。");
            }
        }
    }
    internal sealed class Result
    {
        internal int Status;
        internal bool More;
        internal string Detail;
        internal string Json;
        internal string Sql;
        internal double Millis;
        internal int Matched;
        internal List<Dictionary<string,object>> Records=new List<Dictionary<string,object>>();
        internal static Result Run(Store db,Table table,Route route,string target)
        {
            Stopwatch clock=Stopwatch.StartNew();
            var r=new Result();
            var js=new JavaScriptSerializer { MaxJsonLength=8*1024*1024 };
            try
            {
                r.Sql=route.Sql(table);
                string[] values=route.Parse(target);
                var rows=db.Query(r.Sql,values);
                r.Matched=rows.Count;
                if(!route.Many && rows.Count>1) r.Error(409,"存在多条记录。请补齐筛选条件或切换到列表返回。");
                else if(!route.Many && rows.Count==0) r.Error(404,"没有匹配的记录。");
                else
                {
                    r.Status=200;
                    r.More=route.Many && rows.Count>50;
                    foreach(object[] row in rows.Take(50))
                    {
                        var record=new Dictionary<string,object>();
                        for(int j=0;j<row.Length;j++) record[route.Outputs[j].Key]=row[j];
                        r.Records.Add(record);
                    }
                    r.Detail=r.More?"前 50 条":r.Records.Count.ToString(CultureInfo.InvariantCulture)+" 条";
                    if(route.Many) r.Json=Pretty(js.Serialize(new {items=r.Records,hasMore=r.More}));
                    else r.Json=Pretty(js.Serialize(r.Records[0]));
                }
            }
            catch(ArgumentException e) {r.Error(400,e.Message);}
            catch(IOException e) {r.Error(422,e.Message);}
            catch(InvalidOperationException) {r.Error(422,"输出内容过大，请减少字段。");}
            r.Millis=clock.Elapsed.TotalMilliseconds;
            return r;
        }
        private void Error(int status,string message)
        {
            Status=status;Detail=message;
            Records.Clear();
            Json=Pretty(new JavaScriptSerializer().Serialize(new {status=status,error=message}));
        }
        internal static string Pretty(string compact)
        {
            var text=new StringBuilder();
            int depth=0; bool quoted=false, escape=false;
            for(int i=0;i<compact.Length;i++)
            {
                char c=compact[i];
                if (quoted)
                {
                    text.Append(c);
                    if(escape) escape=false;
                    else if(c=='\\') escape=true;
                    else if(c=='"') quoted=false;
                }
                else if(c=='"') {quoted=true;text.Append(c);}
                else if(c=='[' || c=='{')
                {
                    text.Append(c);
                    if(i+1<compact.Length && (compact[i+1]==']' || compact[i+1]=='}')) text.Append(compact[++i]);
                    else text.Append('\n').Append(' ',2*(++depth));
                }
                else if(c==']'||c=='}') text.Append('\n').Append(' ',2*(--depth)).Append(c);
                else if(c==',') text.Append(",\n").Append(' ',2*depth);
                else if(c==':') text.Append(": ");
                else if(!char.IsWhiteSpace(c)) text.Append(c);
            }
            return text.ToString();
        }
    }
}
