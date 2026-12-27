"use strict";

// Strict local interchange. Keep number lexemes so 007 (text), 7, 7.0 and large IDs stay distinct.
const RouteList = (() => {
  const KB = 1024;
  const byteCount = (s) => new TextEncoder().encode(s).length;
  const requireOK = (ok, reason) => {
    if (!ok) throw new Error(reason);
  };
  const keywords = new Set(
    (
      "False None True and as assert async await break class continue def del elif else except finally " +
      "for from global if import in is lambda nonlocal not or pass raise return try while with yield"
    ).split(" "),
  );
  const name = (s) => typeof s === "string" && /^[A-Za-z][A-Za-z0-9_]{0,47}$/.test(s) && !keywords.has(s);
  const text = (s, limit, empty = false) =>
    typeof s === "string" &&
    (empty || s !== "") &&
    s.length <= limit &&
    !/[\x00-\x1f\x7f-\x9f\ud800-\udfff]/u.test(s);
  const record = (o) =>
    o !== null && typeof o === "object" && !Array.isArray(o) && !(o instanceof Literal);
  const owns = (obj, k) => Object.prototype.hasOwnProperty.call(obj, k);
  const numberPattern = /^-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[Ee][+-]?\d+)?$/;
  function decimal(s) {
    if (typeof s !== "string" || s.length > 256 || !numberPattern.test(s)) return false;
    if (!s.match(/[Ee.]/)) return true;
    const n = Number(s);
    return Number.isFinite(n) && (n !== 0 || !/[1-9]/.test(s.split(/[Ee]/)[0]));
  }
  class Literal {
    constructor(source) {
      requireOK(decimal(source), "数字无效或超出范围。");
      this.raw = source;
    }
  }
  const encode = (o, depth = 0) => {
    if (o instanceof Literal) return o.raw;
    if (typeof o !== "object" || o === null) return JSON.stringify(o);
    const array = Array.isArray(o),
      pad = "  ".repeat(depth);
    const parts = Object.entries(o).map(
      ([k, v]) => pad + "  " + (array ? "" : JSON.stringify(k) + ": ") + encode(v, depth + 1),
    );
    return (
      (array ? "[" : "{") +
      (parts.length ? "\n" + parts.join(",\n") + "\n" + pad : "") +
      (array ? "]" : "}")
    );
  };

  // Reject duplicate names before object construction. JSON.parse alone would keep just the last.
  function readJSON(input) {
    const s = input.replace(/^\uFEFF/, "");
    const ws = /[\x20\t\r\n]*/y;
    const quoted = /"(?:[^\x00-\x1f"\\]|\\(?:["\\/bfnrt]|u[\da-fA-F]{4}))*"/y;
    const atom = /true|false|null|-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[Ee][+-]?\d+)?/y;
    let at = 0,
      count = 0;
    function take(rx) {
      rx.lastIndex = at;
      const m = rx.exec(s);
      requireOK(m, "JSON 语法有误。");
      at = rx.lastIndex;
      return m[0];
    }
    function string() {
      const val = JSON.parse(take(quoted));
      requireOK(!/[\ud800-\udfff]/u.test(val), "文本中有不完整的字符。");
      return val;
    }
    function value(depth) {
      requireOK(++count <= 120000 && depth <= 24, "JSON 过大或嵌套过深。");
      take(ws);
      const mark = s[at];
      if (mark === '"') return string();
      if (mark !== "{" && mark !== "[") {
        const word = take(atom);
        return /^[-0-9]/.test(word) ? new Literal(word) : JSON.parse(word);
      }
      const array = mark === "[",
        end = array ? "]" : "}",
        out = array ? [] : Object.create(null);
      at++;
      take(ws);
      if (s[at] !== end)
        for (;;) {
          if (array) out.push(value(depth + 1));
          else {
            const k = string();
            requireOK(!owns(out, k), "JSON 出现重复键，请先处理再打开。");
            take(ws);
            requireOK(s[at++] === ":", "JSON 字段缺少冒号。");
            out[k] = value(depth + 1);
          }
          take(ws);
          if (s[at] === end) break;
          requireOK(s[at++] === ",", "JSON 字段之间缺少逗号。");
          take(ws);
        }
      at++;
      return out;
    }
    const root = value(0);
    take(ws);
    requireOK(at === s.length, "只接受一份完整的 JSON。");
    return root;
  }

  function keys(o, required, optional = []) {
    const allowed = new Set([...required, ...optional]);
    requireOK(
      record(o) && required.every((k) => owns(o, k)) && Object.keys(o).every((k) => allowed.has(k)),
      "字段缺失或有不支持的键。",
    );
  }
  function plan(file) {
    const p = readJSON(file.text);
    keys(p, ["format", "table", "class", "method", "path", "many", "inputs", "outputs"], ["layout"]);
    requireOK(
      p.format === "route-canvas/1" && typeof p.many === "boolean",
      "需要 Route Canvas 路由方案。",
    );
    requireOK(
      text(p.table, 128) && name(p.class) && name(p.method) && p.class !== p.method,
      "表名、类名或方法名不符合要求。",
    );
    requireOK(
      text(p.path, 100) && /^\/[a-zA-Z0-9_-]+(?:\/[a-zA-Z0-9_-]+)*$/.test(p.path),
      "路径格式不对。",
    );
    for (const [items, input] of [
      [p.inputs, true],
      [p.outputs, false],
    ]) {
      const columns = new Set(),
        names = new Set();
      requireOK(
        Array.isArray(items) && items.length && items.length <= (input ? 8 : 24),
        "字段数不符合要求。",
      );
      for (const item of items) {
        keys(item, input ? ["column", "key", "operator"] : ["column", "key"]);
        requireOK(text(item.column, 128) && name(item.key), "字段名不符合要求。");
        requireOK(!input || ["=", "!=", ">", ">=", "<", "<="].includes(item.operator), "比较符号无效。");
        requireOK(!columns.has(item.column) && !names.has(item.key.toLowerCase()), "列名或别名有重复。");
        columns.add(item.column);
        names.add(item.key.toLowerCase());
      }
    }
    // Ignore viewport and layout settings. Never carry a plan's extra metadata into the suite.
    return {
      file: file.name,
      path: p.path,
      many: p.many,
      table: p.table,
      method: p.method,
      model: p.class,
      inputs: p.inputs,
      outputs: p.outputs,
    };
  }

  function constant(v, expected) {
    if (v instanceof Literal) return { kind: "number", value: v.raw };
    if (typeof v === "string") return { kind: v === "" ? "empty" : "text", value: v };
    if (expected && (v === null || typeof v === "boolean")) return { kind: String(v), value: "" };
    throw new Error("请使用简单值，或改用有效的上游引用。");
  }
  function literal(field, expected) {
    if (field.kind === "number") return new Literal(field.value);
    if (field.kind === "empty") return "";
    if (expected && ["true", "false", "null"].includes(field.kind)) return JSON.parse(field.kind);
    requireOK(
      field.kind === "text" && text(field.value, expected ? 2048 : 512),
      field.value === ""
        ? "请填值。需要空文本时选择「空串」。"
        : "请用不超过 " + (expected ? 2048 : 512) + " 个字符的单行文本，去掉控制字符。",
    );
    return field.value;
  }

  function unpackCase(raw, routes) {
    keys(raw, ["id", "route", "params", "expect"], ["title"]);
    requireOK(name(raw.id) && name(raw.route) && owns(routes, raw.route), "用例编号或路由无效。");
    if (owns(raw, "title")) requireOK(text(raw.title, 68), "标题应为 1 至 68 个字符。");
    const p = routes[raw.route],
      e = raw.expect;
    keys(
      raw.params,
      p.inputs.map((x) => x.key),
    );
    const params = Object.fromEntries(
      p.inputs.map(({ key }) => {
        const v = raw.params[key];
        if (!record(v)) return [key, constant(v, false)];
        keys(v, ["from", "at"]);
        requireOK(name(v.from) && text(v.at, 256), "引用格式有误。");
        return [key, { kind: "link", from: v.from, at: v.at }];
      }),
    );
    keys(e, ["status"], ["equals", "count", "hasMore"]);
    const status = e.status instanceof Literal ? e.status.raw : "";
    requireOK(["200", "404", "409"].includes(status), "只支持 200、404、409 状态。");
    requireOK(
      status === "200" || (Object.keys(e).length === 1 && !p.many),
      "列表只支持 200。非成功响应只可检查状态。",
    );
    const rules = [];
    if (owns(e, "equals")) {
      requireOK(record(e.equals) && Object.keys(e.equals).length > 0, "字段断言不能为空。");
      for (const [at, v] of Object.entries(e.equals)) rules.push({ at, ...constant(v, true) });
    }
    if (owns(e, "count")) requireOK(p.many && e.count instanceof Literal, "列表行数无效。");
    if (owns(e, "hasMore")) requireOK(p.many && typeof e.hasMore === "boolean", "更多标记须为布尔值。");
    return {
      id: raw.id,
      title: raw.title || "",
      route: raw.route,
      params,
      status,
      rules,
      count: owns(e, "count") ? e.count.raw : "",
      more: owns(e, "hasMore") ? String(e.hasMore) : "",
    };
  }

  const outputPath = (p, key, row = 0) => (p.many ? "/items/" + row + "/" + key : "/" + key);
  function decodePath(plan, at, count, manyFlag = false) {
    if (plan.many && manyFlag && at === "/hasMore") return { key: "hasMore", row: null };
    const match =
      typeof at === "string" &&
      (plan.many ? /^\/items\/(0|[1-9]\d?)\/([^/]+)$/.exec(at) : /^\/([^/]+)$/.exec(at));
    requireOK(match && plan.outputs.some((o) => o.key === match.at(-1)), "找不到可用的返回字段。");
    const row = plan.many ? Number(match[1]) : null;
    if (row !== null) {
      requireOK(row < 50, "只可选择列表的前 50 行。");
      if (count !== "") requireOK(row < Number(count), "所选行超出了预期的列表行数。");
    }
    return { key: match.at(-1), row };
  }
  function validate(doc) {
    const issues = [],
      previous = new Map();
    const output = { format: "route-check/1", plans: {}, cases: [] };
    const names = Object.keys(doc.routes);
    for (const id of names) output.plans[id] = doc.routes[id].file;
    let links = 0;
    function inspect(i, field, work) {
      let target = "";
      try {
        return work((control) => {
          target = control;
        });
      } catch (e) {
        issues.push({ index: i, field, target, reason: e.message });
        return undefined;
      }
    }
    if (!doc.cases.length || doc.cases.length > 300 || !names.length || names.length > 40)
      issues.push({ index: -1, field: "size", reason: "应有 1 至 40 个方案、1 至 300 条用例。" });
    doc.cases.forEach((c, index) => {
      const add = (field, reason) => issues.push({ index, field, reason });
      const check = (field, fn) => inspect(index, field, fn);
      if (!name(c.id) || previous.has(c.id)) add("title", "用例编号无效或重复。");
      if (!text(c.title, 68, true)) add("title", "标题最多 68 个字符，请去掉控制字符。");
      const route = doc.routes[c.route];
      const item = { id: c.id };
      if (c.title !== "") item.title = c.title;
      item.route = c.route;
      item.params = Object.fromEntries(
        route.inputs.map(({ key }) => {
          const data = c.params[key];
          const value = check("in-" + key, (target) => {
            if (data.kind !== "link") return literal(data, false);
            const source = previous.get(data.from);
            requireOK(source, "请选择排在本步之前的用例。");
            requireOK(source.status === "200", "上游没有成功响应，请改用其他来源。");
            const upstream = doc.routes[source.route];
            target(upstream.many ? "row" : "path");
            decodePath(upstream, data.at, source.count);
            target("path");
            const rule = source.rules.find((r) => r.at === data.at);
            if (rule)
              requireOK(
                !["true", "false", "null"].includes(rule.kind),
                "上游此字段预期是布尔值或 null，无法作为请求参数。",
              );
            if (rule && rule.kind === "text" && rule.value.length > 512)
              throw new Error("上游文本超过请求参数上限。");
            links++;
            return { from: data.from, at: data.at };
          });
          return [key, value];
        }),
      );
      const expect = (item.expect = { status: Number(c.status) });
      if (!["200", "404", "409"].includes(c.status) || (route.many && c.status !== "200"))
        add("status", "返回状态不适用于这个方案。");
      if (c.status === "200") {
        if (route.many && c.count !== "") {
          if (!/^(?:0|[1-9]|[1-4][0-9]|50)$/.test(c.count)) add("count", "行数应为 0 至 50 的整数。");
          else expect.count = Number(c.count);
        }
        if (route.many && c.more !== "") {
          if (!["true", "false"].includes(c.more)) add("more", "请选择是否有更多行。");
          else expect.hasMore = c.more === "true";
          if (expect.hasMore && c.count !== "" && expect.count !== 50)
            add("more", "有更多结果时，第一页应返回 50 行。");
        }
        if (c.rules.length > 30) add("rules", "每条用例最多有 30 项字段断言。");
        if (c.rules.length) expect.equals = Object.create(null);
        const seen = new Set();
        c.rules.forEach((rule, n) => {
          check("rule-" + n, (target) => {
            target(route.many && rule.at !== "/hasMore" ? "row" : "path");
            const path = decodePath(route, rule.at, c.count, true);
            target("path");
            requireOK(!seen.has(rule.at), "这个字段已检查过，请换一项或移除重复断言。");
            seen.add(rule.at);
            target("value");
            const val = literal(rule, true);
            target("kind");
            if (route.many && path.row === null)
              requireOK(
                typeof val === "boolean" &&
                  (c.more === "" || val === expect.hasMore) &&
                  (!val || c.count === "" || c.count === "50"),
                "hasMore 应为布尔值，且与行数及列表选项一致。",
              );
            expect.equals[rule.at] = val;
          });
        });
      }
      output.cases.push(item);
      previous.set(c.id, c);
    });
    let json = "";
    if (!issues.length) {
      json = encode(output) + "\n";
      if (byteCount(json) > 1024 * KB) {
        issues.push({ index: -1, field: "size", reason: "清单超过 1 MiB，请拆成较小的清单。" });
        json = "";
      }
    }
    return { issues, links, json };
  }

  function blank(doc, route, id) {
    return {
      id,
      route,
      title: doc.routes[route].method,
      status: "200",
      count: "",
      more: "",
      rules: [],
      params: Object.fromEntries(
        doc.routes[route].inputs.map(({ key }) => [key, { kind: "text", value: "" }]),
      ),
    };
  }
  function open(files) {
    requireOK(
      Array.isArray(files) && files.length && files.length <= 41,
      "请一起打开 1 至 40 份 .route.json，可同时附带一份 suite.json。",
    );
    const supplied = new Map(),
      seen = new Set();
    let suite = null;
    for (const f of files) {
      requireOK(
        f &&
          text(f.name, 255) &&
          !/[\/\\:*?"<>|\u202a-\u202e\u2066-\u2069]/u.test(f.name) &&
          typeof f.text === "string",
        "请检查文件名和编码。",
      );
      const k = f.name.normalize("NFC").toLowerCase();
      requireOK(!seen.has(k), "存在重名文件，请选择同一目录中的一组文件。");
      seen.add(k);
      if (f.name === "suite.json") {
        requireOK(byteCount(f.text) <= 1024 * KB, "suite.json 超出 1 MiB。");
        suite = readJSON(f.text);
        keys(suite, ["format", "plans", "cases"]);
        requireOK(
          suite.format === "route-check/1" && record(suite.plans) && Array.isArray(suite.cases),
          "需要 route-check/1 清单。",
        );
      } else {
        requireOK(f.name.endsWith(".route.json"), "只接受 .route.json 和名为 suite.json 的清单。");
        requireOK(byteCount(f.text) <= 64000, "单份方案不能超过 64,000 字节。");
        try {
          supplied.set(f.name, plan(f));
        } catch (err) {
          throw new Error("第 " + (supplied.size + 1) + " 份方案无法打开。" + err.message);
        }
      }
    }
    requireOK(supplied.size && supplied.size <= 40, "需要一同选择 1 至 40 份 .route.json 方案。");
    const doc = { routes: Object.create(null), cases: [] };
    if (!suite) {
      let i = 0;
      for (const p of supplied.values()) {
        const route = "route" + ++i;
        doc.routes[route] = p;
        doc.cases.push(blank(doc, route, "check" + i));
      }
      return doc;
    }
    const used = new Set();
    requireOK(Object.keys(suite.plans).length <= 40, "最多使用 40 个路由名。");
    for (const [id, path] of Object.entries(suite.plans)) {
      requireOK(
        name(id) && typeof path === "string" && supplied.has(path),
        "请核对清单中的路由名并同时选择所有对应的方案文件。",
      );
      used.add(path);
      doc.routes[id] = supplied.get(path);
    }
    requireOK(used.size === supplied.size, "选中了清单未使用的方案，请只打开所需文件。");
    requireOK(suite.cases.length && suite.cases.length <= 300, "清单需要 1 至 300 条用例。");
    doc.cases = suite.cases.map((obj, n) => {
      try {
        return unpackCase(obj, doc.routes);
      } catch (err) {
        throw new Error("第 " + (n + 1) + " 条用例无法打开。" + err.message);
      }
    });
    const issue = validate(doc).issues[0];
    if (issue)
      throw new Error((issue.index < 0 ? "" : "第 " + (issue.index + 1) + " 条用例。") + issue.reason);
    return doc;
  }

  function dependents(cases, id) {
    return cases.filter((c) => Object.values(c.params).some((v) => v.kind === "link" && v.from === id));
  }
  function orderOK(cases) {
    const seen = new Set();
    return cases.every((c) => {
      if (Object.values(c.params).some((v) => v.kind === "link" && !seen.has(v.from))) return false;
      seen.add(c.id);
      return true;
    });
  }
  function nextId(cases) {
    const used = new Set(cases.map((c) => c.id));
    let i = 1;
    while (used.has("step" + i)) i++;
    return "step" + i;
  }
  return Object.freeze({ open, blank, validate, decodePath, outputPath, orderOK, dependents, nextId });
})();
if (typeof module !== "undefined" && module.exports) module.exports = RouteList;
