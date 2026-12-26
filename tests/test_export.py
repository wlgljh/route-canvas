"""Exercise the real generated files. No network connection leaves 127.0.0.1."""
from contextlib import closing
import importlib.util
import http.client
import json
import pathlib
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
