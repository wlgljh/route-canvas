using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace RouteCanvas
{
    internal static class Exporter
    {
        internal static readonly Encoding Utf8 = new UTF8Encoding(false,true);
        internal static string FileName(Route r) { return "route_"+r.Method+".py"; }

        // Never read a live parameter, filename or database row to build an example.
        private static Dictionary<string,string> ExampleValues(Route r, Table t, bool sample)
        {
            r.Validate(t);
            if (!sample) return r.Inputs.ToDictionary(w=>w.Column,w=>"VALUE");
            string[] row;
            if (t.Name==Store.SampleTable) row=Store.StockRows[0];
            else if (t.Name=="depots") row=Store.DepotRows[0];
            else throw new ArgumentException("该表不属于内置样例。");
            return r.Inputs.ToDictionary(w=>w.Column,w=>row[t.Fields.FindIndex(f=>f.Name==w.Column)]);
        }

        internal static string Command(Route r,Table t,bool sample)
        {
            string target=r.MakeTarget(ExampleValues(r,t,sample));
            return "python "+FileName(r)+(sample?"":" --db snapshot.sqlite")+" --request \""+target+"\"";
        }

        internal static string Call(Route r,Table t,bool sample)
        {
            var values=ExampleValues(r,t,sample);
            var json=new JavaScriptSerializer();
            string model=r.Model=="dispatch" || r.Model=="open_snapshot" ? "model" : r.Model;
            var args=r.Inputs.Select(w=>w.Key+"="+json.Serialize(values[w.Column])).ToArray();
            string start="    status, body = route."+model+"."+r.Method+"(db, ";
            string call=start+String.Join(", ",args)+")";
            if (call.Length>88)
                call=start.TrimEnd(' ', ',')+",\n        "+String.Join(",\n        ",args)+",\n    )";
            return "import "+Path.GetFileNameWithoutExtension(FileName(r))+" as route\n\n"+
                "with route.open_snapshot("+(sample?"":"\"snapshot.sqlite\"")+") as db:\n"+
                call+"\n    print(status, body)";
        }

        internal static string Python(Route r, Table table, bool sample)
        {
            r.Validate(table);
            var js=new JavaScriptSerializer();
            bool stock=table.Name==Store.SampleTable;
            if (sample && !(stock || table.Name=="depots")) throw new ArgumentException("该表不属于内置样例。");
            var format=new Dictionary<string,string> {
                {"CALL",Call(r,table,sample)}, {"COMMAND",Command(r,table,sample)},
                {"MODEL",r.Model},{"METHOD",r.Method},{"ARGS",String.Join(", ",r.Inputs.Select(w=>w.Key))},
                {"TABLE",js.Serialize(r.TableName)}, {"MANY",r.Many ? "True" : "False"},
                {"SQL",js.Serialize(r.Sql(table))}, {"PATH",js.Serialize(r.Path)},
                {"PARAMS",js.Serialize(r.Inputs.Select(w=>w.Key))},
                {"FIELDS",js.Serialize(r.Outputs.Select(w=>w.Key))},
                {"DEMO",sample ? "True" : "False"},
                {"SCHEMA",sample ? js.Serialize(stock ? Store.CreateStock : Store.CreateDepot) : "None"},
                {"FIXTURES",sample ? js.Serialize(stock ? Store.StockRows : Store.DepotRows) : "None"}
            };
            string template;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("RouteCanvas.adapter.py"))
            using(var sr=new StreamReader(stream,Utf8)) template=sr.ReadToEnd();
            return Regex.Replace(template,@"@@([A-Z]+)@@",m=>format[m.Groups[1].Value]);
        }
    }
}
