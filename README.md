# Route Canvas · SQLite 路由工作台

把一张 SQLite 表接成能运行的 GET 查询。左边改请求参数，中间选数据列，右边看返回值。桌面端使用 Windows 自带的 SQLite，导出的 Python 单文件可独立运行。

[下载 Windows x64 便携版](https://github.com/wlgljh/route-canvas/releases/latest/download/RouteCanvas-win-x64.zip) · [试跑 Python 样例](examples/README.md) · [看导出源码](examples/route_find_stock.py) · [示例方案](examples/stock.route.json) · [使用说明](GUIDE.md)

**[免安装体验双仓联调](https://wlgljh.github.io/route-canvas/)**　上海库存少 12 件，为什么一项未通过，却有两项变化？切换五组已运行的快照，核对七条查询和完整报告。

**[打开免费的联调清单编辑器](https://wlgljh.github.io/route-canvas/plan.html)**　在第二步选第一步返回的仓库，再填要检查的库存。可以下载四条样例、导入自己的方案、导出 `suite.json`。编辑器不读库。[上手与离线使用](studio/README.md)

[自己生成两份库存快照](GUIDE.md#库存变化实测) · [可选多路由联调包的验收样例与价格](docs/route-check.md)

![Route Canvas，SKU 和仓库两条连线映射到库存表，右边显示零件名、可用量和预留量](docs/workspace.png)

## 先试一个两仓查询

解压后运行 `RouteCanvas.exe`。初次启动直接进入虚构的零件库存样例，无需连接数据库。

1. 初始路径为 `/stock?sku=B-204&site=SHA`。在配置区把 site 的测试值改成 `SZX`，按 F5。可用库存从 128 变为 42。
2. 点中间数据表左边的 `depot` 圆点，移除仓库条件。再次运行会返回 409，提示有两个仓库符合条件。切到「列表返回」再执行，可以看见两条记录。
3. 按撤销，或重新载入样例。拖动面板标题调整位置，点箭头折叠。想改返回名时，把返回区的圆点拖向另一列，或者直接用右侧的下拉框改接。
4. 点「导出 Python」生成可执行文件。类名和方法名会出现在真实源码里。默认样例生成 `PartStock.find_stock`，可在其他项目中调用。

## 执行导出文件

如果只想检查生成的代码，下载 [route_find_stock.py](examples/route_find_stock.py)，用 Python 3.10+ 和自带的 sqlite3 运行。桌面程序本身不依赖 Python。

```sh
python route_find_stock.py --request "/stock?sku=B-204&site=SHA"
```

```json
{"status": 200, "body": {"name": "微型继电器", "available": 128, "reserved": 24}}
```

命令行输出是 JSON，中文可能显示为 Unicode 转义。上面的结果展示了解码后的内容。

### 直接从 Python 导入

从 1.0.1 起，在「看代码」页点「复制调用」，把代码保存到导出文件旁边的另一个 `.py` 文件中。默认样例也可以这样写。

```python
from route_find_stock import PartStock, open_snapshot

with open_snapshot() as db:
    status, body = PartStock.find_stock(db, sku="B-204", site="SZX")
    print(status, body["available"])  # 200 42
```

[`007` 和 `7` 的对照、脚本接入和文件快照](examples/README.md) · [下载双仓样例包](https://github.com/wlgljh/route-canvas/releases/download/v1.0.1/RouteCanvas-stock-example.zip)

![看代码页可分别复制命令、项目调用和完整源码](docs/python.png)

### 临时 HTTP 测试

也可运行 `python route_find_stock.py --serve` 做临时 HTTP 测试。只在本机 127.0.0.1 的随机端口监听，打印的地址包含临时访问路径。把 `?sku=B-204&site=SZX` 接在打印地址末尾即可查询。不要分享这个地址。10 分钟后自动结束，Ctrl+C 可提前结束。

## 换成自己的表

准备一份可信的、停止写入的 SQLite 3 独立副本，点「打开副本」。不要打开正在运行的主库。桌面端用只读模式查询，不提供任意 SQL 输入或写库接口。只显示普通表。预览页最多显示前 20 行、前 32 列。

「保存方案」只存表名、列、路由、映射和位置。方案里没有数据库路径、参数值或查询结果。先打开对应的快照再加载方案。真实副本导出的 Python 用 `--db snapshot.sqlite` 指向你的本机文件。字段名称、类名和复制过的内容仍可能含业务信息，分享前请先检查。

单个方案支持一张表、1–8 个 AND 条件和 1–24 个返回字段。比较按照 SQLite 列亲和性处理，查询值均绑定为文本。列表最多输出 50 行，有更多记录时 `hasMore` 为真。无默认排序。未提供远程数据库连接或生产服务器部署。

## 构建和复核

适用于已更新的 64 位 Windows 10 或 11，需 .NET Framework 4.8 及 Windows SQLite。当前可下载的便携版没有代码签名。可以先审阅源码，在本机从仓库根目录编译，无需 NuGet。若系统不允许执行未签名的 PowerShell 脚本，可使用同目录的 `build.cmd` 直接调用 C# 编译器。

```powershell
.\build.ps1
.\build.ps1 -Tests
py -3 -B .\tests\test_export.py
```

桌面测试在内存中创建样例库，并在临时路径新建测试用的 SQLite 文件。它还会检查参数绑定、文件只读、改接、撤销和方案回放，离屏渲染五个页面。Python 测试另在本机临时开启回环端口。验证范围见[运行记录](docs/verification.md)。

## 许可与可选配套

桌面工作台和本仓库内的代码按 [MIT](LICENSE) 许可使用。不限保存次数，Python 导出包含在内。使用 Codex 辅助开发。

有多路由联调需求时，可查看独立的 [Route Check 1.0 配套说明](docs/route-check.md)。该包适用于跨表接力查询、更新前后快照对照和回归报告。桌面程序可单独使用。
