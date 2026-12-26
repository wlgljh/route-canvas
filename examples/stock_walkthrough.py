"""Create two synthetic SQLite files in a new folder and replay both with the exported route.

Run from the source tree with Python 3.10+:
    python examples/stock_walkthrough.py demo-stock
Only uses the standard library and the sibling generated example.
"""
import argparse
import json
import sqlite3
from pathlib import Path

from route_find_stock import dispatch


def make(file, shanghai):
    db = sqlite3.connect(file)
    try:
        db.execute("CREATE TABLE depots (code TEXT PRIMARY KEY, city TEXT, zone TEXT, enabled INTEGER)")
        db.execute("CREATE TABLE parts_stock (sku TEXT, depot TEXT, part_name TEXT, available INTEGER,"
                   " reserved INTEGER, PRIMARY KEY (sku, depot))")
        db.executemany("INSERT INTO depots VALUES (?, ?, ?, ?)",
                       [("SHA", "上海", "华东", 1), ("SZX", "深圳", "华南", 1)])
        db.executemany("INSERT INTO parts_stock VALUES (?, ?, ?, ?, ?)", [
            ("B-204", "SHA", "微型继电器", shanghai, 24),
            ("B-204", "SZX", "微型继电器", 42, 0),
            ("007", "SHA", "散热片", 19, 2),
        ])
        db.commit()
    finally:
        db.close()


def run(folder):
    folder.mkdir(exist_ok=False)
    result = {}
    for label, expected in (("before", 128), ("after", 116)):
        path = folder / (label + ".sqlite")
        make(path, expected)
        db = sqlite3.connect(path.resolve().as_uri() + "?mode=ro", uri=True)
        try:
            for site, goal in (("SHA", expected), ("SZX", 42)):
                status, body = dispatch(db, "/stock?sku=B-204&site=" + site)
                if status != 200 or body["available"] != goal:
                    raise RuntimeError("unexpected inventory result")
                result.setdefault(site, {})[label] = body["available"]
        finally:
            db.close()
    for row in result.values():
        row["delta"] = row["after"] - row["before"]
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path, help="New directory for two synthetic snapshots")
    try:
        print(json.dumps(run(parser.parse_args().folder), indent=2))
    except FileExistsError:
        parser.error("The destination already exists. Choose a new folder.")
