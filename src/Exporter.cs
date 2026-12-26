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
        internal static string Python(Route r, Table table, bool sample)
        {
            r.Validate(table);
            var js=new JavaScriptSerializer();
            bool stock=table.Name==Store.SampleTable;
            if (sample && !(stock || table.Name=="depots")) throw new ArgumentException("该表不属于内置样例。");
            var format=new Dictionary<string,string> {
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
