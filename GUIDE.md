# Route Canvas 操作手册

## 打开与检查

1. 在 64 位 Windows 10 或 11 上解压，运行 RouteCanvas.exe。程序依赖 .NET Framework 4.8 和 Windows SQLite。便携版没有代码签名，可从公开源码自行编译。
2. 首屏自动运行虚构样例。把右侧 site 测试值从 SHA 改为 SZX，按 F5，可用库存应从 128 变到 42。也可在「看数据」点某一行的「查询」。
3. 打开真实数据前，先在原应用中导出一份一致、可信的独立 SQLite 3 快照。不要打开主库、写入中的库、网络盘或来源不明的文件。若发现旁边有 WAL、SHM 或 journal 文件，工作台会拒绝读取。请用原应用导出副本，无需手动删除日志文件。

## 给数据接线

| 操作 | 作用 |
| --- | --- |
| 点击表的左侧圆点 | 加入或移除请求参数，至少保留一个 |
| 点击表的右侧圆点 | 加入或移除返回字段，至少保留一个 |
| 拖动已有端口至新列 | 改接字段，目标已连接时交换映射 |
| 点击配置区源列下拉框 | 通过菜单完成同一操作 |
| 拖动标题或点右上小箭头 | 移动或折叠面板 |
| 整理布局、放大画布 | 恢复排列或临时集中看连线 |
| Ctrl+S、Ctrl+O | 保存方案、打开本地数据库副本 |
| Ctrl+Z、Ctrl+Y | 焦点离开文本框后撤销或重做 |
| F5、Ctrl+Enter | 运行当前请求 |

类名、方法名、参数和返回名用英文字母开头，可以包含下划线和数字，最多 48 位。避开 Python 保留字。多个参数以 AND 连接。空字符串和 SQL 的 NULL 不同。BLOB 结果以 base64: 为前缀。请求只接受相对路径。例如 /stock?sku=B-204&site=SHA。值里的加号使用 %2B，空格可以用 + 或 %20。

## 读懂结果

| 状态 | 含义 |
| --- | --- |
| 200 | 单条命中一行，或列表查询完成。列表可以为空 |
| 400 | 请求的参数名、编码或路径有误 |
| 404 | 单条模式未命中 |
| 409 | 单条模式命中多行，需补充条件或改用列表 |
| 422 | 表结构、数据大小或查询工作量超出限制 |

不做隐式排序。列表最多展示前 50 行，hasMore 提醒还有其他行。检查单条业务记录时建议选择唯一键。支持数据库不超过 1 GiB，最多 512 张普通表，单个字段读取限制为 64 KiB。大字段、全表扫描或复杂表可能触发保护性停止。可先精简副本。

## 保存与导出

方案只记录路由配置和面板位置。请逐个保存不同路由，给文件取不同的名字。重新打开时，先选择含有相同表和列的数据库。运行记录只保留当前表的最近记录，切换表或关闭窗口后清除。桌面端不启动本地服务器，也无需注册或联网。系统文件对话框、最近使用目录和剪贴板可能保留操作痕迹。

点「看代码」查看 Python 源码。用 Python 3.10+ 运行「导出 Python」生成的文件。样例包含虚构记录，真实项目只导出路由与查询代码。请根据实际方法、路径和文件名调整命令。

```sh
python route_find_stock.py --request "/stock?sku=B-204&site=SHA"
python route_find_stock.py --db snapshot.sqlite --request "/stock?sku=B-204&site=SZX"
```

需要实际 HTTP 通信时，用 --serve 替换 --request 及其参数。只允许本机临时测试。程序会打印含有临时路径的本机地址，不要转发、对外映射或用于生产。10 分钟后退出，也可按 Ctrl+C 停止。

### 作为模块调用

「看代码」页有三个复制按钮。**复制命令**用于终端，**复制调用**把调用示例放到剪贴板，**复制源码**复制整个适配器。先用「导出 Python」保存文件，再在同目录新建另一个脚本，例如 `check.py`，粘贴调用示例后运行 `python check.py`。

```python
import route_find_stock as route

with route.open_snapshot() as db:
    status, body = route.PartStock.find_stock(db, sku="007", site="SHA")
    print(status, body.get("available"))  # 200 19
    print(route.dispatch(db, "/stock?sku=7&site=SHA")[0])  # 404
```

- `open_snapshot()` 只在内置样例中可以省略文件名。读取自己的副本时使用 `open_snapshot("snapshot.sqlite")`，并在本机替换路径和示例中的 `VALUE`。快照只读，退出 `with` 时关闭。指定空路径或不存在的文件会报错。
- 方法第一个参数是打开的连接，其余参数按方案里的请求名传入。建议使用字符串以保留前导零。使用 `dispatch` 时传入完整的相对路径。两种方式都返回状态码和结果，请先检查状态码再取字段。
- 默认文件名为 `route_方法名.py`。若另存为 `warehouse.py`，把第一行改为 `import warehouse as route`。模块名需为有效的 Python 标识符，避免与系统包或调用脚本同名。
- 可以通过 `route.model` 访问任意导出类。类名与 `dispatch` 或 `open_snapshot` 重名时，复制的示例会自动用 `route.model`，保留两个函数的用途。
- 从 1.0.0 升级时，可以加载已保存的方案再导出。旧文件的命令行方式仍可使用，新接口需要重新导出。

## 库存变化实测

目标是判断上海仓库存变动时，深圳仓有没有跟着变。这个练习用免费桌面版导出的真实查询，全部数据都是虚构的。

解压[双仓样例包](https://github.com/wlgljh/route-canvas/releases/download/v1.0.1/RouteCanvas-stock-example.zip)，或从[示例文件夹](https://github.com/wlgljh/route-canvas/tree/main/examples)下载 `stock_walkthrough.py`、`route_find_stock.py` 和 `stock.route.json`。在这些文件所在的目录打开终端，执行下面的命令。需要 Python 3.10+，无需安装第三方包。

```sh
python stock_walkthrough.py demo-stock
```

脚本在新目录创建两份 SQLite 快照，并各执行两次 GET 查询。它不会覆盖已有目录。要检查桌面端，可依次打开两份副本，每次加载 `stock.route.json` 方案，再将下方请求贴到 GET 框中按 F5。

| 请求 | before.sqlite | after.sqlite | 可用库存变化 |
| --- | ---: | ---: | ---: |
| `/stock?sku=B-204&site=SHA` | 128 | 116 | −12 |
| `/stock?sku=B-204&site=SZX` | 42 | 42 | 0 |

只核对一个接口时，上述脚本就能完成。若还要先查仓库代号、把上一步返回值传给库存查询、再批量核对断言，可看[独立联调包的七个验收用例](https://github.com/wlgljh/route-canvas/blob/main/docs/route-check.md)。该包统一价 99 元，工作台和本节示例免费。

[项目源码与反馈入口](https://github.com/wlgljh/route-canvas)。反馈仅提供虚构的最小案例，不要上传业务文件或真实访问地址。
