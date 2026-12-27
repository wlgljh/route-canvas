"use strict";
const m = RouteList;
const el = (id) => document.getElementById(id);
const make = (tag, text = "", cls = "") => {
  const n = document.createElement(tag);
  if (text !== "") n.textContent = text;
  if (cls) n.className = cls;
  return n;
};
const click = (id, fn) => el(id).addEventListener("click", fn);
const serial = (n) => String(n + 1).padStart(2, "0");
const options = (node, entries, value) => {
  node.replaceChildren(
    ...entries.map(([key, label]) => {
      const opt = make("option", label);
      opt.value = key;
      return opt;
    }),
  );
  node.value = value;
};
const clone = (v) => JSON.parse(JSON.stringify(v));
const focus = (id) => {
  const field = el(id);
  if (field && !field.disabled) field.focus({ preventScroll: true });
};
function jump(node) {
  node.focus({ preventScroll: true });
  node.scrollIntoView?.({ block: "nearest" });
}
const notice = (message = "", failed = false) => {
  el("notice").textContent = message;
  el("notice").classList.toggle("error", failed);
};
let doc = m.open(files),
  active = 1,
  sample = true,
  state;
let undo = [],
  redo = [],
  mergeKey = "",
  revision = 0,
  counter = 0,
  saved = 0;
let copyTicket = 0,
  importTicket = 0;
const labels = new Map();
const current = () => doc.cases[active];
const routeFor = (c) => doc.routes[c.route];
const titleOf = (c) => c.title.trim() || c.id;
const present = (c) => serial(doc.cases.indexOf(c)) + "　" + titleOf(c);
const dirty = () => revision !== saved;
const take = () => ({ active, revision, data: JSON.stringify(doc.cases) });
function remember(stack, entry) {
  stack.push(entry);
  let bytes = 0;
  for (let i = stack.length - 1; i >= 0; --i) {
    bytes += stack[i].data.length * 2;
    if ((stack.length - i > 32 || bytes > 6 * 1024 * 1024) && i < stack.length - 1) {
      stack.splice(0, i + 1);
      break;
    }
  }
}
function invalidate() {
  copyTicket++;
  importTicket++;
  el("copyNotice").textContent = "";
  notice();
}
function history(from, to) {
  if (!from.length) return;
  remember(to, take());
  const item = from.pop();
  doc.cases = JSON.parse(item.data);
  revision = item.revision;
  active = item.active;
  mergeKey = "";
  invalidate();
  render();
  jump(el("caseTitle"));
}
function change(work, target = "", typing = false) {
  if (!typing || mergeKey !== target) remember(undo, take());
  redo = [];
  mergeKey = typing ? target : "";
  revision = ++counter;
  invalidate();
  work();
  if (typing) {
    refresh();
    return;
  }
  render();
  if (target) focus(target);
}
function selectCase(index, jumpTo = true) {
  mergeKey = "";
  active = index;
  render();
  if (jumpTo) {
    jump(el("caseTitle"));
  }
}
function button(title, fn, cls = "") {
  const b = make("button", title, cls);
  b.type = "button";
  b.addEventListener("click", fn);
  return b;
}
function control(tag, id, label, cls) {
  const node = make(tag, "", cls);
  node.id = id;
  node.setAttribute("aria-label", label);
  return node;
}
function select(id, label, list, value, apply, cls = "") {
  const field = control("select", id, label, cls);
  options(field, list, value);
  field.addEventListener("change", () => change(() => apply(field.value), id));
  return field;
}
function bindText(node, apply) {
  node.addEventListener("input", () => change(() => apply(node.value), node.id, true));
  node.addEventListener("blur", () => {
    mergeKey = "";
  });
}
function mark(parent, field, id) {
  const msg = make("p", "", "issue");
  msg.id = "error-" + field;
  msg.hidden = true;
  parent.append(msg);
  labels.set(field, { msg, id, original: id });
}
const types = [
  ["text", "文本"],
  ["number", "数字"],
  ["empty", "空串"],
];
const special = [
  ["null", "null"],
  ["true", "true"],
  ["false", "false"],
];
const rowList = Array.from({ length: 50 }, (_, i) => [String(i), "第 " + (i + 1) + " 行"]);
const column = (p, row, key) => m.outputPath(p, key, row ?? 0);
function pathPicker(parent, field, p, val, label, flag = false) {
  let pick;
  try {
    pick = m.decodePath(p, val.at, "", flag);
  } catch {
    pick = { key: "", row: 0 };
  }
  const extra = flag && p.many && pick.row === null;
  if (p.many && !extra) {
    parent.append(
      select(
        field + "-row",
        label + "所在行",
        rowList,
        String(pick.row),
        (i) => {
          val.at = column(p, i, pick.key);
        },
        "row",
      ),
    );
  }
  const choices = p.outputs.map((o) => [o.key, o.key]);
  if (extra) choices.unshift(["", "hasMore（列表）"]);
  if (!pick.key && !extra) choices.unshift(["", "选择返回字段"]);
  parent.append(
    select(
      field + "-path",
      label + "返回字段",
      choices,
      extra ? "" : pick.key,
      (key) => {
        val.at = extra && !key ? "/hasMore" : column(p, pick.row, key);
      },
      "mono",
    ),
  );
}
function usable(c) {
  return c.status === "200" && c.count !== "0";
}
function sourceOptions() {
  return doc.cases.slice(0, active).filter(usable);
}
function setSource(data, c) {
  data.from = c.id;
  const route = routeFor(c);
  data.at = m.outputPath(route, route.outputs[0].key);
}
function kindPicker(id, label, data, test) {
  const list = test ? [...types, ...special] : types.slice();
  const sources = test ? [] : sourceOptions();
  if (!test && (sources.length || data.kind === "link")) list.push(["link", "引用"]);
  return select(id + "-kind", label + "取值方式", list, data.kind, (kind) => {
    const old = data.kind;
    data.kind = kind;
    if (kind === "link") {
      if (sources.length) setSource(data, sources[0]);
      else data.kind = old;
    } else if (data.value === undefined) data.value = "";
  });
}
function valueEditor(id, human, data, limit) {
  if (data.kind === "link") return make("code", "↓ 选择来源", "fixed");
  if (data.kind === "empty") return make("span", "空文本（0 字符）", "fixed");
  if (data.kind !== "text" && data.kind !== "number") return make("code", data.kind, "fixed");
  const node = control(
    "input",
    id + "-value",
    human + (data.kind === "text" ? "文本值" : "数值"),
    "mono",
  );
  node.type = "text";
  node.autocomplete = "off";
  node.spellcheck = false;
  // Native maxlength would truncate a paste before validation can flag it.
  node.title = data.kind === "number" ? "数字最多 256 个字符" : "文本最多 " + limit + " 个字符";
  node.placeholder = data.kind === "number" ? "如 128 或 128.0" : "输入文本";
  node.value = data.value;
  bindText(node, (v) => {
    data.value = v;
  });
  return node;
}
function paramRow(p) {
  const key = p.key,
    id = "in-" + key,
    data = current().params[key];
  const group = make("div", "", "fieldBlock");
  const row = make("div", "", "param" + (data.kind === "link" ? " connected" : ""));
  const top = make("div", "", "inputLine");
  const name = make("div", "", "paramName");
  name.append(make("code", key), make("span", p.column + " " + p.operator));
  const label = "参数 " + key + " 的";
  top.append(name, kindPicker(id, label, data, false), valueEditor(id, label, data, 512));
  row.append(top);
  let target = elValueTarget(data, id);
  if (data.kind === "link") {
    const prev = doc.cases.slice(0, active);
    const source = prev.find((c) => c.id === data.from);
    const choices = prev.filter((c) => usable(c) || c === source);
    const list = choices.map((c) => [c.id, present(c) + (!usable(c) ? "（无可用行）" : "")]);
    if (!source) list.unshift(["", "选择来源"]);
    const to = make("div", "", "linkTo");
    const from = make("div");
    from.append(
      make("span", "来源用例"),
      select(id + "-from", label + "来源用例", list, source?.id || "", (v) => {
        const next = choices.find((c) => c.id === v);
        if (next) setSource(data, next);
      }),
    );
    const at = make("div");
    at.append(make("span", "传给 " + key + " 的字段"));
    const pick = make("div", "", "pick");
    if (source) pathPicker(pick, id, routeFor(source), data, label);
    at.append(pick);
    to.append(from, at);
    row.append(to);
    target = id + "-from";
  }
  group.append(row);
  mark(group, id, target);
  return group;
}
function elValueTarget(data, id) {
  return id + (data.kind === "text" || data.kind === "number" ? "-value" : "-kind");
}
function ruleRow(rule, n) {
  const route = routeFor(current()),
    id = "rule-" + n,
    human = "第 " + (n + 1) + " 项预期的";
  const block = make("div", "", "ruleBlock");
  const row = make("div", "", "rule" + (route.many ? " listRule" : ""));
  const field = make("div", "", "rulePath");
  pathPicker(field, id, route, rule, human, true);
  const remove = button("×", () => change(() => current().rules.splice(n, 1), "addRule"), "removeField");
  remove.setAttribute("aria-label", "移除第 " + (n + 1) + " 项字段检查");
  remove.title = "移除字段检查";
  row.append(field, kindPicker(id, human, rule, true), valueEditor(id, human, rule, 2048), remove);
  block.append(row);
  mark(
    block,
    id,
    rule.value === "" && ["text", "number"].includes(rule.kind) ? id + "-value" : id + "-path",
  );
  return block;
}

function drawFlow() {
  const node = el("flow");
  node.replaceChildren();
  const refs = Object.entries(current().params).filter(([, v]) => v.kind === "link");
  const children = m.dependents(doc.cases, current().id);
  if (!refs.length && !children.length) {
    node.hidden = true;
    return;
  }
  node.hidden = false;
  if (refs.length) node.append(make("p", "当前参数从哪里来", "flowLabel"));
  for (const [key, link] of refs) {
    const i = doc.cases.findIndex((c) => c.id === link.from);
    if (i === -1) continue;
    const box = make("div", "", "flow");
    const target = button(present(doc.cases[i]), () => selectCase(i));
    target.setAttribute("aria-label", "转到来源用例 " + present(doc.cases[i]));
    box.append(target, make("code", link.at + " → " + key));
    node.append(box);
  }
  if (children.length) {
    const label = make("p", "由以下用例引用", "flowLabel");
    node.append(label);
    for (const c of children.slice(0, 4)) {
      const box = make("div", "", "flow");
      box.append(button(present(c), () => selectCase(doc.cases.indexOf(c))));
      node.append(box);
    }
    if (children.length > 4)
      node.append(make("p", "另有 " + (children.length - 4) + " 条引用。", "flowLabel"));
  }
}
let alarms = [];
function drawRail() {
  const rail = el("cases");
  const pos = rail.scrollTop;
  rail.replaceChildren(
    ...doc.cases.map((c, i) => {
      const li = make("li");
      const b = button("", () => selectCase(i), "case");
      b.id = "pick-" + i;
      if (i === active) b.setAttribute("aria-current", "step");
      const head = make("span", "", "stepHeading");
      head.append(make("span", serial(i), "num"), make("strong", titleOf(c)));
      const sub = make("span", "", "stepMeta");
      sub.append(make("span", routeFor(c).path + " · " + c.status), make("strong"));
      b.append(head, sub);
      li.append(b);
      return li;
    }),
  );
  alarms = Array.from(rail.querySelectorAll(".stepMeta strong"));
  rail.scrollTop = pos;
  const selected = el("pick-" + active);
  if (rail.clientHeight) {
    const top = selected.getBoundingClientRect().top - rail.getBoundingClientRect().top;
    if (top < 0) rail.scrollTop += top - 3;
    else if (top + selected.offsetHeight > rail.clientHeight)
      rail.scrollTop += top + selected.offsetHeight - rail.clientHeight + 4;
  }
}
function arranged(delta) {
  const rows = doc.cases.slice();
  rows.splice(active + delta, 0, rows.splice(active, 1)[0]);
  return rows;
}
function available() {
  const cases = doc.cases;
  el("prev").disabled = active === 0;
  el("next").disabled = active === cases.length - 1;
  const blocked = m.dependents(cases, current().id);
  const up = active > 0 && !m.orderOK(arranged(-1));
  const down = active < cases.length - 1 && !m.orderOK(arranged(1));
  el("up").disabled = active === 0 || up;
  el("down").disabled = active === cases.length - 1 || down;
  el("add").disabled = el("duplicate").disabled = cases.length >= 300;
  el("remove").disabled = blocked.length > 0 || cases.length === 1;
  const notes = [];
  if (up || down) notes.push("来源必须排在引用它的用例前面。");
  if (blocked.length) notes.push("本步被 " + blocked.length + " 条用例引用，解除引用后可删除。");
  if (cases.length === 1) notes.push("至少保留一条用例。");
  if (cases.length >= 300) notes.push("每份清单最多 300 条用例。");
  el("orderNote").hidden = notes.length === 0;
  el("orderNote").textContent = notes.join("");
}
function refresh() {
  state = m.validate(doc);
  const issues = state.issues,
    counts = new Map();
  for (const i of issues) counts.set(i.index, (counts.get(i.index) || 0) + 1);
  const error = issues[0];
  el("save").disabled = el("save").hidden = Boolean(error);
  el("locate").hidden = !error;
  el("locate").textContent = error && error.index < 0 ? "查看限制" : "定位问题";
  el("exportBelow").disabled = el("exportBelow").hidden = Boolean(error);
  el("preview").disabled = Boolean(error);
  el("undo").disabled = !undo.length;
  el("redo").disabled = !redo.length;
  el("brief").textContent = !sample
    ? "已打开 " + Object.keys(doc.routes).length + " 份方案。编辑不会改写原文件。"
    : dirty() || revision
      ? "正在编辑样例。下载的原始样例不含你的改动。"
      : "先用编号 007 找到仓库，再查同仓的继电器。";
  el("dirty").textContent = dirty() ? "未导出" : revision ? "已请求导出" : "";
  el("statusTitle").textContent = error ? issues.length + " 处待改" : "格式通过";
  el("statusTitle").closest(".review").classList.toggle("failing", !!error);
  const detail = error
    ? (error.index < 0 ? "" : "第 " + (error.index + 1) + " 步 · ") + error.reason
    : doc.cases.length + " 条用例 · " + state.links + " 处参数引用";
  if (el("statusDetail").textContent !== detail) el("statusDetail").textContent = detail;
  el("firstError").hidden = !error || error.index < 0;
  el("total").textContent = doc.cases.length + " 步";
  const heading = el("pick-" + active).querySelector(".stepHeading strong");
  if (heading.textContent !== titleOf(current())) heading.textContent = titleOf(current());
  for (const [i, alarm] of alarms.entries()) {
    const message = counts.has(i) ? counts.get(i) + " 处待改" : "";
    if (alarm.textContent !== message) alarm.textContent = message;
  }
  for (const [key, label] of labels) {
    const invalid = issues.find((e) => e.index === active && e.field === key);
    const msg = label.msg;
    const requested = invalid?.target && key + "-" + invalid.target;
    const id = requested && el(requested) ? requested : label.original;
    if (label.id !== id) {
      el(label.id)?.removeAttribute("aria-invalid");
      el(label.id)?.removeAttribute("aria-describedby");
      label.id = id;
    }
    const control = el(id);
    msg.hidden = !invalid;
    msg.textContent = invalid?.reason || "";
    if (!control) continue;
    if (invalid) {
      control.setAttribute("aria-invalid", "true");
      control.setAttribute("aria-describedby", msg.id);
    } else {
      control.removeAttribute("aria-invalid");
      control.removeAttribute("aria-describedby");
    }
  }
  if (error && !el("source").hidden) showSource(false);
  const exposed = el("source").hidden ? "" : state.json;
  if (el("output").value !== exposed) el("output").value = exposed;
}
function render() {
  const c = current(),
    p = routeFor(c);
  labels.clear();
  for (const old of el("editor").querySelectorAll(".issue")) old.remove();
  el("tag").textContent = sample ? "双仓样例" : "本地文件";
  el("restart").textContent = sample ? "重置样例" : "打开双仓样例";
  el("caseTitle").textContent = "用例 " + serial(active);
  el("title").value = c.title;
  el("route").textContent = "GET " + p.path;
  el("method").textContent = p.model + "." + p.method;
  el("mode").textContent = p.many ? "列表" : "单条";
  el("table").textContent = p.table;
  mark(el("title").parentElement, "title", "title");
  el("params").replaceChildren(...p.inputs.map(paramRow));
  const statuses = [["200", "200 · 成功"]];
  if (!p.many) statuses.push(["404", "404 · 未找到"], ["409", "409 · 不唯一"]);
  options(el("status"), statuses, c.status);
  el("status").disabled = p.many;
  el("expect").hidden = c.status !== "200";
  el("statusNote").hidden = c.status === "200";
  el("statusNote").textContent =
    c.status === "200"
      ? ""
      : "本步只检查状态码。" + (c.rules.length ? "已有的字段检查暂时保留在编辑器中，不会导出。" : "");
  el("listOptions").hidden = !p.many;
  options(
    el("count"),
    [["", "不限"], ...Array.from({ length: 51 }, (_, n) => [String(n), n + " 行"])],
    c.count,
  );
  options(
    el("more"),
    [
      ["", "不限"],
      ["true", "还有"],
      ["false", "没有"],
    ],
    c.more,
  );
  mark(el("count").parentElement, "count", "count");
  mark(el("more").parentElement, "more", "more");
  el("rules").replaceChildren(...(c.status === "200" ? c.rules.map(ruleRow) : []));
  el("addRule").disabled = !newPath();
  el("addRule").textContent = !el("addRule").disabled
    ? "＋ 检查返回字段"
    : c.rules.length === 30
      ? "已达 30 项检查"
      : p.many && c.count === "0"
        ? "预期列表为空"
        : "字段已全部选择";
  const routes = Object.entries(doc.routes);
  const selected = el("choose").value;
  options(
    el("choose"),
    routes.map(([id, r]) => [id, r.path + " · " + r.method]),
    doc.routes[selected] ? selected : c.route,
  );
  el("fileCount").textContent = routes.length + " 个";
  el("fileList").replaceChildren(
    ...routes.map(([id, r]) => {
      const item = make("li");
      item.append(make("code", r.file), make("span", id + " · " + r.path));
      return item;
    }),
  );
  drawRail();
  drawFlow();
  available();
  refresh();
}
function newPath() {
  const c = current(),
    p = routeFor(c);
  if (c.rules.length >= 30 || c.status !== "200") return "";
  const used = new Set(c.rules.map((r) => r.at));
  const size = p.many ? (c.count === "" ? 50 : Number(c.count)) : 1;
  for (let i = 0; i < size; i++) {
    for (const field of p.outputs) {
      const at = m.outputPath(p, field.key, i);
      if (!used.has(at)) return at;
    }
  }
  return "";
}

function showSource(on) {
  el("source").hidden = !on;
  el("output").value = on ? state.json : "";
  if (!on) {
    copyTicket++;
    el("copyNotice").textContent = "";
  }
  el("preview").setAttribute("aria-expanded", String(on));
  el("preview").textContent = on ? "收起 suite.json" : "预览 suite.json";
  if (on) jump(el("sourceTitle"));
}
let pending = null;
function decide(title, detail, label, done) {
  const d = el("decision");
  el("confirmTitle").textContent = title;
  el("confirmDetail").textContent = detail;
  el("confirm").textContent = label;
  pending = done;
  if (typeof d.showModal === "function") d.showModal();
  else d.setAttribute("open", "");
  el("cancel").focus();
}
function endDecision(agree) {
  const action = pending;
  pending = null;
  const d = el("decision");
  if (typeof d.close === "function") d.close();
  else d.removeAttribute("open");
  if (agree && action) action();
}
click("confirm", () => endDecision(true));
click("cancel", () => endDecision(false));
el("decision").addEventListener("cancel", () => {
  pending = null;
});

function replace(next, demo) {
  const load = () => {
    invalidate();
    undo = [];
    redo = [];
    revision = saved = 0;
    mergeKey = "";
    doc = next;
    active = demo ? 1 : 0;
    sample = demo;
    el("choose").replaceChildren();
    showSource(false);
    render();
    notice(demo ? "已打开原始样例。" : "文件已在本机打开，原文件没有改动。");
    jump(el("caseTitle"));
  };
  if (dirty() || (!sample && demo)) {
    decide("替换当前清单？", "此操作会清空本页的编辑历史。未导出的改动无法找回。", "替换清单", load);
  } else load();
}
click("restart", () => replace(m.open(files), true));
click("open", () => el("picker").click());
el("picker").addEventListener("change", async () => {
  const list = [...el("picker").files];
  el("picker").value = "";
  if (!list.length) return;
  const ticket = ++importTicket;
  notice("正在本机检查文件…");
  try {
    if (list.length > 41) throw new Error("单次最多选择 40 份方案和 suite.json。");
    const incoming = [];
    for (const file of list) {
      if (/^suite\s*\(\d+\)\.json$/i.test(file.name))
        throw new Error("浏览器给文件加了序号。请先在新目录中改回 suite.json，再与方案一起打开。");
      const limit = file.name === "suite.json" ? 1048576 : 64000;
      if (!file.name.endsWith(".route.json") && file.name !== "suite.json")
        throw new Error("请选择 .route.json 和可选的 suite.json，请勿选择数据库。");
      if (file.size > limit) throw new Error("文件过大。每份方案限 64,000 字节，清单限 1 MiB。");
      let text;
      try {
        text = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true }).decode(
          await file.arrayBuffer(),
        );
      } catch {
        throw new Error("无法读取文件，请检查它是否为 UTF-8 文本。");
      }
      if (ticket !== importTicket) return;
      incoming.push({ name: file.name, text });
    }
    const next = m.open(incoming);
    notice();
    replace(next, false);
  } catch (err) {
    if (ticket === importTicket) notice("未替换当前清单。" + err.message, true);
  }
});
function download(body, type, file) {
  const link = make("a");
  let url;
  try {
    url = URL.createObjectURL(new Blob([body], { type }));
    link.href = url;
    link.download = file;
    document.body.append(link);
    link.click();
    return true;
  } catch {
    notice("无法请求下载，请检查浏览器权限。清单也可以在预览区复制。", true);
    return false;
  } finally {
    link.remove();
    if (url) setTimeout(() => URL.revokeObjectURL(url), 60000);
  }
}
function save() {
  const { json, issues } = m.validate(doc);
  if (!json || issues.length) {
    refresh();
    return;
  }
  if (download(json, "application/json;charset=utf-8", "suite.json")) {
    saved = revision;
    mergeKey = "";
    refresh();
    notice("已请求下载。请确认 suite.json 保存成功，放在对应的 .route.json 方案旁。");
  }
}
click("save", save);
click("exportBelow", save);
click("original", () => {
  const bytes = Uint8Array.from(atob(sampleArchive), (c) => c.charCodeAt(0));
  if (download(bytes, "application/zip", "route-sample.zip"))
    notice("原始样例包含三份方案和一份清单，不含你的编辑。解压到新目录后可选中四个文件一起打开。");
});
click("preview", () => {
  if (state.json) showSource(el("source").hidden);
});
click("closeSource", () => {
  showSource(false);
  jump(el("preview"));
});
click("copy", async () => {
  if (!state.json || el("source").hidden) return;
  const ticket = ++copyTicket;
  const text = state.json;
  try {
    await navigator.clipboard.writeText(text);
    if (ticket === copyTicket) el("copyNotice").textContent = "已复制当前清单，请仅在可信环境中粘贴。";
  } catch {
    if (ticket !== copyTicket || el("source").hidden) return;
    el("output").value = text;
    el("output").focus();
    el("output").select();
    el("copyNotice").textContent = "已选中清单，请手动复制。";
  }
});
function locate() {
  const issue = state.issues[0];
  if (!issue) return;
  if (issue.index < 0) {
    jump(el("statusDetail"));
    return;
  }
  selectCase(issue.index, false);
  const target = labels.get(issue.field);
  const field = (target && el(target.id)) || el("caseTitle");
  jump(field);
  if (field.tagName === "INPUT") field.select();
}
click("firstError", locate);
click("locate", locate);
click("next", () => {
  if (active < doc.cases.length - 1) selectCase(active + 1);
});
click("prev", () => {
  if (active > 0) selectCase(active - 1);
});
click("list", () => jump(el("pick-" + active)));
function help(on) {
  el("guide").hidden = !on;
  el("help").setAttribute("aria-expanded", String(on));
  jump(el(on ? "guideTitle" : "help"));
}
click("help", () => help(el("guide").hidden));
click("closeHelp", () => help(false));
click("undo", () => history(undo, redo));
click("redo", () => history(redo, undo));
click("add", () => {
  if (doc.cases.length >= 300) return;
  change(() => {
    doc.cases.push(m.blank(doc, el("choose").value, m.nextId(doc.cases)));
    active = doc.cases.length - 1;
  });
  jump(el("title"));
});
click("duplicate", () => {
  if (doc.cases.length >= 300) return;
  change(() => {
    const c = clone(current());
    c.id = m.nextId(doc.cases);
    if (c.title && c.title.length <= 63) c.title += " · 副本";
    doc.cases.splice(++active, 0, c);
  });
  jump(el("title"));
});
click("remove", () => {
  if (doc.cases.length <= 1 || m.dependents(doc.cases, current().id).length) return;
  change(() => {
    doc.cases.splice(active, 1);
    active = Math.min(active, doc.cases.length - 1);
  });
  notice("已删除一条用例，可以撤销。");
  jump(el("caseTitle"));
});
for (const [id, delta] of [
  ["up", -1],
  ["down", 1],
]) {
  click(id, () => {
    if (active + delta < 0 || active + delta >= doc.cases.length) return;
    const list = arranged(delta);
    if (!m.orderOK(list)) return;
    change(() => {
      doc.cases = list;
      active += delta;
    });
    jump(el("caseTitle"));
  });
}
bindText(el("title"), (v) => {
  current().title = v;
});
for (const id of ["status", "count", "more"]) {
  el(id).addEventListener("change", () =>
    change(() => {
      current()[id] = el(id).value;
    }, id),
  );
}
click("addRule", () => {
  const at = newPath();
  if (!at) return;
  const n = current().rules.length;
  change(() => current().rules.push({ kind: "text", at, value: "" }));
  jump(el("rule-" + n + "-value"));
});
window.addEventListener("beforeunload", (ev) => {
  if (!dirty()) return;
  ev.preventDefault();
  ev.returnValue = true;
});
if (location.protocol === "file:") el("offline").hidden = true;
render();
