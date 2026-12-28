# -*- coding: utf-8 -*-
r"""Route Canvas · Python 3.10+ with sqlite3

Call from a second file in the same folder (default export name):

import route_find_stock as route

with route.open_snapshot() as db:
    status, body = route.PartStock.find_stock(db, sku="B-204", site="SHA")
    print(status, body)

Command line:
python route_find_stock.py --request "/stock?sku=B-204&site=SHA"

Use only a trusted, closed snapshot. Check schema names before sharing.
The optional --serve listener is loopback-only and stops after ten minutes.
"""
import argparse as _parser
import base64 as _base64
from contextlib import contextmanager as _contextmanager
import json as _json
import math as _math
import pathlib as _pathlib
import re as _re
import secrets as _secrets
import sqlite3 as _sqlite
import sys as _sys
import time as _time
import urllib.parse as _urls
from http.server import BaseHTTPRequestHandler as _Handler, HTTPServer as _Http

_TABLE = "parts_stock"
_PATH = "/stock"
_PARAMS = ["sku","site"]
_FIELDS = ["name","available","reserved"]
_MANY = False
_SQL = "SELECT t.\"part_name\" AS \"name\", t.\"available\" AS \"available\", t.\"reserved\" AS \"reserved\"\nFROM \"parts_stock\" AS t\nWHERE t.\"sku\" = ? AND t.\"depot\" = ?\nLIMIT 2"
_DEMO = True
_SCHEMA = "CREATE TABLE parts_stock (sku TEXT NOT NULL, depot TEXT NOT NULL, part_name TEXT NOT NULL, available INTEGER NOT NULL, reserved INTEGER NOT NULL, unit_price REAL, updated_on TEXT, PRIMARY KEY (sku, depot))"
_FIXTURES = [["B-204","SHA","微型继电器","128","24","8.6","2026-11-08"],["B-204","SZX","微型继电器","42","0","8.6","2026-11-09"],["A-017","SHA","光纤接头","760","65","5.25","2026-11-09"],["K-319","SZX","碳膜电阻","0","0","0.27","2026-11-09"],["A-017","CTU","光纤接头","158","35","5.25","2026-11-08"],["007","SHA","散热片","19","2","3.5","2026-11-10"]]


def _allow(action, arg1, arg2, database, trigger):
    if action in (_sqlite.SQLITE_SELECT, _sqlite.SQLITE_READ) and not trigger:
        return _sqlite.SQLITE_OK
    return _sqlite.SQLITE_DENY


def _open(db_file):
    if db_file is not None:
        path = _pathlib.Path(db_file).resolve(strict=True)
        if (not path.is_file() or path.stat().st_size > 1024**3 or
                any(_pathlib.Path(str(path) + s).exists() for s in ("-shm", "-journal", "-wal"))):
            raise ValueError("Use a closed snapshot of 1 GiB or less.")
        db = _sqlite.connect(path.as_uri() + "?mode=ro&immutable=1", uri=True, timeout=0.1)
    elif _DEMO:
        db = _sqlite.connect(":memory:")
    else:
        raise ValueError("Provide the local SQLite snapshot with --db.")
    try:
        db.execute("PRAGMA trusted_schema=OFF")
        db.execute("PRAGMA temp_store=MEMORY")
        db.execute("PRAGMA cell_size_check=ON")
        if hasattr(db, "setlimit"):
            db.setlimit(_sqlite.SQLITE_LIMIT_LENGTH, 1024**2)
            db.setlimit(_sqlite.SQLITE_LIMIT_ATTACHED, 0)
        if db_file is None:
            db.execute(_SCHEMA)
            query = 'INSERT INTO "' + _TABLE.replace('"', '""') + '" VALUES (' + ','.join('?' * len(_FIXTURES[0])) + ')'
            db.executemany(query, _FIXTURES)
            db.commit()
        db.execute("PRAGMA query_only=ON")
        db.set_authorizer(_allow)
        row = db.execute("SELECT sql FROM sqlite_master WHERE type='table' AND name=?", (_TABLE,)).fetchone()
        if not row or not _re.match(r"^\s*CREATE\s+TABLE\b", row[0] or "", _re.I):
            raise ValueError("Use the same physical table as in the plan.")
        # Disable SQLite's legacy interpretation of an unknown quoted column as a string.
        if hasattr(db, "setconfig") and hasattr(_sqlite, "SQLITE_DBCONFIG_DQS_DML"):
            db.setconfig(_sqlite.SQLITE_DBCONFIG_DQS_DML, False)
        return db
    except Exception:
        db.close()
        raise


@_contextmanager
def open_snapshot(db_file=None):
    """Yield a read-only connection. Omit the path only for a built-in demo."""
    db = _open(db_file)
    try:
        yield db
    finally:
        db.close()


def _out(value):
    if isinstance(value, bytes):
        if len(value) > 65536:
            raise ValueError("BLOB exceeds 64 KiB.")
        return "base64:" + _base64.b64encode(value).decode("ascii")
    if isinstance(value, str) and len(value.encode("utf-8")) > 65536:
        raise ValueError("Text exceeds 64 KiB.")
    if isinstance(value, float) and not _math.isfinite(value):
        raise ValueError("Non-finite number.")
    return value


def _error(status, detail):
    return status, {"status": status, "error": detail}


def _query(db, values):
    started = _time.monotonic()
    ticks = 0

    def stop():
        nonlocal ticks
        ticks += 1
        return int(ticks > 3000 or _time.monotonic() - started > 0.65)

    try:
        db.set_progress_handler(stop, 2000)
        items = []
        total = 0
        for row in db.execute(_SQL, values):
            for val in row:
                total += 16
                if isinstance(val, str):
                    total += len(val.encode("utf-8"))
                if isinstance(val, bytes):
                    total += 2 * len(val)
            if total > 2 * 1024 * 1024:
                return _error(422, "Result too large.")
            items.append(dict(zip(_FIELDS, map(_out, row))))
        if _MANY:
            return 200, {"items": items[:50], "hasMore": len(items) > 50}
        if not items:
            return _error(404, "没有匹配的记录。")
        if len(items) != 1:
            return _error(409, "存在多条记录。请补齐筛选条件或切换到列表返回。")
        return 200, items[0]
    except (_sqlite.Error, ValueError, OverflowError):
        return _error(422, "Check the schema, value size and query limits.")
    finally:
        db.set_progress_handler(None, 0)


def _define():
    class PartStock:
        @staticmethod
        def find_stock(_db, sku, site):
            return _query(_db, (sku, site,))
    return PartStock


model = _Model = _define()
__all__ = tuple(dict.fromkeys(("dispatch", "open_snapshot", "model", model.__name__)))


def __getattr__(name):
    # A class can be called 'zip' or 'any'. Publishing that name as a global
    # would hide the built-in used by the query itself. 'model' always works,
    # even when the chosen class name matches one of the module functions.
    if name == model.__name__:
        return model
    raise AttributeError(name)


def __dir__():
    return sorted(set(globals()) | set(__all__))


def dispatch(db, target):
    """Return an HTTP status and a JSON-compatible value. No web server required."""
    if (len(target.encode("utf-16-le")) > 16384 or "#" in target or
            _re.search(r"[\x00-\x1f\x7f-\x9f]", target)):
        return _error(400, "Invalid request target.")
    path, _, query = target.partition("?")
    if _PATH != path or _re.search(r"%(?![0-9a-fA-F]{2})", query):
        return _error(400, "Invalid path or encoding.")
    try:
        pairs = _urls.parse_qsl(query, keep_blank_values=True, strict_parsing=True,
                                errors="strict", max_num_fields=8, separator="&")
        data = dict(pairs)
        if len(data) != len(pairs) or set(data) != set(_PARAMS):
            return _error(400, "Missing, unknown or repeated parameter.")
        if any(len(v.encode("utf-16-le")) > 1024 or _re.search(r"[\x00-\x1f\x7f-\x9f]", v)
               for v in data.values()):
            return _error(400, "Invalid value.")
    except (ValueError, UnicodeError):
        return _error(400, "Invalid request encoding.")
    return _Model.find_stock(db, **data)


def _serve(db, seconds):
    prefix = "/" + _secrets.token_urlsafe(24)

    class Local(_Handler):
        def setup(self):
            super().setup()
            self.connection.settimeout(2.0)

        def log_message(self, *args):
            pass  # Never log request values or the temporary path.

        def do_GET(self):
            if (self.headers.get("Host") != address or not self.path.startswith(prefix + "/")
                    or self.headers.get("Origin") or self.headers.get("Sec-Fetch-Site", "none") != "none"):
                self.send_error(404)
                return
            status, data = dispatch(db, self.path[len(prefix):])
            body = _json.dumps(data, ensure_ascii=False, allow_nan=False).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Cache-Control", "no-store")
            self.send_header("Referrer-Policy", "no-referrer")
            self.send_header("X-Content-Type-Options", "nosniff")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

    with _Http(("127.0.0.1", 0), Local) as server:
        address = "127.0.0.1:" + str(server.server_port)
        server.timeout = 0.3
        print("http://" + address + prefix + _PATH, flush=True)
        print("Loopback only. Keep this temporary URL private. Ctrl+C to stop.", flush=True)
        until = _time.monotonic() + seconds
        while _time.monotonic() < until:
            server.handle_request()


def _main():
    parser = _parser.ArgumentParser(description=__doc__, formatter_class=_parser.RawDescriptionHelpFormatter)
    parser.add_argument("--db", metavar="CLOSED_COPY.sqlite", help="Trusted offline SQLite snapshot.")
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--request", metavar="PATH?PARAM=VALUE", help="Read once and write a JSON envelope to stdout.")
    mode.add_argument("--serve", action="store_true", help="Temporary read-only local HTTP listener.")
    args = parser.parse_args()
    if _sys.version_info < (3, 10):
        parser.error("Python 3.10 or newer is required.")
    try:
        with open_snapshot(args.db) as db:
            if args.serve:
                _serve(db, 600)
            else:
                code, data = dispatch(db, args.request)
                print(_json.dumps({"status": code, "body": data}, ensure_ascii=True, allow_nan=False))
    except (ValueError, OSError, _sqlite.Error):
        parser.error("Cannot read the selected snapshot. Check --db and the exported table.")
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    _main()
