# 一份查询，两种接法

**[下载双仓样例包](https://github.com/wlgljh/route-canvas/releases/download/v1.0.1/RouteCanvas-stock-example.zip)** · [查看生成的 Python](https://github.com/wlgljh/route-canvas/blob/main/examples/route_find_stock.py) · [在线对照库存变化](https://wlgljh.github.io/route-canvas/)

先解压，在 `route_find_stock.py` 所在目录打开终端。Python 3.10 及以上，使用标准库 `sqlite3`，无需安装桌面端、启动 Web 服务或准备数据库。Windows 也可把命令行里的 `python` 换成 `py -3`。

## 第一次查询

```sh
python route_find_stock.py --request "/stock?sku=B-204&site=SHA"
```

结果中的 `status` 是 200，`body.available` 是 128。把 `SHA` 换成 `SZX` 再运行，得到 42。命令里的双引号要保留，这样终端会把 `&` 两侧作为同一个参数传给脚本。JSON 中的汉字可能显示成 `\u` 转义。

## 在另一个 Python 文件里调用

同目录新建 `check_stock.py`，复制下方内容。把零件号保留为字符串，才分得清 `007` 和 `7`。

```python
from route_find_stock import PartStock, open_snapshot

with open_snapshot() as db:
    for code in ("007", "7"):
        status, body = PartStock.find_stock(db, sku=code, site="SHA")
        print(code, status, body.get("available", "-"))
```

执行 `python check_stock.py`。第一行表示找到了 19 件散热片。第二行的 404 表示没查到这个零件号，不能把它记为库存 0。

```text
007 200 19
7 404 -
```

如果手里只有一段 GET 路径，可以在同一个 `with` 块中调用 `dispatch(db, "/stock?sku=B-204&site=SHA")`。先从模块导入 `dispatch`。这条路径会检查参数名、重复参数和编码。

## 对照更新前后

```sh
python stock_walkthrough.py demo-stock
python route_find_stock.py --db demo-stock/after.sqlite --request "/stock?sku=B-204&site=SHA"
```

脚本只会创建新的 `demo-stock` 文件夹。已有同名文件夹时请换名字。两个文件里的记录均为虚构数据。

| B-204 所在仓库 | before.sqlite | after.sqlite | 可用量变化 |
| --- | ---: | ---: | ---: |
| 上海 SHA | 128 | 116 | −12 |
| 深圳 SZX | 42 | 42 | 0 |

在自己的脚本中把 `open_snapshot()` 改为 `open_snapshot("demo-stock/after.sqlite")` 即可读取这份快照。退出 `with` 会关闭连接。如果使用桌面版，先打开快照，再载入 `stock.route.json`，在 GET 框粘贴 `/stock?sku=B-204&site=SHA`，按 F5 运行。改了文件名要同步更改导入名。

**判断用哪种方式**　只比较一个接口，以上示例就能完成。需要先查城市对应的仓库代码，再把代码传给库存查询，可以在[免费编辑器](https://wlgljh.github.io/route-canvas/plan.html)里试编清单。另有[可选执行器的验收报告和价格](https://github.com/wlgljh/route-canvas/blob/main/docs/route-check.md)。示例与编辑器均可独立使用。

[桌面工作台和构建说明](https://github.com/wlgljh/route-canvas) · [状态码与快照要求](https://github.com/wlgljh/route-canvas/blob/main/GUIDE.md) · [MIT 许可](https://github.com/wlgljh/route-canvas/blob/main/LICENSE)
