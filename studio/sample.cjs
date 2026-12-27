"use strict";

const fs = require("node:fs");
const path = require("node:path");
const file = (name, content) => ({ name, text: JSON.stringify(content, null, 2) + "\n" });
const sku = { column: "sku", key: "sku", operator: "=" };
const site = { column: "depot", key: "warehouse" };

module.exports = [
  file("locator.route.json", {
    format: "route-canvas/1",
    table: "parts_stock",
    class: "Locator",
    method: "find_bin",
    path: "/locator",
    many: false,
    inputs: [sku],
    outputs: [site, { column: "part_name", key: "part" }],
  }),
  {
    name: "stock.route.json",
    text: fs
      .readFileSync(path.join(__dirname, "../examples/stock.route.json"), "utf8")
      .replaceAll("\r\n", "\n"),
  },
  file("bins.route.json", {
    format: "route-canvas/1",
    table: "parts_stock",
    class: "Inventory",
    method: "list_bins",
    path: "/bins",
    many: true,
    inputs: [sku],
    outputs: [site, { column: "available", key: "free" }],
  }),
  file("suite.json", {
    format: "route-check/1",
    plans: { locate: "locator.route.json", stock: "stock.route.json", list: "bins.route.json" },
    cases: [
      {
        id: "origin",
        title: "定位散热片所在仓库",
        route: "locate",
        params: { sku: "007" },
        expect: { status: 200, equals: { "/warehouse": "SHA" } },
      },
      {
        id: "sameBin",
        title: "核对同仓的继电器",
        route: "stock",
        params: { sku: "B-204", site: { from: "origin", at: "/warehouse" } },
        expect: { status: 200, equals: { "/available": 128, "/name": "微型继电器" } },
      },
      {
        id: "allBins",
        title: "确认两个仓库都有货号",
        route: "list",
        params: { sku: "B-204" },
        expect: { status: 200, count: 2, hasMore: false },
      },
      {
        id: "noZero",
        title: "检查去掉前导零的编号",
        route: "locate",
        params: { sku: "7" },
        expect: { status: 404 },
      },
    ],
  }),
];
