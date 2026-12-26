(() => {
  "use strict";
  const get = (id) => document.getElementById(id);
  const q = JSON.parse(get("snapshots").textContent);
  const whole = "<!doctype html>\n" + document.documentElement.outerHTML;
  const demo = {
    short: [
      "库存少 12 件",
      "B-204 · 上海仓可用量",
      "128",
      "116",
      "−12 件",
      "上海仓少了 12 件，深圳仓还是 42 件。单仓查询没达到预期，双仓列表的行数仍然正确。",
      "relay",
    ],
    hold: [
      "预留多 3 件",
      "B-204 · 上海仓预留量",
      "24",
      "27",
      "+3 件",
      "可用量仍为 128 件。预留量没有设固定值，因此查询和列表都通过了，但报告仍能找出两处变化。",
      "relay",
    ],
    missing: [
      "仓库改名",
      "仓库资料 · 城市字段",
      "上海",
      "浦东",
      "改名",
      "按“上海”查不到仓库代号，依赖它的库存查询被跳过。库存记录还在，可以从双仓列表核对。",
      "shanghai",
    ],
    code: [
      "007 变成 7",
      "散热片 · 零件号",
      "007",
      "7",
      "少两个零",
      "零件号是文本。去掉前导零，原本能查到的编号落空，原本应当查不到的编号反而命中。",
      "zeros",
    ],
    same: [
      "没有改动",
      "B-204 · 上海仓可用量",
      "128",
      "128",
      "无变化",
      "用同一份数据做对照，七项结果都符合预期。试着点开 409 和 404，它们也是需要验证的结果。",
      "duplicate",
    ],
  };
  const titles = {
    shanghai: "查询上海仓代号",
    relay: "按代号查上海库存",
    south: "核对深圳库存",
    duplicate: "跨仓查单条记录",
    list: "查看双仓列表",
    zeros: "查询编号 007",
    miss: "查询编号 7",
  };
  const filterLabels = { all: "全部", changed: "有变化", failed: "未通过" };
  const states = ["通过", "未通过", "已跳过"];
  const pick = () => q[story];
  const report = () => pick().report;
  const matches = (r, f) => f === "all" || (f === "changed" ? r.changes.length > 0 : !r.passed);
  const state = (r) => (r.status === null ? 2 : r.passed ? 0 : 1);
  const subset = () => report().results.filter((r) => matches(r, filter));
  const statusClass = (r) => ["pass", "fail", "skipped"][state(r)];
  const mobile = () => window.matchMedia?.("(max-width: 780px)").matches;
  let story = "short",
    mode = "normal",
    filter = "all",
    selected = "relay";
  const group = (id, choices, data, handler) => {
    Object.entries(choices).forEach(([key, label], i) => {
      const button = document.createElement("button");
      button.type = "button";
      button.dataset[data] = key;
      if (id === "scenarios") {
        const serial = document.createElement("span");
        serial.setAttribute("aria-hidden", "true");
        serial.textContent = String(i + 1).padStart(2, "0");
        button.append(serial);
      }
      button.append(label);
      button.addEventListener("click", () => handler(key));
      get(id).append(button);
    });
  };
  function mark(parent, data, key) {
    for (const b of get(parent).querySelectorAll("button")) {
      b.setAttribute("aria-pressed", String(b.dataset[data] === key));
    }
  }
  function showStory(key) {
    story = key;
    filter = "all";
    selected = demo[key][6];
    const [, item, was, now, delta, text] = demo[key];
    get("item").textContent = item;
    get("was").textContent = was;
    get("now").textContent = now;
    get("delta").textContent = delta;
    get("story-text").textContent = text;
    mark("scenarios", "story", story);
    get("fallback").hidden = true;
    get("copy").value = "";
    showGate();
    showCases();
  }
  function showGate() {
    const { checks, failed, changed, results } = report();
    const skipped = results.filter((r) => r.status === null).length;
    const exit = pick()[mode];
    mark("modes", "mode", mode);
    get("signal").className = exit ? "" : "good";
    get("signal").textContent = exit ? "!" : "✓";
    get("verdict").textContent = exit ? "拦截更新" : "允许通过";
    get("exit").textContent = "exit " + exit;
    const why =
      mode === "strict"
        ? changed
          ? "严格模式会拦截任何变化，即使所有断言都通过。"
          : "严格模式下，断言全部通过，返回值也没有变化。"
        : failed
          ? skipped
            ? "仓库断言失败，依赖查询跳过。两项都计入未通过。"
            : "常规模式检查断言。有结果不符合预期，需先核对。"
          : changed
            ? "断言全部通过。切到严格模式，看看只改预留量的影响。"
            : "所有断言都通过。常规模式允许断言以外的值变动。";
    get("reason").textContent = why;
    get("counts").innerHTML =
      "<span><b>" +
      checks +
      "</b>项查询</span><span><b>" +
      failed +
      "</b>未通过</span><span><b>" +
      changed +
      "</b>有变化</span>";
    get("notice").textContent = [
      demo[story][0],
      mode === "strict" ? "严格模式" : "常规模式",
      get("verdict").textContent,
      failed + " 项未通过",
      changed + " 项有变化",
      why,
    ].join("。");
  }
  function chooseCase(id, jump = false) {
    selected = id;
    if (!subset().some((r) => r.id === id)) filter = "all";
    showCases();
    if (jump || mobile()) {
      get("detail").focus({ preventScroll: true });
      get("detail").scrollIntoView?.({ block: "start" });
    } else get("rows").querySelector("[aria-pressed=true]").focus({ preventScroll: true });
    get("notice").textContent =
      "已打开" + titles[id] + "。" + get("detail").querySelector(".why").textContent;
  }
  function showCases() {
    const cases = subset();
    for (const b of get("filters").querySelectorAll("button")) {
      const key = b.dataset.filter;
      const n = report().results.filter((r) => matches(r, key)).length;
      b.textContent = filterLabels[key] + " " + n;
      b.disabled = !n;
    }
    mark("filters", "filter", filter);
    if (!cases.some((r) => r.id === selected)) selected = cases[0].id;
    const rows = get("rows");
    rows.replaceChildren();
    for (const r of cases) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "entry";
      button.dataset.case = r.id;
      button.setAttribute("aria-pressed", String(r.id === selected));
      button.setAttribute("aria-controls", "detail");
      button.innerHTML =
        '<span class="marker ' +
        statusClass(r) +
        '" aria-hidden="true">' +
        ["✓", "×", "–"][state(r)] +
        "</span>" +
        '<span><span class="query">' +
        titles[r.id] +
        "</span><code>GET " +
        r.path +
        " · " +
        (r.status ?? "未执行") +
        "</code></span>" +
        '<span class="sr">' +
        states[state(r)] +
        "</span>" +
        (r.changes.length ? "<em>有变化</em>" : "");
      button.addEventListener("click", () => chooseCase(r.id));
      rows.append(button);
    }
    details(cases.find((r) => r.id === selected));
  }
  function fields(r) {
    const id = r.id;
    const old = q.same.sample[id],
      curr = pick().sample[id];
    const rows = [["HTTP 状态", r.expected, r.previous, r.status ?? "跳过"]];
    const field = (title, key, expect) => rows.push([title, expect, old?.[key], curr?.[key]]);
    if (id === "shanghai") {
      field("仓库代号", "code", "SHA");
      field("启用标记", "enabled", 1);
    }
    if (["relay", "south", "zeros", "miss"].includes(id) && (old || curr)) {
      field("零件名", "name", id === "relay" ? "微型继电器" : undefined);
      field("可用量", "available", { relay: 128, south: 42, zeros: 19 }[id]);
      field("预留量", "reserved");
    }
    if (id === "list") {
      rows.push(["列表行数", 2, old.items.length, curr.items.length]);
      field("还有下一页", "hasMore", false);
      for (const [site, label] of [
        ["SHA", "上海"],
        ["SZX", "深圳"],
      ]) {
        const before = old.items.find((v) => v.site === site),
          after = curr.items.find((v) => v.site === site);
        rows.push(
          [label + "可用", undefined, before.available, after.available],
          [label + "预留", undefined, before.reserved, after.reserved],
        );
      }
    }
    return rows;
  }
  function explanation(id) {
    switch (id) {
      case "shanghai":
        return story === "missing"
          ? "原条件是城市等于“上海”。改成“浦东”后，没有记录满足该条件。仓库代号取不到，下一项也就没有执行。"
          : "按城市查到代号 SHA，启用标记为 1。下一项库存查询会把这个代号用作仓库参数。";
      case "relay":
        return (
          {
            missing:
              "没有从上一步取得仓库代号，所以本项没有发出查询。这里没有可用量，不能据此认定库存是 0。",
            short:
              "HTTP 状态仍是 200，但 /available 为 116，低于约定的 128。先确认这 12 件的变动是否符合业务预期，再决定是否更新断言。",
            hold: "预留量从 24 变为 27。这条用例只约束状态、零件名和可用量。常规模式允许通过，严格模式还会检查预留量变化。",
          }[story] || "使用上一步返回的 SHA 查询 B-204。零件名和可用量都符合约定，预留量也和先前一致。"
        );
      case "south":
        return "深圳仓直接用 SZX 查 B-204，预期可用量为 42。它不依赖上海仓的查询结果，上海仓改名也不影响这里。";
      case "duplicate":
        return "只给 B-204，不指定仓库，会同时命中上海和深圳两条记录。单条查询应当返回 409，防止误取其中一条。";
      case "list":
        return ["short", "hold"].includes(story)
          ? "仍有两条记录且没有下一页，所以列表断言通过。上海仓的一个字段变了，报告把这次变化记在 items 下。"
          : "查询按 B-204 列出全部仓库。预期两条记录且无下一页。这里直接读取库存表，不依赖城市名称。";
      case "zeros":
        return story === "code"
          ? "原本的 007 被写成 7，用旧编号查询就会得到 404。检查导入时是否把文本列转成了数字。"
          : "007 是文本标识。保留前导零，就能查到 19 件散热片。另一条用例专门验证 7 不会匹配它。";
      case "miss":
        return story === "code"
          ? "编号 7 本应查不到。现在它命中了 19 件散热片，说明原编号 007 的记录已经改名。"
          : "这是一次故意发出的无匹配查询。编号 7 与 007 不相同，按约定返回 404 就算通过。";
    }
  }
  function related(id) {
    if (id === "relay" && story === "missing") return "shanghai";
    return {
      shanghai: "relay",
      relay: "list",
      list: "relay",
      south: "list",
      duplicate: "list",
      zeros: "miss",
      miss: "zeros",
    }[id];
  }
  function trace(id) {
    if (!["shanghai", "relay"].includes(id)) return "";
    const has = Boolean(pick().sample.shanghai);
    return (
      '<div class="trace" aria-label="仓库与库存查询关系"><div class="' +
      (id === "shanghai" ? "active" : "") +
      '">按城市查仓库<code>' +
      (has ? "code = SHA" : "无代号 · 404") +
      '</code></div><span aria-hidden="true">→</span><div class="' +
      (id === "relay" ? "active" : "") +
      '">按仓库查库存<code>' +
      (has ? "site = SHA" : "已跳过") +
      "</code></div></div>"
    );
  }
  function details(r) {
    const fmt = (x) => (x === undefined ? "—" : typeof x === "boolean" ? (x ? "是" : "否") : String(x));
    const row = ([label, want, old, now]) => {
      const change =
        want !== undefined && now !== want && now !== undefined
          ? "bad"
          : old !== now && now !== undefined
            ? "diff"
            : "";
      return (
        '<tr><th scope="row">' +
        label +
        "</th><td>" +
        fmt(want) +
        "</td><td>" +
        fmt(old) +
        '</td><td class="' +
        change +
        '">' +
        fmt(now) +
        "</td></tr>"
      );
    };
    const id = r.id,
      next = related(id);
    const detail = get("detail");
    detail.innerHTML =
      '<div class="pair"><span class="label">查询 ' +
      String(report().results.indexOf(r) + 1).padStart(2, "0") +
      ' / 07</span><span class="status ' +
      statusClass(r) +
      '">' +
      states[state(r)] +
      "</span></div>" +
      '<h3 id="detail-title">' +
      titles[id] +
      '</h3><p class="caption">GET ' +
      r.path +
      " · " +
      r.method +
      "</p>" +
      trace(id) +
      '<table><caption class="sr">' +
      titles[id] +
      '结果对照</caption><thead><tr><th scope="col">核对项</th><th scope="col">预期</th><th scope="col">原值</th><th scope="col">现值</th></tr></thead><tbody>' +
      fields(r).map(row).join("") +
      "</tbody></table>" +
      '<p class="why">' +
      explanation(id) +
      '</p><p class="note">“—” 表示未设断言或未取得返回值。</p>' +
      '<div class="clicks"><button class="link" id="related" type="button">另看' +
      titles[next] +
      ' →</button><button class="link" id="back" type="button">返回列表 ↑</button></div>' +
      "<details><summary>查看本项 JSON 摘要</summary><pre></pre></details>";
    detail.querySelector("pre").textContent = JSON.stringify(r, null, 2);
    get("related").addEventListener("click", () => chooseCase(next, true));
    get("back").addEventListener("click", () =>
      get("rows").querySelector("[aria-pressed=true]").focus(),
    );
  }
  function reportText() {
    return (JSON.stringify(report(), null, 2) + "\n").replace(/\n/g, "\r\n");
  }
  get("download").addEventListener("click", () => {
    const data = reportText();
    try {
      const url = URL.createObjectURL(new Blob([data], { type: "application/json;charset=utf-8" }));
      const a = document.createElement("a");
      a.download = "route-check-" + story + ".json";
      a.href = url;
      document.body.append(a);
      a.click();
      a.remove();
      setTimeout(() => URL.revokeObjectURL(url), 30000);
      get("notice").textContent = "已请求下载当前七项查询摘要。";
    } catch {
      get("copy").value = data;
      get("fallback").hidden = false;
      get("copy").select();
    }
  });
  if (typeof URL.createObjectURL === "function") {
    get("offline").href = URL.createObjectURL(new Blob([whole], { type: "text/html;charset=utf-8" }));
  }
  get("small-save").href = get("offline").href;
  const fromHash = () => {
    const [key, rules] = location.hash.slice(1).split("/");
    if (Object.hasOwn(demo, key)) {
      mode = rules === "strict" ? "strict" : "normal";
      showStory(key);
      return true;
    }
    return false;
  };
  function saveAnchor() {
    try {
      history.replaceState(null, "", "#" + story + (mode === "strict" ? "/strict" : ""));
    } catch {}
  }
  group(
    "scenarios",
    Object.fromEntries(Object.entries(demo).map(([key, v]) => [key, v[0]])),
    "story",
    (key) => {
      showStory(key);
      saveAnchor();
    },
  );
  group("filters", filterLabels, "filter", (key) => {
    filter = key;
    showCases();
    get("notice").textContent =
      filterLabels[key] + " " + subset().length + " 项。已打开" + titles[selected] + "。";
  });
  for (const b of get("modes").querySelectorAll("button")) {
    b.addEventListener("click", () => {
      mode = b.dataset.mode;
      showGate();
      saveAnchor();
    });
  }
  window.addEventListener("hashchange", fromHash);
  if (!fromHash()) showStory("short");
  get("demo").hidden = false;
})();
