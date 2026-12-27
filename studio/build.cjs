"use strict";

const fs = require("node:fs");
const path = require("node:path");
const { createHash } = require("node:crypto");
const assert = require("node:assert/strict");
const model = require("./model.js");
const samples = require("./sample.cjs");
const read = (file) => fs.readFileSync(path.join(__dirname, file), "utf8").replaceAll("\r\n", "\n");
const doc = model.open(samples);
const preview = model.validate(doc);
assert.deepEqual(preview.issues, []);
assert.deepEqual(JSON.parse(preview.json), JSON.parse(samples.at(-1).text));

// A tiny, reproducible ZIP of just the four fixed demo files. Never supply user files here.
function sampleZip() {
  const fileParts = [],
    directory = [];
  const u16 = (n) => {
    const b = Buffer.alloc(2);
    b.writeUInt16LE(n);
    return b;
  };
  const u32 = (n) => {
    const b = Buffer.alloc(4);
    b.writeUInt32LE(n);
    return b;
  };
  let offset = 0;
  for (const file of samples) {
    assert.match(file.name, /^[a-z]+(?:\.route)?\.json$/);
    const body = Buffer.from(file.text),
      name = Buffer.from(file.name);
    let crc = 0xffffffff;
    for (const byte of body) {
      crc ^= byte;
      for (let i = 0; i < 8; i++) crc = (crc >>> 1) ^ (crc & 1 ? 0xedb88320 : 0);
    }
    const record = [
      u16(20),
      u16(2048),
      u16(0),
      u16(0),
      u16(33),
      u32((crc ^ 0xffffffff) >>> 0),
      u32(body.length),
      u32(body.length),
      u16(name.length),
      u16(0),
    ];
    const chunk = Buffer.concat([u32(0x04034b50), ...record, name, body]);
    directory.push(
      Buffer.concat([
        u32(0x02014b50),
        u16(20),
        ...record,
        u16(0),
        u16(0),
        u16(0),
        u32(0),
        u32(offset),
        name,
      ]),
    );
    fileParts.push(chunk);
    offset += chunk.length;
  }
  const catalog = Buffer.concat(directory);
  return Buffer.concat([
    ...fileParts,
    catalog,
    u32(0x06054b50),
    u16(0),
    u16(0),
    u16(directory.length),
    u16(directory.length),
    u32(catalog.length),
    u32(offset),
    u16(0),
  ]);
}

const demo = JSON.stringify(samples).replaceAll("<", "\\u003c");
const script =
  read("model.js") +
  "\n;(() => {\nconst files = " +
  demo +
  ";\nconst sampleArchive = '" +
  sampleZip().toString("base64") +
  "';\n" +
  read("ui.js") +
  "\n})();";
assert.doesNotMatch(
  script,
  /<\/script|\b(fetch|XMLHttpRequest|sessionStorage|localStorage|indexedDB|WebSocket|sendBeacon|eval|innerHTML)\b/i,
);
const digest = createHash("sha256").update(script).digest("base64");
const html = read("shell.html")
  .replace("__HASH__", () => digest)
  .replace("/* CSS */", () => read("style.css"))
  .replace("/* APP */", () => script);
const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)];
assert.equal(scripts.length, 1);
assert.equal(scripts[0][1], script);
assert.doesNotMatch(html, /<\s*(?:img|iframe|object|form|link|embed)\b|\bsrc\s*=|@import\b/i);
if (process.argv.includes("--check")) assert.equal(read("../docs/plan.html"), html);
else fs.writeFileSync(path.join(__dirname, "../docs/plan.html"), html, "utf8");
console.log("Route Canvas · " + doc.cases.length + " cases · " + Buffer.byteLength(html) + " bytes");
