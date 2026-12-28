"""Exercise the real generated files. No network connection leaves 127.0.0.1."""
from contextlib import closing
import ast
import importlib.util
import http.client
import json
import pathlib
import shlex
import sqlite3
import subprocess
import sys
import tempfile
import threading
import unittest
import urllib.parse

OUT = pathlib.Path(__file__).resolve().parents[1] / 'out'


def module(name):
    spec = importlib.util.spec_from_file_location(name, OUT / (name + '.py'))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


class AdapterTests(unittest.TestCase):
    def test_distributed_example_and_renamed_file(self):
        sample = OUT.parent/'examples'/'route_find_stock.py'
        self.assertEqual(sample.read_bytes(), (OUT/'parts.py').read_bytes())
        with tempfile.TemporaryDirectory() as tmp:
            folder = pathlib.Path(tmp)
            (folder/'warehouse.py').write_bytes(sample.read_bytes())
            code = ('from warehouse import PartStock, open_snapshot\n'
                    'with open_snapshot() as db:\n'
                    '    for code in ("007", "7"):\n'
                    '        status, body = PartStock.find_stock(db, sku=code, site="SHA")\n'
                    '        print(code, status, body.get("available", "-"))\n')
            child = subprocess.run([sys.executable, '-B', '-c', code], cwd=tmp,
                                   capture_output=True, check=True, timeout=10)
            self.assertEqual(child.stdout.splitlines(), [b'007 200 19', b'7 404 -'])

    def test_named_import_and_connection_lifetime(self):
        # Check actual 'from ... import' in an isolated process, not just getattr.
        code = ('from parts import PartStock, model, open_snapshot, dispatch\n'
                'assert model is PartStock\n'
                'with open_snapshot() as db:\n'
                '    print(PartStock.find_stock(db, "007", "SHA")[1]["available"])\n'
                '    print(dispatch(db,"/stock?site=SHA&sku=7")[0])\n')
        result = subprocess.run([sys.executable, '-B', '-c', code], cwd=OUT,
                                check=True, capture_output=True, timeout=10)
        self.assertEqual(result.stdout.splitlines(), [b'19', b'404'])
        m = module('parts')
        self.assertIn("PartStock", dir(m))
        self.assertFalse(hasattr(m, 'NoSuchClass'))
        for fail in (False, True):
            with self.subTest(fail=fail):
                try:
                    with m.open_snapshot() as db:
                        with self.assertRaises(sqlite3.Error):
                            db.execute("DELETE FROM parts_stock")
                        if fail:
                            raise LookupError('client exception')
                except LookupError:
                    self.assertTrue(fail)
                with self.assertRaises(sqlite3.ProgrammingError):
                    db.execute("SELECT 1")

    def test_missing_snapshot_never_substitutes_demo(self):
        m = module('parts')
        with self.assertRaises(ValueError), m.open_snapshot(''):
            self.fail('empty path was accepted')
        with self.assertRaises(ValueError), module('private').open_snapshot():
            self.fail('a real plan should require a snapshot')
        with tempfile.TemporaryDirectory() as tmp:
            absent = pathlib.Path(tmp) / 'missing.db'
            with self.assertRaises(FileNotFoundError), m.open_snapshot(absent):
                self.fail('a missing database was opened')
            self.assertFalse(absent.exists())
            result = subprocess.run([sys.executable, '-B', str(OUT/'parts.py'), '--db', '',
                                     '--request', '/stock?sku=B-204&site=SHA'],
                                    capture_output=True, timeout=10, cwd=tmp)
            self.assertEqual((result.returncode, result.stdout), (2, b''))

    def test_reuse_a_real_plan_and_close_the_file(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = pathlib.Path(tmp)
            script = OUT.parent/'examples'/'stock_walkthrough.py'
            subprocess.run([sys.executable, '-B', str(script), str(folder/'stock')],
                           check=True, capture_output=True, timeout=10)
            m = module('private')
            path = folder/'stock'/'after.sqlite'
            original = path.read_bytes()
            with m.open_snapshot(path) as db:
                self.assertEqual(m.PartStock.find_stock(db, sku='B-204', site='SHA'),
                                 (200, dict(name='微型继电器', available=116, reserved=24)))
                self.assertEqual(m.dispatch(db, '/stock?sku=B-204&site=SZX')[1]['available'], 42)
            self.assertEqual(path.read_bytes(), original)
            with self.assertRaises(sqlite3.ProgrammingError):
                db.execute('SELECT 1')

    def test_copyable_calls_match_commands(self):
        # Reproduce the two snippets embedded by the C# exporter, including the
        # unusual but valid user-selected names which might hide an API or built-in.
        variants = ['parts', 'many', 'city', 'long_call']
        variants += ['alias_' + name for name in
                     ('any', 'zip', 'ValueError', 'open_snapshot', 'dispatch', 'model')]
        for variant in variants:
            with self.subTest(variant=variant), tempfile.TemporaryDirectory() as tmp:
                m = module(variant)
                self.assertIs(m.model, m._Model)
                self.assertTrue(callable(m.dispatch) and callable(m.open_snapshot))
                preamble, cli = m.__doc__.split('\nCommand line:\n')
                code = preamble[preamble.index('import route_'):]
                command = cli.splitlines()[0]
                python, filename, flag, path = shlex.split(command)
                self.assertEqual((python, flag), ('python', '--request'))
                self.assertRegex(filename, r'^route_[A-Za-z0-9_]+\.py$')
                self.assertTrue(filename.isascii())
                folder = pathlib.Path(tmp)
                (folder/filename).write_bytes((OUT/(variant+'.py')).read_bytes())
                (folder/'run_example.py').write_text(code, encoding='utf8')

                def execute(*args):
                    res = subprocess.run([sys.executable, '-X', 'utf8', '-B', *args], cwd=folder,
                                         check=True, capture_output=True, timeout=10)
                    return res.stdout.decode('utf8')

                status, payload = execute('run_example.py').strip().split(' ', 1)
                via_cli = json.loads(execute(filename, flag, path))
                self.assertEqual(int(status), 200)
                self.assertEqual(via_cli, {'status': int(status), 'body': ast.literal_eval(payload)})
                self.assertIn(command, execute(filename, '--help'))
                with m.open_snapshot() as db:
                    self.assertEqual(m.dispatch(db, path), (int(status), via_cli['body']))

    def test_two_snapshots(self):
        demo = OUT.parent / 'examples' / 'stock_walkthrough.py'
        with tempfile.TemporaryDirectory() as tmp:
            folder = pathlib.Path(tmp) / '双仓 001'
            args = [sys.executable, '-B', str(demo), str(folder)]
            result = subprocess.run(args, check=True, capture_output=True, timeout=10)
            self.assertEqual(json.loads(result.stdout), {
                'SHA': {'before':128, 'after':116, 'delta':-12},
                'SZX': {'before':42, 'after':42, 'delta':0}})
            for key, amount in [('before', 128), ('after', 116)]:
                cli = [sys.executable, '-B', str(OUT/'parts.py'), '--db', str(folder/(key+'.sqlite')),
                       '--request', '/stock?sku=B-204&site=SHA']
                value = subprocess.run(cli, check=True, capture_output=True, timeout=10)
                self.assertEqual(json.loads(value.stdout)['body']['available'], amount)
            self.assertNotEqual(subprocess.run(args, capture_output=True, timeout=10).returncode, 0)

    def test_inputs(self):
        m = module('parts')
        db = m._open(None)
        self.addCleanup(db.close)
        self.assertEqual(m._Model.__name__, 'PartStock')
        self.assertEqual(m._Model.find_stock(db, 'B-204', 'SHA'),
                         (200, dict(name='微型继电器', available=128, reserved=24)))
        self.assertEqual(m.dispatch(db, '/stock?site=SZX&sku=B-204')[1]['available'], 42)
        for target in ['/stock?site=X&sku=7', '/stock?site=SHA&sku=%27+OR+1%3D1+--']:
            self.assertEqual(m.dispatch(db, target)[0], 404)
        for target in ['/stock?site=X&sku=7&sku=7', '/stock?site=B', '/stock?site=x&sku=%F8',
                       '/stock?site=y&sku=%z', '/stock?sku=X&site=W&bad=A', '/stock?site=P&sku=%00']:
            self.assertEqual(m.dispatch(db, target)[0], 400)
        with self.assertRaises(sqlite3.Error):
            db.execute("DELETE FROM parts_stock")

    def test_snapshot(self):
        m = module('quote')
        with self.assertRaises(ValueError):
            m._open(None)
        with tempfile.TemporaryDirectory() as tmp:
            path = pathlib.Path(tmp) / '临 时 %30 #.db'
            db = sqlite3.connect(path)
            db.execute('CREATE TABLE "货架 #1" (id TEXT PRIMARY KEY, "宽""度" REAL, n INTEGER, data BLOB, comment TEXT)')
            db.execute('INSERT INTO "货架 #1" VALUES (?,?,?,?,?)', ('007', 1.5, 93, b'\0\xff', None))
            db.commit()
            db.close()
            before = path.read_bytes()
            con = m._open(path)
            try:
                self.assertEqual(m.dispatch(con, '/lookup?id=007'),
                    (200, dict(id='007', width=1.5, bytes_value='base64:AP8=', note=None)))
            finally:
                con.close()
            self.assertEqual(path.read_bytes(), before)
            db = sqlite3.connect(path)
            db.execute('ALTER TABLE "货架 #1" RENAME COLUMN comment TO other')
            db.close()
            con = m._open(path)
            try:
                self.assertEqual(m.dispatch(con, '/lookup?id=007')[0], 422)
            finally:
                con.close()
            path.with_name(path.name+'-wal').touch()
            with self.assertRaises(ValueError):
                m._open(path)

    def test_renamed_filter_is_not_empty_or_matched(self):
        m = module('parts')
        with tempfile.TemporaryDirectory() as tmp:
            path = pathlib.Path(tmp) / 'stock.db'
            with closing(sqlite3.connect(path)) as db:
                db.execute(m._SCHEMA)
                db.executemany('INSERT INTO parts_stock VALUES (?,?,?,?,?,?,?)', m._FIXTURES)
                db.commit()
            # A real warehouse and a value coinciding with the old column name.
            actual = '/stock?sku=007&site=SHA'
            absent = '/stock?sku=007&site=depot'
            with closing(m._open(path)) as con:
                self.assertEqual(m.dispatch(con, actual)[1]['available'], 19)
                self.assertEqual(m.dispatch(con, absent)[0], 404)
            with closing(sqlite3.connect(path)) as db:
                db.execute('ALTER TABLE parts_stock RENAME COLUMN depot TO warehouse')
                db.commit()
            with closing(m._open(path)) as con:
                dqs = getattr(sqlite3, 'SQLITE_DBCONFIG_DQS_DML', None)
                if dqs is not None and hasattr(con, 'setconfig'):
                    self.assertFalse(con.getconfig(dqs))
                for request in (actual, absent):
                    self.assertEqual(m.dispatch(con, request)[0], 422)
                if dqs is not None and hasattr(con, 'setconfig'):
                    # Exercise qualified identifiers independently of setconfig.
                    con.setconfig(dqs, True)
                    for request in (actual, absent):
                        self.assertEqual(m.dispatch(con, request)[0], 422)

    def test_many(self):
        m = module('many')
        con = m._open(None)
        self.addCleanup(con.close)
        status, data = m.dispatch(con, '/stock?sku=B-204')
        self.assertEqual(status, 200)
        self.assertFalse(data['hasMore'])
        self.assertEqual(len(data['items']), 2)
        self.assertEqual(m.dispatch(con, '/stock?sku=none'), (200, dict(items=[], hasMore=False)))
        with tempfile.TemporaryDirectory() as tmp:
            path=pathlib.Path(tmp)/'test.db'
            db=sqlite3.connect(path)
            db.execute(m._SCHEMA)
            db.executemany('INSERT INTO parts_stock VALUES (?,?,?,?,?,?,?)',
                           [('x', str(n), 'sample', n, 1, 0.99, '') for n in range(74)])
            db.commit()
            db.close()
            conn=m._open(path)
            try:
                status, data=m.dispatch(conn, '/stock?sku=x')
                self.assertEqual((status, len(data['items']), data['hasMore']), (200, 50, True))
            finally:
                conn.close()

    def test_cli(self):
        command = [sys.executable, '-B', str(OUT/'parts.py'), '--request', '/stock?site=SZX&sku=B-204']
        result = subprocess.run(command, check=True, capture_output=True, timeout=10)
        self.assertEqual(json.loads(result.stdout)['body']['available'],42)
        command[2]=str(OUT/'private.py')
        result = subprocess.run(command, capture_output=True, timeout=10)
        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn(b'B-204', result.stderr)

    def test_loopback(self):
        code = "import parts; parts._serve(parts._open(None), 2.4)"
        with subprocess.Popen([sys.executable, '-u', '-B', '-c', code], cwd=OUT,
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True) as p:
            try:
                lines=[]
                read=threading.Thread(target=lambda: lines.append(p.stdout.readline().strip()), daemon=True)
                read.start()
                read.join(timeout=6)
                self.assertTrue(lines, 'local test listener did not start')
                url=urllib.parse.urlsplit(lines[0])
                self.assertEqual(url.hostname, '127.0.0.1')
                target=url.path+'?sku=B-204&site=SHA'
                for path, headers, expect in [(target, {}, 200), ('/stock?sku=B-204&site=SHA', {}, 404),
                            (target, {'Host':'example.invalid'}, 404), (target, {'Origin':'https://example.invalid'},404),
                            (target+'x', {},404),(target+'&site=SHA',{},400)]:
                    link=http.client.HTTPConnection(url.hostname, url.port, timeout=2)
                    try:
                        link.request('GET',path,headers=headers)
                        response=link.getresponse()
                        self.assertEqual(response.status,expect)
                        content=response.read()
                        if expect==200:
                            self.assertEqual(json.loads(content)['available'],128)
                            self.assertEqual(response.getheader('Cache-Control'),'no-store')
                    finally:
                        link.close()
                p.wait(timeout=6)
                self.assertEqual(p.returncode,0)
                self.assertEqual(p.stderr.read(),'')
            finally:
                if p.poll() is None:
                    p.terminate()
                    p.wait(timeout=5)


if __name__ == '__main__':
    unittest.main(verbosity=2)
