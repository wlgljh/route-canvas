"use strict";
const test = require("node:test");
const a = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { join } = require("node:path");
const { createHash } = require("node:crypto");
const { crc32 } = require("node:zlib");
const files = require("./sample.cjs");
const m = require("./model.js");
const fresh = () => m.open(files);
const fixture = (fn, index = 3) => {
  const input = structuredClone(files);
  const value = JSON.parse(input[index].text);
  fn(value);
  input[index].text = JSON.stringify(value);
  return input;
};
const reload = (json) => m.open([...files.slice(0, 3), { name: "suite.json", text: json }]);
const valid = (d) => {
  const res = m.validate(d);
  a.deepEqual(res.issues, []);
  a.ok(res.json);
  return res.json;
};
const invalid = (d, name) => {
  const r = m.validate(d);
  a.equal(r.json, "");
  a.ok(
    r.issues.some(({ field }) => field === name),
    JSON.stringify(r.issues),
  );
};

test("demo contains four reproducible checks and one link across routes", () => {
  const doc = fresh();
  const json = valid(doc);
  a.deepEqual(JSON.parse(json), JSON.parse(files[3].text));
  a.equal(m.validate(doc).links, 1);
  a.equal(valid(reload(json)), json);
  a.equal(valid(m.open(files.slice().reverse())), json);
  a.deepEqual(JSON.parse(json).cases[1].params.site, { from: "origin", at: "/warehouse" });
});

test("one empty parameter per input when no suite is provided", () => {
  const d = m.open(files.slice(0, 3));
  a.equal(d.cases.length, 3);
  a.equal(m.validate(d).issues.length, 4);
  for (const c of d.cases) for (const v of Object.values(c.params)) v.kind = "empty";
  a.equal(JSON.parse(valid(d)).cases[1].params.site, "");
  const row = m.blank(d, "route2", m.nextId(d.cases));
  a.equal(row.id, "step1");
  a.equal(m.nextId([row, ...d.cases]), "step2");
});

test("editing preserves strings, supplementary characters and exact JSON number spellings", () => {
  const d = fresh();
  d.cases[0].title = '📦 五金 "测试" / 🧰';
  for (const n of [
    "0",
    "-0",
    "7",
    "7.0",
    "1E+02",
    "1.2300e-5",
    "5e-324",
    "-9223372036854775808",
    "9223372036854775807",
    "9".repeat(256),
  ]) {
    d.cases[1].rules[0].value = n;
    const s = valid(d);
    a.ok(s.includes('"/available": ' + n + ","));
    a.equal(JSON.parse(s).cases[0].params.sku, "007");
    a.equal(valid(reload(s)), s);
  }
});
test("reject non-numbers and floating overflow or underflow", () => {
  const d = fresh();
  for (const v of [
    "",
    "+2",
    "007",
    ".12",
    "3.",
    "--1",
    " 1",
    "0x12",
    "-01",
    "true",
    "Infinity",
    "NaN",
    "1_000",
    "1e309",
    "-1e-400",
    "9".repeat(257),
    "128,0",
  ]) {
    d.cases[1].rules[0].value = v;
    invalid(d, "rule-0");
  }
});
test("allow true, false and null in field tests only", () => {
  for (const kind of ["true", "false", "null"]) {
    const d = fresh();
    d.cases[1].rules[0].kind = kind;
    const json = valid(d);
    a.equal(JSON.parse(json).cases[1].expect.equals["/available"], JSON.parse(kind));
    a.equal(valid(reload(json)), json);
    d.cases[0].rules[0].kind = kind;
    invalid(d, "in-site");
    d.cases[0].params.sku.kind = kind;
    invalid(d, "in-sku");
  }
});
test("limit text by UTF-16 code units and reject controls or unpaired surrogates", () => {
  const d = fresh();
  const c = d.cases[0];
  c.params.sku.value = "🙂".repeat(256);
  c.title = "中".repeat(68);
  d.cases[1].rules[1].value = "文".repeat(2048);
  valid(d);
  c.title += "a";
  c.params.sku.value += "a";
  d.cases[1].rules[1].value += "a";
  for (const key of ["title", "in-sku", "rule-1"]) invalid(d, key);
  for (const v of ["", "\0", "\r", "\n", "\t", "\x7f", "\x9f", "\uD800", "\uDE00"]) {
    c.params.sku.value = v;
    invalid(d, "in-sku");
  }
});
test("non-200 results exclude dormant rules and invalidate links until restored", () => {
  const d = fresh();
  for (const status of ["404", "409"]) {
    d.cases[1].status = status;
    a.deepEqual(JSON.parse(valid(d)).cases[1].expect, { status: Number(status) });
    d.cases[0].status = status;
    invalid(d, "in-site");
    d.cases[0].status = "200";
  }
  d.cases[1].status = "200";
  a.equal(JSON.parse(valid(d)).cases[1].expect.equals["/available"], 128);
});
test("ordering respects upstream ids, independent of duplicate titles", () => {
  const { cases } = fresh();
  const [x, y, z, w] = cases;
  y.title = x.title;
  a.deepEqual(m.dependents(cases, x.id), [y]);
  a.ok(!m.orderOK([y, z, x, w]));
  a.ok(!m.orderOK([y, z, w]));
  a.ok(m.orderOK([w, x, z, y]));
  y.params.site.kind = "text";
  a.ok(m.orderOK([y, z, w]));
  a.deepEqual(m.dependents(cases, x.id), []);
});
test("list indices are zero based and constrained by the declared count", () => {
  const d = fresh();
  const [x, y, z, w] = d.cases;
  d.cases = [x, z, y, w];
  const p = d.routes.list;
  const link = y.params.site;
  link.from = z.id;
  link.at = m.outputPath(p, "warehouse", 1);
  a.equal(link.at, "/items/1/warehouse");
  a.equal(valid(reload(valid(d))), valid(d));
  z.count = "1";
  invalid(d, "in-site");
  z.count = "50";
  link.at = "/items/49/free";
  valid(d);
  for (const at of [
    "/items/50/free",
    "/items/00/free",
    "/items/1",
    "/warehouse",
    "/items/0/missing",
    "/items/0/warehouse/extra",
    "/hasMore",
    "/items/-1/free",
    "/items/1.5/free",
  ]) {
    link.at = at;
    invalid(d, "in-site");
  }
});
test("hasMore cannot be true on a declared short page, including legacy equals forms", () => {
  const d = fresh(),
    list = d.cases[2];
  list.more = "true";
  invalid(d, "more");
  list.count = "50";
  valid(d);
  list.rules = [{ kind: "false", at: "/hasMore" }];
  invalid(d, "rule-0");
  list.rules[0].kind = "true";
  valid(d);
  list.more = "";
  list.count = "1";
  invalid(d, "rule-0");
  list.rules[0].kind = "false";
  a.equal(valid(reload(valid(d))), valid(d));
  list.status = "409";
  invalid(d, "status");
});
test("duplicate field, output alias, and impossible response path are rejected", () => {
  const d = fresh(),
    row = d.cases[1];
  row.rules[1].at = "/available";
  invalid(d, "rule-1");
  row.rules[1].at = "/part";
  invalid(d, "rule-1");
  const z = d.cases[2];
  z.count = "50";
  z.rules = Array.from({ length: 31 }, (_, i) => ({
    kind: "number",
    value: "1",
    at: "/items/" + i + "/free",
  }));
  invalid(d, "rules");
});
test("BOM and whitespace are permitted, extra data and escaped duplicate names fail", () => {
  a.equal(
    valid(m.open(files.map((f) => ({ ...f, text: "\uFEFF\n\t" + f.text + " \r\n" })))),
    valid(fresh()),
  );
  for (const src of [
    '{"a":1,"\\u0061":2}',
    '{"x":[{"n":2,"n":3}]}',
    '{"a":null,}',
    "[1,]",
    '{"a":true "b":1}',
    '{"x" 1}',
    '{"a":01}',
    "[Infinity]",
    '"\\ud800"',
    "null {}",
    "{}{}",
    "",
    files[3].text + "0",
    "\uFEFF\uFEFF" + files[3].text,
    "[".repeat(26) + "]".repeat(26),
  ]) {
    a.throws(() => reload(src));
  }
});
test("filename rules, duplicates, orphan plans and byte limits", () => {
  for (const name of [
    "../tmp.route.json",
    "a\\b.route.json",
    "bad\u202efile.route.json",
    "bad:name.route.json",
    "x.sqlite",
    "suite (1).json",
    "a".repeat(250) + ".route.json",
  ]) {
    a.throws(() => m.open([{ ...files[0], name }]));
  }
  for (const pair of [
    ["A", "a"],
    ["é", "e\u0301"],
  ]) {
    a.throws(() => m.open(pair.map((p) => ({ ...files[0], name: p + ".route.json" }))), /重名/);
  }
  a.throws(() => m.open([]));
  a.throws(() => m.open(files.slice(1)));
  a.throws(() => m.open([...files, { ...files[0], name: "other.route.json" }]));
  a.throws(() => m.open([{ ...files[0], text: "汉".repeat(22000) }]), /64,000/);
  a.throws(() => reload("汉".repeat(350000)), /1 MiB/);
  const max = Array.from({ length: 40 }, (_, i) => ({ ...files[0], name: i + ".route.json" }));
  a.equal(m.open(max).cases.length, 40);
  a.throws(() => m.open(max.concat(files[0])));
});
test("route schema errors fail on import", () => {
  for (const change of [
    (x) => (x.class = "for"),
    (x) => (x.method = x.class),
    (x) => (x.many = 0),
    (x) => (x.format = "route-canvas/0"),
    (x) => (x.path = "/x?z=x"),
    (x) => (x.path = "/a//b"),
    (x) => (x.path = "/.."),
    (x) => (x.outputs = []),
    (x) => (x.inputs[0].operator = "LIKE"),
    (x) => (x.inputs[0].key = "lambda"),
    (x) => (x.inputs[0].key = "__proto__"),
    (x) => (x.table = "bad\nname"),
    (x) => (x.table = "x".repeat(129)),
    (x) => (x.outputs[1].column = x.outputs[0].column),
    (x) => (x.outputs[1].key = "Warehouse"),
    (x) => x.inputs.push({ ...x.inputs[0] }),
    (x) => (x.outputs[0].unknown = 1),
    (x) => (x.code = "extra"),
  ])
    a.throws(() => m.open(fixture(change, 0)));
  const doc = m.open(fixture((x) => (x.layout = { test: "never-export-layout" }), 0));
  a.ok(!valid(doc).includes("never-export-layout"));
});
test("unknown fields, malformed ids, missing parameters and non-scalars fail closed", () => {
  for (const change of [
    (s) => (s.cases = []),
    (s) => (s.cases[0].id = "sameBin"),
    (s) => (s.cases[0].title = ""),
    (s) => (s.plans.list = "../bins.route.json"),
    (s) => (s.cases[0].params = {}),
    (s) => (s.cases[0].params.sku = false),
    (s) => (s.cases[0].params.sku = []),
    (s) => (s.cases[0].expect.status = "200"),
    (s) => (s.cases[0].expect.equals = {}),
    (s) => (s.cases[0].expect.hasMore = true),
    (s) => (s.cases[1].params.site.from = "noZero"),
    (s) => (s.cases[1].params.site.extra = 0),
    (s) => (s.cases[1].expect.equals["/name"] = {}),
    (s) => (s.cases[1].route = "toString"),
    (s) => (s.cases[2].expect.count = 51),
    (s) => (s.cases[2].expect.hasMore = 0),
    (s) => (s.cases[3].expect.count = 0),
    (s) => (s.cases[3].request = 1),
    (s) => (s.cases[0].params.ignored = "x"),
  ])
    a.throws(() => m.open(fixture(change)));
});
test("ordinary own keys that overlap Object.prototype remain inert", () => {
  const json = files[3].text.replaceAll('"locate"', '"constructor"').replaceAll('"origin"', '"toString"');
  const d = reload(json);
  a.equal(JSON.parse(valid(d)).plans.constructor, "locator.route.json");
  a.equal(valid(reload(valid(d))), valid(d));
  a.throws(() => reload(json.replaceAll('"toString"', '"__proto__"')));
});
test("enforce 300 cases and reject oversized expanded UTF-8 exports", () => {
  const d = fresh();
  d.cases = Array.from({ length: 300 }, (_, i) => ({ ...structuredClone(d.cases[0]), id: "row" + i }));
  a.equal(JSON.parse(valid(d)).cases.length, 300);
  d.cases.push({ ...d.cases[0], id: "overflow" });
  invalid(d, "size");
  d.cases.pop();
  for (const c of d.cases) c.rules[0].value = "仓".repeat(2048);
  invalid(d, "size");
});
const html = readFileSync(join(__dirname, "../docs/plan.html"), "utf8").replaceAll("\r\n", "\n");
test("one inline script, verified CSP and no automatic external resources", () => {
  const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/gi)];
  a.equal(scripts.length, 1);
  const hash = createHash("sha256").update(scripts[0][1]).digest("base64");
  a.ok(html.includes("script-src 'sha256-" + hash + "'"));
  a.match(html, /connect-src 'none'/);
  a.doesNotMatch(html, /<\s*(?:img|iframe|form|link|object|embed)\b|\bsrc\s*=|@import|\burl\s*\(/i);
  a.doesNotMatch(
    scripts[0][1],
    /\b(?:fetch|WebSocket|XMLHttpRequest|innerHTML|localStorage|sessionStorage|sendBeacon|indexedDB|eval)\b/,
  );
});
test("embedded sample ZIP matches exactly four source files with matching sizes and CRCs", () => {
  const zip = Buffer.from(html.match(/const sampleArchive = '([A-Za-z0-9+/=]+)'/)[1], "base64");
  let at = 0;
  for (const file of files) {
    a.equal(zip.readUInt32LE(at), 0x04034b50);
    a.equal(zip.readUInt16LE(at + 8), 0);
    const start = at + 30,
      size = zip.readUInt32LE(at + 18),
      nameLen = zip.readUInt16LE(at + 26);
    a.equal(zip.subarray(start, start + nameLen).toString(), file.name);
    const data = zip.subarray(start + nameLen, start + nameLen + size);
    a.equal(data.toString(), file.text);
    a.equal(crc32(data), zip.readUInt32LE(at + 14));
    at = start + nameLen + size;
  }
  a.equal(zip.readUInt32LE(at), 0x02014b50);
  a.equal(zip.readUInt32LE(zip.length - 22), 0x06054b50);
  a.equal(zip.readUInt16LE(zip.length - 12), 4);
  a.equal(zip.readUInt32LE(zip.length - 6), at);
});
