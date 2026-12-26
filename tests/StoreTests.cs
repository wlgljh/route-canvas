using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace RouteCanvas
{
    internal static partial class Probe
    {
        private static void Fails(Action action,string reason)
        {
            try { action(); }
            catch (Exception e)
            {
                if (e is ArgumentException || e is IOException || e is InvalidDataException)
                { Check(true,reason); return; }
                throw;
            }
            throw new Exception("No rejection: "+reason);
        }
        private static void BuildFixture(string path)
        {
            IntPtr raw;
            if (Sqlite.sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out raw,6,IntPtr.Zero)!=0)
                throw new Exception("fixture create");
            try
            {
                foreach (string sql in new[] {
                    "CREATE TABLE \"货架 #1\"(id TEXT PRIMARY KEY, \"宽\"\"度\" REAL, n INTEGER, data BLOB, comment TEXT)",
                    "INSERT INTO \"货架 #1\" VALUES ('007', 1.5, 93, x'00FF', NULL)",
                    "INSERT INTO \"货架 #1\" VALUES ('1', 2.5, 97, x'', '汉字🚦')",
                    "CREATE VIEW not_a_table AS SELECT id FROM \"货架 #1\""
                })
                {
                    IntPtr stmt;
                    int rc=Sqlite.sqlite3_prepare_v2(raw,Encoding.UTF8.GetBytes(sql+"\0"),-1,out stmt,IntPtr.Zero);
                    try
                    {
                        if(rc!=0 || Sqlite.sqlite3_step(stmt)!=101) throw new Exception("fixture SQL");
                    }
                    finally { if(stmt!=IntPtr.Zero) Sqlite.sqlite3_finalize(stmt); }
                }
            }
            finally { Sqlite.sqlite3_close_v2(raw); }
        }
        private static void TestStore()
        {
            using (var db=Store.Sample())
            {
                Console.WriteLine("Windows SQLite "+db.Version);
                Check(db.ReadOnly && db.IsSample,"sample finalized read-only");
                Check(db.Names.SequenceEqual(new[]{"parts_stock","depots"}),"schema names");
                var tab=db.Describe(db.Names[0]);
                Check(tab.Fields.Count==7 && tab.Fields[1].Primary,"table info");
                var rows=db.Preview(tab,10);
                Check(rows.Count==6 && (string)rows[0][2]=="微型继电器","preview");
                Check(db.Query("SELECT sku FROM parts_stock WHERE sku=?","0' OR '1'='1").Count==0,"binding");
                Fails(()=>db.Query("DELETE FROM parts_stock"),"no deletes");
                Fails(()=>db.Query("CREATE TABLE extra (x)"),"no create");
                Fails(()=>db.Query("PRAGMA query_only=OFF"),"no pragma changes");
                Fails(()=>db.Query("ATTACH ':memory:' AS extra"),"no attach");
                Fails(()=>db.Describe("depots; DROP TABLE depots"),"known table");
                Fails(()=>db.Query("SELECT ?"),"missing binding");
                Check(db.Preview(tab,20).Count==6,"no changes");
            }
            string file=Path.Combine(Path.GetFullPath("out"),"双 份 #50% & "+Guid.NewGuid().ToString("N")+".db");
            try
            {
                BuildFixture(file);
                byte[] before=File.ReadAllBytes(file);
                using (var db=Store.OpenSnapshot(file))
                {
                    Check(!db.IsSample && db.ReadOnly, "read-only physical snapshot");
                    Check(db.Names.Count==1 && db.Names[0]=="货架 #1", "only physical tables");
                    var rows=db.Preview(db.Describe(db.Names[0]),5);
                    var t=db.Describe(db.Names[0]);
                    var spec=Route.Default(t,false);
                    spec.Model="dispatch";
                    spec.Method="find__id";
                    spec.Outputs.Add(new Wire("宽\"度","width",null));
                    spec.Outputs.Add(new Wire("data","bytes_value",null));
                    spec.Outputs.Add(new Wire("comment","note",null));
                    File.WriteAllText("out/quote.py",Exporter.Python(spec,t,false),Exporter.Utf8);
                    Check(rows.Count==2 && (string)rows[0][0]=="007" && (double)rows[0][1]==1.5 && (long)rows[0][2]==93, "type preservation");
                    Check((string)rows[0][3]=="base64:AP8=" && rows[0][4]==null,"bytes and null");
                    Check((string)rows[1][3]=="base64:" && (string)rows[1][4]=="汉字🚦", "utf8");
                    Fails(()=>db.Query("UPDATE \"货架 #1\" SET id='bad'"),"no file write");
                }
                Check(before.SequenceEqual(File.ReadAllBytes(file)),"byte exact snapshot");
                File.WriteAllText(file+"-wal","x");
                Fails(()=>Store.OpenSnapshot(file),"WAL refusal");
                File.Delete(file+"-wal");
                File.WriteAllBytes(file,new byte[256]);
                Fails(()=>Store.OpenSnapshot(file),"invalid header");
                Fails(()=>Store.OpenSnapshot("relative.db"),"no relative");
                Fails(()=>Store.OpenSnapshot(@"\\host\test.db"),"no UNC");
            }
            finally
            {
                if (File.Exists(file)) File.Delete(file);
                if (File.Exists(file+"-wal")) File.Delete(file+"-wal");
            }
        }
    }
}
