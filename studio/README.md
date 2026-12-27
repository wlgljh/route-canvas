# 联调清单 · Route Canvas

[打开编辑器](https://wlgljh.github.io/route-canvas/plan.html) · [试用五组已经跑过的结果](https://wlgljh.github.io/route-canvas/) · [桌面工作台](https://github.com/wlgljh/route-canvas)

这页解决一个具体问题。先按零件号查到仓库，再拿这个仓库去查另一件零件，怎么把两次查询连起来？在第二条用例里把 `site` 设为「引用」，选择第一条用例和它的 `warehouse` 字段。页面会生成引用，执行时再取实际返回值。

编辑器和四条示例免费，采用仓库的 MIT 许可。它检查文件格式、用例顺序和字段引用。它不读 SQLite，不执行请求，也不会确认数据库里一定有这些表和字段。自己执行多路由断言需要另行提供的 [Route Check 1.0 执行器](https://github.com/wlgljh/route-canvas/blob/main/docs/route-check.md)。只做一条查询时也可使用免费桌面版和它导出的 Python 文件。

## 先用样例试两次

1. 打开页面，默认在第二条。把 `available` 的预期从 `128` 改为 `116`，点「预览 suite.json」。在 `sameBin` 中能看到期望值和 `site` 的来源。点「撤销」恢复。
2. 选第一条，把预期响应从 200 改成 404。第二条不再能取得仓库。点「定位问题」可以跳到受影响的参数。恢复第一条的状态或将第二条的仓库改成固定文本 `SHA`。
3. 点「原始样例 ZIP」并解压到空目录。包里有 `locator.route.json`、`stock.route.json`、`bins.route.json` 和 `suite.json`，始终是原始内容。要保存自己的改动，点「导出清单」。

| 步骤 | 查询条件 | 预期 |
| --- | --- | --- |
| 01 定位 | 货号文本 `007` | 返回仓库 `SHA` |
| 02 联查 | 货号 `B-204`，仓库取自 01 | 可用量 128，名称为微型继电器 |
| 03 列表 | 跨仓查询 `B-204` | 2 行，没有下一页 |
| 04 缺失 | 货号文本 `7` | 404 |

## 换成自己的方案

- 在工作台保存一个或多个 `.route.json`，放在同一目录。在编辑器点「打开文件」，一次选中它们，每个方案会生成一条空用例。继续编辑已有清单时，请同时选中原来的 `suite.json` 及其中引用的所有方案。别选数据库。
- 标识符使用文本。数值断言区分整数 `128` 与小数 `128.0`。要传入零长度的字符串，选「空串」。空白输入框代表还没填完。列表 UI 的第 1 行对应 JSON 中的第 0 项。只有查询顺序稳定时才应依赖特定行。
- 同一份方案可以添加多次。移位不会改变用例编号。来源用例不能移到引用者之后，也不能直接删除。单条查询的预期为 404 或 409 时，仅导出状态。改回 200 可在当前编辑中恢复先前字段检查。
- 把新清单保存在原方案旁，保留旧版备份。浏览器可能自动起名为 `suite (1).json`。可先把方案复制到新目录，把新清单放到那里并改回 `suite.json`。重新打开验证后再关闭原页面。

点页脚「下载离线编辑器」可保存独立 HTML，用现代浏览器本地打开。同一文件也在 [docs/plan.html](../docs/plan.html)。没有在线服务依赖，没有自动保存。撤销历史只在本次页面中，最多 32 步，较大的清单会提前清理旧记录。使用本地的虚构或脱敏测试值。导出的清单含文件名、用例名称和测试参数，不应在公开讨论中附上。页面的外部链接是固定的，打开链接不会附上你的清单。

## 复现库存变化

把四个原始示例文件解压到仓库根目录下的新文件夹 `demo-plans`。从仓库根目录运行第一条命令即可免费创建两份快照并检查库存。需要 Python 3.10+ 和自带的 sqlite3。

```sh
python examples/stock_walkthrough.py demo
```

上海仓从 128 变为 116，深圳仓始终为 42。已经有 Route Check 的用户可将下面的 `path/to/route_check.py` 替换成自己的实际路径。每条命令使用新的输出目录。

```sh
python path/to/route_check.py demo-plans/suite.json --db demo/before.sqlite --out before-report
python path/to/route_check.py demo-plans/suite.json --db demo/after.sqlite --baseline demo/before.sqlite --out comparison
```

第一条返回 0，四项都通过。第二条按设计返回 1，第二步的 `/available` 不符，第三步内容变化但行数仍为 2。因此有一项失败、两项变化。将第二步预期改为整数 116 后再运行对照，当前快照会有零项失败、两项变化。以上是四条编辑器样例的结果。完整包还有独立的七条验收样例。

## 兼容范围与本地测试

使用 UTF-8 的 `route-canvas/1` 方案与 `route-check/1` 清单。最多 40 个方案，每个不超过 64,000 字节，1 至 300 条用例，每条最多 30 个字段断言。清单导入和格式化导出各限 1 MiB。数字最长 256 个字符，按 JSON 数字书写，不能使用溢出或下溢成零的浮点值。输入和断言文本分别限制为 512 和 2,048 个 UTF-16 代码单元，标题限制为 68 个。只接受单行文本。

编辑器支持单条返回字段和列表中前 50 行的字段。列表还可检查行数和 `hasMore`。它会拒绝无法完整表示的配置，例如不在方案中的返回字段、不可达的列表下标、多余的配置项和重复 JSON 键。导入失败会保留当前清单。

从仓库根目录用 Node.js 22.14+ 执行。构建和数据测试不需要第三方包。

```sh
node studio/build.cjs --check
node --test studio/test.cjs
```

修改源文件后运行 `node studio/build.cjs` 重建页面。可选的 DOM 测试使用 jsdom 26.1.0，模拟输入、焦点、文件选择、剪贴板和下载。需要独立的开发依赖目录，不在页面运行时加载。

```sh
npm install --prefix ../route-canvas-tests --ignore-scripts --no-save jsdom@26.1.0
NODE_PATH=../route-canvas-tests/node_modules node --test studio/ui.test.cjs
```

PowerShell 下将最后一行换为以下两行。

```powershell
$env:NODE_PATH = (Resolve-Path ../route-canvas-tests/node_modules).Path
node --test studio/ui.test.cjs
```
