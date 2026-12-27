"use strict";
// Optional integration checks with a simulated DOM. See README for the jsdom version.
const test = require("node:test");
const a = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { join } = require("node:path");
const { JSDOM, VirtualConsole } = require("jsdom");
const files = require("./sample.cjs");
const m = require("./model.js");
const html = readFileSync(join(__dirname, "../docs/plan.html"), "utf8");
const pause = () => new Promise(setImmediate);
const fixture = (name, data) => {
  const bytes = Buffer.from(data);
  return { name, size: bytes.length, arrayBuffer: async () => Uint8Array.from(bytes).buffer };
};
const incoming = (list = files) => list.map(({ name, text }) => fixture(name, text));
function start(t, local = false) {
  const errors = [],
    downloads = [],
    objects = new Map();
  const log = new VirtualConsole();
  log.on("jsdomError", (e) => errors.push(e.stack));
  const dom = new JSDOM(html, {
    url: local ? "file:///tmp/route-planner.html" : "https://example.invalid/route-canvas/plan.html",
    runScripts: "dangerously",
    virtualConsole: log,
    beforeParse(w) {
      Object.assign(w, { TextEncoder, TextDecoder, Blob });
      w.URL.createObjectURL = (blob) => {
        const url = "blob:local/" + objects.size;
        objects.set(url, blob);
        return url;
      };
      w.URL.revokeObjectURL = (url) => objects.delete(url);
      w.HTMLAnchorElement.prototype.click = function () {
        downloads.push({ name: this.download, blob: objects.get(this.href) });
      };
    },
  });
  const w = dom.window,
    d = w.document,
    $ = (id) => d.getElementById(id);
  t.after(() => {
    w.close();
    a.deepEqual(errors, []);
  });
  const click = (id) => $(id).click();
  const edit = (id, v, type = "input") => {
    const node = $(id);
    a.ok(node, id);
    node.value = v;
    a.equal(node.value, v, id + " rejected selection");
    node.dispatchEvent(new w.Event(type, { bubbles: true }));
  };
  const choose = (id, v) => edit(id, v, "change");
  const open = async (input) => {
    Object.defineProperty($("picker"), "files", { configurable: true, value: input });
    $("picker").dispatchEvent(new w.Event("change"));
    await pause();
  };
  const dirty = () => {
    const e = new w.Event("beforeunload", { cancelable: true });
    w.dispatchEvent(e);
    return e.defaultPrevented;
  };
  const preview = () => {
    if ($("source").hidden) click("preview");
    return JSON.parse($("output").value);
  };
  a.equal($("statusTitle").textContent, "格式通过");
  return { w, d, $, click, edit, choose, downloads, open, preview, dirty };
}
test("load two modes without storage, external requests or passing input in links", (t) => {
  for (const local of [false, true]) {
    const { d, $, edit, preview, dirty } = start(t, local);
    a.equal($("offline").hidden, local);
    a.equal($("pick-1").getAttribute("aria-current"), "step");
    a.match($("statusDetail").textContent, /4 条用例 · 1 处参数引用/);
    a.equal($("output").value, "");
    a.equal(d.querySelectorAll("#cases button").length, 4);
    a.equal($("in-site-from").value, "origin");
    a.equal($("in-site-path").value, "warehouse");
    a.equal($("undo").disabled, true);
    a.ok(!dirty());
    const links = () => Array.from(d.links, (n) => n.href);
    const before = links();
    const value = '<img src=x> & / #"仅本机"';
    edit("title", value);
    a.ok(dirty());
    a.deepEqual(links(), before);
    a.equal(d.querySelector("img"), null);
    a.equal(preview().cases[1].title, value);
    a.match($("brief").textContent, /不含你的改动/);
    const ids = Array.from(d.querySelectorAll("[id]"), (node) => node.id);
    a.equal(ids.length, new Set(ids).size);
  }
});
test("coalesce typed text, undo across steps and clear redo after branching", (t) => {
  const { click, edit, $, dirty } = start(t);
  const name = $("title").value;
  for (const title of ["改", "改名", "改名后"]) edit("title", title);
  click("pick-0");
  click("undo");
  a.equal($("title").value, name);
  a.ok(!dirty());
  a.ok($("undo").disabled);
  click("redo");
  click("pick-1");
  a.equal($("title").value, "改名后");
  click("undo");
  edit("title", "另一个名字");
  a.ok($("redo").disabled);
});
test("reordering and deleting respect live links, and use stable internal ids", (t) => {
  const { click, choose, edit, $, preview } = start(t);
  a.ok($("up").disabled);
  click("pick-0");
  a.ok($("remove").disabled && $("down").disabled);
  click("remove");
  a.equal($("total").textContent, "4 步");
  click("pick-1");
  click("down");
  a.equal(preview().cases[2].params.site.from, "origin");
  click("up");
  choose("in-site-kind", "text");
  edit("in-site-value", "SHA");
  click("pick-0");
  a.ok(!$("remove").disabled);
  click("remove");
  a.equal(preview().cases[0].params.site, "SHA");
  click("undo");
  a.equal(preview().cases[0].id, "origin");
});
test("incompatible status removes stale preview and takes focus to the affected parameter", (t) => {
  const { click, choose, $, preview, d } = start(t);
  preview();
  click("pick-0");
  choose("status", "404");
  a.ok($("source").hidden);
  a.equal($("output").value, "");
  a.ok($("save").disabled && $("save").hidden && !$("locate").hidden);
  a.ok($("preview").disabled);
  click("locate");
  a.equal(d.activeElement.id, "in-site-from");
  a.equal($("in-site-from").getAttribute("aria-invalid"), "true");
  a.match($("error-in-site").textContent, /上游/);
  click("undo");
  a.equal(preview().cases[0].expect.equals["/warehouse"], "SHA");
  a.ok($("locate").hidden && !$("save").disabled);
});
test("copy and edit, then remove a step without mutating the original", (t) => {
  const { click, edit, $, preview } = start(t);
  click("duplicate");
  a.match($("title").value, /副本/);
  edit("rule-0-value", "116");
  const rows = preview().cases;
  a.equal(rows[1].expect.equals["/available"], 128);
  a.equal(rows[2].expect.equals["/available"], 116);
  a.notEqual(rows[1].id, rows[2].id);
  click("remove");
  a.equal(preview().cases.length, 4);
  click("undo");
  a.equal(preview().cases[2].expect.equals["/available"], 116);
});
test("blank text is incomplete until empty string is selected", (t) => {
  const { click, edit, choose, $, d, preview } = start(t);
  choose("choose", "stock");
  click("add");
  a.equal(d.activeElement.id, "title");
  a.equal($("statusTitle").textContent, "2 处待改");
  click("firstError");
  a.equal(d.activeElement.id, "in-sku-value");
  choose("in-sku-kind", "empty");
  choose("in-site-kind", "link");
  a.equal($("in-site-path").value, "warehouse");
  a.equal(preview().cases.at(-1).params.sku, "");
  choose("in-site-from", "allBins");
  choose("in-site-row", "1");
  a.equal(preview().cases.at(-1).params.site.at, "/items/1/warehouse");
  choose("in-site-row", "2");
  a.ok($("save").disabled);
  choose("in-site-row", "0");
  choose("in-site-path", "free");
  a.equal(preview().cases.at(-1).params.site.at, "/items/0/free");
  choose("in-sku-kind", "text");
  edit("in-sku-value", "007");
  choose("in-sku-kind", "number");
  a.ok($("save").disabled);
  choose("in-sku-kind", "text");
  a.equal(preview().cases.at(-1).params.sku, "007");
});
test("list counts, pagination, specific row field tests and duplicate feedback", (t) => {
  const { click, edit, choose, $, d, preview } = start(t);
  click("pick-2");
  a.ok($("status").disabled);
  choose("more", "true");
  a.match($("error-more").textContent, /50/);
  choose("more", "false");
  click("addRule");
  edit("rule-0-value", "SHA");
  choose("rule-0-row", "1");
  a.equal(preview().cases[2].expect.equals["/items/1/warehouse"], "SHA");
  choose("count", "1");
  a.match($("error-rule-0").textContent, /超出/);
  click("firstError");
  a.equal(d.activeElement.id, "rule-0-row");
  choose("count", "2");
  click("addRule");
  edit("rule-1-value", "other");
  choose("rule-1-row", "1");
  a.match($("error-rule-1").textContent, /重复/);
  click("firstError");
  a.equal(d.activeElement.id, "rule-1-path");
  d.querySelectorAll(".removeField")[1].click();
  d.querySelector(".removeField").click();
  choose("count", "0");
  a.ok($("addRule").disabled);
  a.equal(preview().cases[2].expect.count, 0);
  click("pick-3");
  choose("in-sku-kind", "link");
  a.ok(!Array.from($("in-sku-from").options, (o) => o.value).includes("allBins"));
});
test("title length, parameter and expected value do not silently truncate a paste", (t) => {
  const { edit, $, d, click } = start(t);
  for (const [id, n] of [
    ["title", 69],
    ["in-sku-value", 513],
    ["rule-1-value", 2049],
  ]) {
    a.equal($(id).hasAttribute("maxlength"), false);
    edit(id, "汉".repeat(n));
    a.ok($("save").disabled);
    a.equal($(id).getAttribute("aria-invalid"), "true");
    click("locate");
    a.equal(d.activeElement.id, id);
    a.equal($(id).selectionStart, 0);
    a.equal($(id).selectionEnd, n);
    edit(id, "汉".repeat(n - 1));
    a.ok(!$(id).hasAttribute("aria-invalid"));
    a.ok(!$("save").disabled);
  }
});
test("clipboard fallback selects the current preview and closing clears it", async (t) => {
  const { click, $, preview, d } = start(t);
  preview();
  click("copy");
  await pause();
  a.equal(d.activeElement.id, "output");
  a.equal($("output").selectionStart, 0);
  a.equal($("output").selectionEnd, $("output").value.length);
  a.match($("copyNotice").textContent, /手动复制/);
  click("closeSource");
  a.equal($("copyNotice").textContent, "");
  a.equal($("output").value, "");
  a.equal(d.activeElement.id, "preview");
});
test("late clipboard success cannot refer to a newer edit", async (t) => {
  const { click, edit, w, $, preview } = start(t);
  let done;
  const pending = new Promise((r) => {
    done = r;
  });
  Object.defineProperty(w.navigator, "clipboard", { value: { writeText: () => pending } });
  preview();
  click("copy");
  edit("title", "新版");
  done();
  await pause();
  a.equal($("copyNotice").textContent, "");
  click("copy");
  await pause();
  a.match($("copyNotice").textContent, /已复制/);
});
test("export produces exact UTF-8 JSON; saving splits a group of undo operations", async (t) => {
  const { click, edit, downloads, $, dirty, preview } = start(t);
  edit("rule-0-value", "128.0");
  const wanted = preview();
  a.ok(dirty());
  click("save");
  a.ok(!dirty());
  a.equal(downloads[0].name, "suite.json");
  const s = await downloads[0].blob.text();
  a.match(s, /"\/available": 128\.0,/);
  a.deepEqual(JSON.parse(s), wanted);
  a.equal(m.validate(m.open([...files.slice(0, 3), { name: "suite.json", text: s }])).json, s);
  edit("rule-0-value", "116");
  click("undo");
  a.equal($("rule-0-value").value, "128.0");
  a.ok(!dirty());
  click("redo");
  a.ok(dirty());
  click("exportBelow");
  a.equal(downloads.length, 2);
  a.ok(!dirty());
});
test("sample ZIP is independent of edits, unavailable download does not clear dirty flag", async (t) => {
  const { click, edit, $, w, downloads, dirty } = start(t);
  click("original");
  edit("title", "local-input-do-not-include");
  click("original");
  a.equal(downloads[0].name, "route-sample.zip");
  const [one, two] = await Promise.all(
    downloads.map(async (x) => Buffer.from(await x.blob.arrayBuffer())),
  );
  a.deepEqual(one, two);
  a.ok(!two.includes("local-input-do-not-include"));
  a.ok(dirty());
  w.URL.createObjectURL = () => {
    throw Error("no permission");
  };
  click("save");
  a.ok(dirty());
  a.ok($("notice").classList.contains("error"));
});
test("reject bad selections, oversized files and invalid UTF-8 before replacing a draft", async (t) => {
  const { open, edit, $, dirty } = start(t);
  let reads = 0;
  const skip = (name) => ({
    name,
    size: 64001,
    arrayBuffer: () => {
      reads++;
      throw Error();
    },
  });
  edit("title", "当前草稿");
  for (const list of [
    [skip("real.sqlite")],
    [skip("x.route.json")],
    Array(42).fill(skip("x.route.json")),
    [fixture("suite (1).json", "{}")],
    [fixture("x.route.json", [0xff, 0xfe, 0x00])],
    [fixture("x.route.json", "{}")],
    [fixture("x.route.json", "\uFEFF\uFEFF" + files[0].text)],
    incoming([files[3]]),
    incoming([files[0], files[0]]),
  ]) {
    await open(list);
    a.match($("notice").textContent, /未替换/);
    a.equal($("title").value, "当前草稿");
    a.ok(!$("decision").open && dirty());
  }
  a.equal(reads, 0);
});
test("an import may be cancelled or confirmed; replacing clears prior history", async (t) => {
  const { open, edit, click, $, dirty, d } = start(t);
  edit("title", "当前草稿");
  await open(incoming());
  a.equal(d.activeElement.id, "cancel");
  click("cancel");
  a.equal($("title").value, "当前草稿");
  await open(incoming([files[0]]));
  click("confirm");
  a.ok(!$("decision").open);
  a.ok($("undo").disabled && $("remove").disabled && !dirty());
  a.equal($("total").textContent, "1 步");
  a.ok($("save").disabled);
  click("restart");
  a.ok($("decision").open);
  click("confirm");
  a.equal($("total").textContent, "4 步");
  a.ok(!$("save").disabled);
});
test("discard an asynchronous file read overtaken by a keystroke or newer import", async (t) => {
  const { open, edit, $, click } = start(t);
  let done;
  const pending = () =>
    open([
      {
        ...incoming()[0],
        arrayBuffer: () =>
          new Promise((r) => {
            done = r;
          }),
      },
    ]);
  await pending();
  edit("title", "保留输入");
  done(await incoming()[0].arrayBuffer());
  await pause();
  a.equal($("title").value, "保留输入");
  a.ok(!$("decision").open);
  click("undo");
  await pending();
  await open(incoming([files[2]]));
  done(await incoming()[0].arrayBuffer());
  await pause();
  a.equal($("route").textContent, "GET /bins");
});
test("import exact demo, navigate in both directions and return focus to list", async (t) => {
  const { open, click, $, d, preview } = start(t);
  const data = incoming();
  data[0] = fixture(files[0].name, "\uFEFF" + files[0].text);
  await open(data);
  a.equal($("tag").textContent, "本地文件");
  a.ok($("prev").disabled);
  click("next");
  a.equal($("caseTitle").textContent, "用例 02");
  click("list");
  a.equal(d.activeElement.id, "pick-1");
  d.querySelector("#flow button").click();
  a.equal($("caseTitle").textContent, "用例 01");
  click("next");
  click("next");
  click("next");
  a.ok($("next").disabled);
  click("prev");
  a.equal($("caseTitle").textContent, "用例 03");
  a.deepEqual(preview(), JSON.parse(files[3].text));
  click("help");
  a.equal(d.activeElement.id, "guideTitle");
  click("closeHelp");
  a.equal(d.activeElement.id, "help");
});
