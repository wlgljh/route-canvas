using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RouteCanvas
{
    internal static partial class Probe
    {
        private static void TestRoutes()
        {
            using (var db=Store.Sample())
            {
                var t=db.Describe(Store.SampleTable);
                var r=Route.Default(t,true);
                var bag=new Dictionary<string,string> { {"sku","B-204"}, {"depot","SHA"} };
                string s=r.MakeTarget(bag);
                Check(s=="/stock?sku=B-204&site=SHA","construct path with aliases");
                var ok=Result.Run(db,t,r,s);
                Check(ok.Status==200 && ok.Matched==1 && ok.Records[0].Count==3 && (long)ok.Records[0]["available"]==128L, "successful response");
                Check(!ok.Sql.Contains("B-204") && ok.Sql.Contains("\"sku\" = ?"),"SQL has placeholders");
                string script=Exporter.Python(r,t,true);
                Check(script.Contains("class PartStock:") && script.Contains("def find_stock(_db, sku, site):"),"named exported method");
                File.WriteAllText("out/parts.py",script,Exporter.Utf8);
                var saved=Route.Unpack(File.ReadAllBytes("examples/stock.route.json"));
                Check(Exporter.Python(saved,t,true)==script,"v1 stock plan still exports the same route");
                Check(Exporter.Command(r,t,true)=="python route_find_stock.py --request \""+s+"\"","copy the demo command");
                var sampleCall=Exporter.Call(r,t,true);
                Check(sampleCall.Contains("import route_find_stock as route") &&
                      sampleCall.Contains("route.PartStock.find_stock(db, sku=\"B-204\", site=\"SHA\")") &&
                      script.Contains(sampleCall),"real call in source preview");
                foreach (string modelName in new[]{"zip","any","ValueError","dispatch","open_snapshot","model"})
                {
                    var variant=Route.Unpack(saved.Pack(t));
                    variant.Model=modelName;
                    variant.Inputs[0].Key="db";
                    variant.Inputs[1].Key="route";
                    var body=Exporter.Python(variant,t,true);
                    File.WriteAllText("out/alias_"+modelName+".py",body,Exporter.Utf8);
                    Check(body.Contains("db=\"B-204\", route=\"SHA\""),"example preserves renamed keys for "+modelName);
                }
                var deps=db.Describe("depots");
                var city=Route.Default(deps,true);
                city.Inputs.Add(new Wire("city","city","="));
                city.Model="Office";
                city.Method="locate";
                Check(Exporter.Command(city,deps,true).Contains("code=SHA&city=%E4%B8%8A%E6%B5%B7"),"UTF-8 sample parameters");
                File.WriteAllText("out/city.py",Exporter.Python(city,deps,true),Exporter.Utf8);
                var longPlan=Route.Unpack(saved.Pack(t));
                longPlan.Model=new string('M',48);
                longPlan.Method=new string('m',48);
                foreach (string col in new[]{"part_name","available","reserved","unit_price","updated_on"})
                    longPlan.Inputs.Add(new Wire(col,col,"="));
                File.WriteAllText("out/long_call.py",Exporter.Python(longPlan,t,true),Exporter.Utf8);
                string privateScript=Exporter.Python(r,t,false);
                Check(!privateScript.Contains("B-204") && !privateScript.Contains("SHA") && !privateScript.Contains("微型继电器"),"no snapshot values in export");
                Check(privateScript.Contains("route.open_snapshot(\"snapshot.sqlite\")") &&
                      privateScript.Contains("sku=\"VALUE\", site=\"VALUE\"") &&
                      privateScript.Contains("--db snapshot.sqlite"),"offline example has only placeholders");
                File.WriteAllText("out/private.py",privateScript,Exporter.Utf8);
                Check(!ok.Json.Contains("price") && !ok.Json.Contains("B-204"), "only enabled fields");
                Check(Result.Run(db,t,r,"/stock?site=SZX&sku=B-204").Json.Contains("42"),"order independent parameters");
                Check(Result.Run(db,t,r,"/stock?site=SHA&sku=7").Status==404,"text code distinct");
                Check(Result.Run(db,t,r,"/stock?site=SHA&sku=007").Status==200,"preserve leading zeros");
                Check(Result.Run(db,t,r,"/stock?site=SHA&sku=' OR 1=1 --").Status==404,"quoted data stays data");
                foreach(string bad in new[] {"/invalid",s+"&site=X",s+"&missing=1","/stock?sku=1","",null,
                    "https://host.invalid"+s,s+"#x",s+"%c0%af",s+"%20%00",s+"%9",s+"%zz",s+"%FF",s+"\n",s+"&",s+new string('z',512)})
                {
                    Check(Result.Run(db,t,r,bad).Status==400,"invalid request");
                }
                bag["sku"]="中+%?&🚦 x";
                Check(r.Parse(r.MakeTarget(bag))[0]==bag["sku"],"utf8 query round trip");
                Check(r.Parse("/stock?sku=AB+C%2B&site=")[0]=="AB C+","space and plus");
                var json = Encoding.UTF8.GetString(r.Pack(t));
                File.WriteAllBytes("out/stock.route.json",r.Pack(t));
                Check(!json.Contains("B-204") && !json.Contains("SHA") && !json.Contains("128"),"plan excludes data");
                Route clone=Route.Unpack(Encoding.UTF8.GetBytes(json));
                Check(clone.Sql(t)==r.Sql(t),"round trip plan");
                clone.Inputs.RemoveAt(1);
                string one="/stock?sku=B-204";
                var conflict=Result.Run(db,t,clone,one);
                Check(conflict.Status==409 && conflict.Matched==2 && conflict.Records.Count==0 && !conflict.Json.Contains("128"),"ambiguity without leaking a row");
                clone.Many=true;
                File.WriteAllText("out/many.py",Exporter.Python(clone,t,true),Exporter.Utf8);
                var list=Result.Run(db,t,clone,one);
                Check(list.Status==200 && list.Records.Count==2 && !list.More, "many");
                Check(Result.Run(db,t,clone,"/stock?sku=unknown").Json.Contains("[]"),"empty list");
                clone.Inputs[0]=new Wire("available","min",">=");
                Check(Result.Run(db,t,clone,"/stock?min=128").Records.Count==3,"filter by threshold");
                clone.Inputs[0].Op="= 1 OR 1=1 --";
                Fails(()=>clone.Sql(t),"operator allowlist");
                clone.Inputs[0].Op="=";
                clone.Inputs[0].Column="not found";
                Fails(()=>clone.Pack(t),"stale schema");
                clone.Inputs[0].Column="available";
                clone.Outputs[0].Key=clone.Outputs[1].Key.ToUpperInvariant();
                Fails(()=>clone.Sql(t),"case collision");
                clone.Outputs[0].Key="first";
                foreach(string bad in new[]{"",".","0name","else","class","__class__","os.path","x(a)","A\n","x;pass",new string('v',49)})
                {
                    clone.Method=bad;Fails(()=>clone.Validate(t),"unsafe method");
                }
                clone.Method="lookup_part";
                clone.Layout=new List<PointSpec>{new PointSpec()};
                Fails(()=>clone.Pack(t),"layout count");
                clone.Layout=Enumerable.Range(0,4).Select(n=>new PointSpec {X=n/4.0,Y=.4,Folded=n==3}).ToList();
                Check(Route.Unpack(clone.Pack(t)).Layout.Last().Folded,"layout round trip");
                clone.Layout[0].X=double.NaN;
                Fails(()=>clone.Pack(t),"NaN layout");
                foreach (string invalid in new[] {"{}","null","[]","{",new string(' ',65536)})
                    Fails(()=>Route.Unpack(Encoding.UTF8.GetBytes(invalid)),"bad plan file");
                Check(Route.Alias("789 X",r.Inputs)=="col_789_X" && Route.Alias("Sku",r.Inputs)=="Sku_2","alias suggestions");
                string[] values={"<x>","你好","{\"k\": [ ] }","spaces  \t \r\n","x\\\"y","😀","1:2,}"};
                var serializer=new JavaScriptSerializer();
                var formatted=Result.Pretty(serializer.Serialize(values));
                Check(serializer.Deserialize<string[]>(formatted).SequenceEqual(values),"JSON formatting lossless");
                foreach(var op in Route.Operators)
                {
                    var route=new Route { TableName=t.Name,Path="/q",Model="Item",Method="read_row",Many=true };
                    route.Inputs.Add(new Wire("available","n",op));
                    route.Outputs.Add(new Wire("sku","code",null));
                    route.Outputs.Add(new Wire("available","n",null));
                    for(int val=0;val<=160;val+=10)
                    {
                        int number=val;
                        int expected=Store.StockRows.Count(x=>{
                            int qty=Int32.Parse(x[3]);
                            return op=="="?qty==number:op=="!="?qty!=number:op==">"?qty>number:op=="<"?qty<number:op==">="?qty>=number:qty<=number;
                        });
                        Check(Result.Run(db,t,route,"/q?n="+val).Records.Count==expected,"numeric comparison "+op);
                    }
                }
                Console.WriteLine("GET "+s+" => "+ok.Status+" "+ok.Json.Replace("\n"," ").Trim());
                Console.WriteLine("Ambiguous => "+conflict.Status+"  list => "+list.Records.Count+" rows");
            }
        }
    }
}
