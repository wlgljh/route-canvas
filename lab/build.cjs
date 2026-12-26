// Usage: node lab/build.cjs [--check]  (Node 20+, no packages required)
const { readFileSync, writeFileSync } = require("node:fs");
const { join } = require("node:path");
const assert = require("node:assert/strict");
const read = (file) => readFileSync(join(__dirname, file), "utf8").replaceAll("\r\n", "\n");

const snapshots = JSON.parse(read("snapshots.json"));
const ids = ["shanghai", "relay", "south", "duplicate", "list", "zeros", "miss"];
const outcomes = {
  short: [1, 2, 1, 1],
  hold: [0, 2, 0, 1],
  missing: [2, 2, 1, 1],
  code: [2, 2, 1, 1],
  same: [0, 0, 0, 0],
};
assert.deepEqual(Object.keys(snapshots), Object.keys(outcomes));
assert.deepEqual(snapshots.short.report, JSON.parse(read("../docs/route-check-report.json")));
for (const [key, { report: r, sample, normal, strict }] of Object.entries(snapshots)) {
  assert.equal(r.format, "route-check/report-1");
  assert.equal(r.compared, true);
  assert.equal(r.checks, 7);
  assert.deepEqual(
    r.results.map((row) => row.id),
    ids,
  );
  assert.equal(r.failed, r.results.filter((row) => !row.passed).length);
  assert.equal(r.changed, r.results.filter((row) => row.changes.length).length);
  assert.deepEqual([r.failed, r.changed, normal, strict], outcomes[key]);
  assert.equal(normal, Number(r.failed > 0));
  assert.equal(strict, Number(r.failed + r.changed > 0));
  for (const row of r.results) {
    assert.equal(row.previous, snapshots.same.report.results.find((x) => x.id === row.id).status);
    assert.equal(row.passed, !row.errors.length);
    assert.equal(Object.hasOwn(sample, row.id), row.status === 200);
  }
  assert.equal(sample.south.available, 42);
  assert.equal(sample.list.items.length, 2);
  const sh = sample.list.items.find((x) => x.site === "SHA");
  assert.equal(sh.available, key === "short" ? 116 : 128);
  assert.equal(sh.reserved, key === "hold" ? 27 : 24);
  assert.equal(sample.relay?.available, key === "missing" ? undefined : sh.available);
  assert.equal(sample.relay?.reserved, key === "missing" ? undefined : sh.reserved);
  assert.equal(sample[key === "code" ? "miss" : "zeros"].available, 19);
}
const data = JSON.stringify(snapshots);
assert.doesNotMatch(data, /[<>&]|https?:|@|\.sqlite|\.py\b/i);
const js = read("app.js");
assert.doesNotMatch(
  js,
  /<\/script|\b(?:fetch|XMLHttpRequest|sendBeacon|WebSocket|localStorage|indexedDB)\b/i,
);
const out =
  read("shell.html")
    .replace("/*STYLE*/", () => read("style.css"))
    .replace("SNAPSHOTS", () => data)
    .replace("/*SCRIPT*/", () => js)
    .trimEnd() + "\n";
assert.ok(out.includes(data) && out.includes(js));
assert.equal(out.match(/<script/g).length, 2);
assert.doesNotMatch(out, /<(?:iframe|img|object|link|embed|form)\b|\bsrc\s*=|\burl\(|@import/i);
if (process.argv.includes("--check"))
  assert.equal(read("../docs/index.html") === out, true, "Rebuild docs/index.html");
else writeFileSync(join(__dirname, "../docs/index.html"), out, "utf8");
console.log("OK · 5 snapshots · 35 results · 10 exit codes · " + Buffer.byteLength(out) + " bytes");
