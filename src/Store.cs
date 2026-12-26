using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace RouteCanvas
{
    internal sealed class Field
    {
        public string Name;
        public string Type;
        public bool Primary;
    }

    internal sealed class Table
    {
        public string Name;
        public List<Field> Fields = new List<Field>();
    }

    // Use the Windows SQLite ABI directly so the portable build needs no package feed.
    internal static class Sqlite
    {
        private const string Dll = "winsqlite3.dll";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Progress(IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Permit(IntPtr state, int action, IntPtr a, IntPtr b, IntPtr db, IntPtr trigger);

        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern IntPtr sqlite3_libversion();
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr stmt, IntPtr tail);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] value, int bytes, IntPtr lifetime);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_bind_parameter_count(IntPtr stmt);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern IntPtr sqlite3_column_text(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_column_bytes(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_column_type(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern long sqlite3_column_int64(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern double sqlite3_column_double(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern IntPtr sqlite3_column_blob(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_db_readonly(IntPtr db, byte[] name);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_limit(IntPtr db, int which, int max);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern int sqlite3_set_authorizer(IntPtr db, Permit callback, IntPtr state);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
        internal static extern void sqlite3_progress_handler(IntPtr db, int n, Progress callback, IntPtr state);
    }

    internal sealed class Store : IDisposable
    {
        internal const string SampleTable = "parts_stock";
        internal const string CreateStock = "CREATE TABLE parts_stock (sku TEXT NOT NULL, depot TEXT NOT NULL, part_name TEXT NOT NULL, available INTEGER NOT NULL, reserved INTEGER NOT NULL, unit_price REAL, updated_on TEXT, PRIMARY KEY (sku, depot))";
        internal const string CreateDepot = "CREATE TABLE depots (code TEXT PRIMARY KEY, city TEXT, zone TEXT, enabled INTEGER)";
        internal static readonly string[][] StockRows = {
            new[] {"B-204", "SHA", "微型继电器", "128", "24", "8.6", "2026-11-08"},
            new[] {"B-204", "SZX", "微型继电器", "42", "0", "8.6", "2026-11-09"},
            new[] {"A-017", "SHA", "光纤接头", "760", "65", "5.25", "2026-11-09"},
            new[] {"K-319", "SZX", "碳膜电阻", "0", "0", "0.27", "2026-11-09"},
            new[] {"A-017", "CTU", "光纤接头", "158", "35", "5.25", "2026-11-08"},
            new[] {"007", "SHA", "散热片", "19", "2", "3.5", "2026-11-10"}
        };
        internal static readonly string[][] DepotRows = {
            new[] {"SHA","上海","华东","1"}, new[] {"SZX","深圳","华南","1"},
            new[] {"CTU","成都","西南","1"}, new[] {"WUH","武汉","华中","0"}
        };
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
        private readonly Sqlite.Permit authorizer;
        private readonly Sqlite.Progress progress;
        private readonly Stopwatch timer = new Stopwatch();
        private int ticks;
        private IntPtr db;
        private bool locked;
        public string Caption { get; private set; }
        public bool IsSample { get; private set; }
        public bool ReadOnly { get { return locked && (IsSample || Sqlite.sqlite3_db_readonly(db, Bytes("main"))==1); } }
        public string Version { get { return Marshal.PtrToStringAnsi(Sqlite.sqlite3_libversion()); } }
        public List<string> Names { get; private set; }

        private static byte[] Bytes(string s)
        {
            if (s == null || s.IndexOf('\0') >= 0) throw new ArgumentException("输入包含无效字符。");
            return Utf8.GetBytes(s+"\0");
        }
        private static int Allow(IntPtr state, int action, IntPtr a, IntPtr b, IntPtr name, IntPtr trigger)
        {
            // SQLITE_READ, SQLITE_SELECT, or a single metadata pragma.
            if (action==20 || action==21) return 0;
            if (action==19 && String.Equals(Marshal.PtrToStringAnsi(a), "table_info",StringComparison.OrdinalIgnoreCase)) return 0;
            return 1;
        }
        private int Stop(IntPtr arg)
        {
            return ++ticks > 3000 || timer.ElapsedMilliseconds > 650 ? 1 : 0;
        }
        private static string FileUri(string filename)
        {
            if (String.IsNullOrWhiteSpace(filename) || !Regex.IsMatch(filename, @"^[a-zA-Z]:[\\/]") ||
                filename.Substring(2).Contains(":") || filename.IndexOf('\0') >= 0)
                throw new IOException("请选择本机磁盘上的 SQLite 副本。");
            string path=Path.GetFullPath(filename);
            DriveInfo disk=new DriveInfo(Path.GetPathRoot(path));
            if (disk.DriveType != DriveType.Fixed && disk.DriveType != DriveType.Removable)
                throw new IOException("只支持本机磁盘。请先复制一份已关闭的数据库。");
            FileInfo file = new FileInfo(path);
            if (!file.Exists || file.Length<100 || file.Length>1024L*1024*1024) throw new IOException("请选择 1 GB 以内的 SQLite 数据库副本。");
            foreach (string ext in new[] {"-wal","-shm","-journal"})
                if (File.Exists(path+ext)) throw new IOException("旁边存在日志文件。请在原应用中导出一致的独立副本。");
            using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                byte[] header=new byte[16];
                if (stream.Read(header,0,16)!=16 || Encoding.ASCII.GetString(header)!="SQLite format 3\0")
                    throw new IOException("未识别为普通 SQLite 3 文件。请先解密或导出。");
            }
            string escaped=String.Join("/",path.Substring(3).Split('\\').Select(Uri.EscapeDataString));
            return "file:///"+path.Substring(0,2)+"/"+escaped+"?mode=ro&immutable=1";
        }
        public static Store Sample() { return new Store(null); }
        public static Store OpenSnapshot(string file)
        {
            if (String.IsNullOrEmpty(file)) throw new IOException("请选择数据库文件。");
            return new Store(file);
        }
        private Store(string path)
        {
            progress = Stop;
            authorizer= Allow;
            IsSample = path==null;
            Caption=IsSample ? "样例 · 零件库存" : Path.GetFileName(path);
            string file=IsSample ? ":memory:" : FileUri(path);
            try
            {
                int rc = Sqlite.sqlite3_open_v2(Bytes(file),out db,IsSample ? 6 : 0x41,IntPtr.Zero);
                if (rc!=0 || db==IntPtr.Zero) throw new IOException("SQLite 无法读取此文件。");
                if (!IsSample && Sqlite.sqlite3_db_readonly(db,Bytes("main"))!=1) throw new IOException("无法确认数据库只读模式。");
                Sqlite.sqlite3_busy_timeout(db,100);
                Sqlite.sqlite3_limit(db,0,1024*1024);
                Sqlite.sqlite3_limit(db,1,100000);
                Sqlite.sqlite3_limit(db,2,512);
                Sqlite.sqlite3_limit(db,3,64);
                Sqlite.sqlite3_limit(db,7,0);
                Sqlite.sqlite3_limit(db,9,64);
                Sqlite.sqlite3_progress_handler(db,2000,progress,IntPtr.Zero);
                Query("PRAGMA trusted_schema=OFF");
                Query("PRAGMA temp_store=MEMORY");
                Query("PRAGMA cell_size_check=ON");
                if (IsSample)
                {
                    Query(CreateStock);
                    Query(CreateDepot);
                    foreach (string[] row in StockRows) Query("INSERT INTO parts_stock VALUES (?,?,?,?,?,?,?)",row);
                    foreach (string[] row in DepotRows) Query("INSERT INTO depots VALUES (?,?,?,?)",row);
                }
                Query("PRAGMA query_only=ON");
                if (Sqlite.sqlite3_set_authorizer(db,authorizer,IntPtr.Zero)!=0)
                    throw new IOException("无法设定 SQLite 的查询权限。");
                locked=true;
                Names = new List<string>();
                var rows = Query("SELECT name, sql FROM sqlite_master WHERE type = 'table' ORDER BY name LIMIT 513");
                if (rows.Count>512) throw new IOException("数据库中表过多，请导出需要的表再打开。");
                foreach (object[] record in rows)
                {
                    string name=record[0] as string;
                    if (GoodName(name) && !name.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase) &&
                        Regex.IsMatch((record[1] as string) ?? "",@"^\s*CREATE\s+TABLE\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                        Names.Add(name);
                }
                if (Names.Count==0) throw new IOException("没有可用的普通数据表。视图和虚拟表不会载入。");
                if (IsSample) { Names.Remove(SampleTable); Names.Insert(0,SampleTable); }
            }
            catch { Dispose(); throw; }
        }
        private static bool GoodName(string s)
        {
            return !String.IsNullOrWhiteSpace(s) && s.Length<=128 && !s.Any(c=>char.IsControl(c));
        }
        internal static string Quote(string s)
        {
            if (!GoodName(s)) throw new ArgumentException("字段名无效。");
            return "\"" + s.Replace("\"","\"\"") + "\"";
        }
        public Table Describe(string table)
        {
            if (!Names.Contains(table)) throw new ArgumentException("没有找到选中的表。");
            Table t=new Table {Name=table};
            foreach (object[] record in Query("PRAGMA table_info("+Quote(table)+")"))
            {
                string name = record[1] as string;
                string type = (record[2] as string ?? "").ToUpperInvariant();
                if (!GoodName(name)) continue;
                if (type.Length>28) type=type.Substring(0,28);
                t.Fields.Add(new Field {Name=name, Type=type.Length==0 ? "ANY" : type, Primary=(long)record[5]>0});
            }
            if (t.Fields.Count==0) throw new IOException("表内没有可用的普通字段。");
            return t;
        }
        public List<object[]> Preview(Table table, int rowCount)
        {
            string[] fields=table.Fields.Take(32).Select(f=>Quote(f.Name)).ToArray();
            int n=Math.Max(1,Math.Min(20,rowCount));
            return Query("SELECT "+String.Join(", ",fields)+" FROM "+Quote(table.Name)+" LIMIT "+n.ToString(CultureInfo.InvariantCulture));
        }
        private static byte[] Copy(IntPtr p,int size)
        {
            if (size>65536 || size<0) throw new IOException("单个值超过 64 KiB，请取消勾选该字段。");
            byte[] data=new byte[size];
            if (size>0)
            {
                if (p==IntPtr.Zero) throw new IOException("无法读取字段值。");
                Marshal.Copy(p,data,0,size);
            }
            return data;
        }
        private static object Read(IntPtr s,int i, ref long used)
        {
            used+=16;
            switch (Sqlite.sqlite3_column_type(s,i))
            {
                case 1:return Sqlite.sqlite3_column_int64(s,i);
                case 2:
                    double x=Sqlite.sqlite3_column_double(s,i);
                    if (double.IsNaN(x) || double.IsInfinity(x)) throw new IOException("字段包含无穷数，JSON 无法表示。");
                    return x;
                case 3:
                    IntPtr text=Sqlite.sqlite3_column_text(s,i);
                    int size=Sqlite.sqlite3_column_bytes(s,i);
                    used+=size;
                    return Utf8.GetString(Copy(text,size));
                case 4:
                    IntPtr blob=Sqlite.sqlite3_column_blob(s,i);
                    int len=Sqlite.sqlite3_column_bytes(s,i);
                    used+=len*2L;
                    return "base64:"+Convert.ToBase64String(Copy(blob,len));
                default: return null;
            }
        }
        private static IOException Problem(int rc)
        {
            switch (rc&255)
            {
                case 5: case 6:return new IOException("数据源正忙，请使用离线副本。");
                case 9:return new IOException("查询已停止。请减少数据量或为过滤字段建立索引。");
                case 11: case 26:return new IOException("数据库格式不可读或文件损坏。");
                case 18:return new IOException("表结构或数据行超过了工作台的读取上限。");
                case 23:return new IOException("只允许读取普通表和列定义。");
                default:return new IOException("SQLite 查询未完成，错误码 "+rc+"。请核对数据表与字段。");
            }
        }
        internal List<object[]> Query(string sql, params string[] values)
        {
            if (db==IntPtr.Zero) throw new ObjectDisposedException("SQLite");
            IntPtr stmt=IntPtr.Zero;
            ticks=0;
            timer.Restart();
            List<object[]> rows=new List<object[]>();
            long used=0;
            try
            {
                int rc=Sqlite.sqlite3_prepare_v2(db,Bytes(sql),-1,out stmt, IntPtr.Zero);
                if (rc!=0 || stmt==IntPtr.Zero) throw Problem(rc);
                if (Sqlite.sqlite3_bind_parameter_count(stmt)!=values.Length) throw new ArgumentException("参数数量不匹配。");
                for(int i=0;i<values.Length;i++)
                {
                    byte[] bytes=Bytes(values[i]);
                    rc=Sqlite.sqlite3_bind_text(stmt,i+1,bytes,bytes.Length-1,new IntPtr(-1));
                    if(rc!=0) throw Problem(rc);
                }
                int columns=Sqlite.sqlite3_column_count(stmt);
                while ((rc=Sqlite.sqlite3_step(stmt))==100)
                {
                    if (rows.Count>=600) throw new IOException("结果行数过多。");
                    object[] record=new object[columns];
                    for (int i=0;i<columns;i++)
                    {
                        record[i]=Read(stmt,i,ref used);
                        if (used>2*1024*1024) throw new IOException("返回内容超过 2 MiB。请减少输出字段。");
                    }
                    rows.Add(record);
                }
                if (rc!=101) throw Problem(rc);
                return rows;
            }
            finally
            {
                if (stmt!=IntPtr.Zero) Sqlite.sqlite3_finalize(stmt);
                timer.Stop();
            }
        }
        public void Dispose()
        {
            if (db!=IntPtr.Zero) { Sqlite.sqlite3_close_v2(db); db=IntPtr.Zero; }
            GC.KeepAlive(progress);
            GC.KeepAlive(authorizer);
            locked=false;
        }
    }
}
