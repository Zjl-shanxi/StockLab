# 数据平台接入说明

本文记录 StockLab 内置各行情平台的实际接口、字段格式、复权口径与限制，
以及新增平台、接入商业数据（同花顺 iFinD）和浏览器跨域代理的做法。

> 所有接口均为第三方公开服务，随时可能调整；本项目按「主源 + 备源 + 离线兜底」设计，
> 单点失效不会让功能不可用，但请遵守对方使用条款并控制请求频率。

---

## 1. 平台一览

| 平台 | 标识 | 复权 | 指数支持 | 浏览器直连 | 备注 |
|------|------|------|----------|------------|------|
| 腾讯财经 | `tencent` | 前复权 `qfq` | ✅ | ❌（无 CORS） | 单次约 640 根，代码内自动向前翻页 |
| 同花顺 | `ths` | 前复权 `01` | ✅ | ❌（无 CORS） | 按年份取整年文件，可回溯多年 |
| 东方财富 | `eastmoney` | 前复权 `fqt=1` | ✅ | ❌（无 CORS） | 一次返回整段区间，请求数最少 |
| 离线演示 | `demo` | — | ✅ | ✅ | 本地确定性生成，无需网络 |

自动模式顺序：`tencent → ths → eastmoney → demo`。
指定平台时只走该平台，失败直接报错，不会静默换源。

---

## 2. 腾讯财经

```http
GET https://web.ifzq.gtimg.cn/appstock/app/fqkline/get
    ?param=sh600519,day,2024-01-01,2024-12-31,640,qfq
```

- `param` 结构：`代码,周期,起始日,截止日,数量,复权`，代码需带 `sh` / `sz` / `bj` 前缀。
- 返回 `data.{代码}.qfqday`（前复权）或 `day`（不复权），元素顺序为
  **`[日期, 开, 收, 高, 低, 成交量]`**（注意：收盘在高之前）。
- `data.{代码}.qt[1]` 为标的名称，可用于自动显示「510500 中证500ETF」。
- 区间超过单次上限时，以「已取到的最早日期 − 1 天」为新的结束日继续向前翻页；
  实现见 `TencentBarSource`（最多 16 页）。

## 3. 同花顺（10jqka）

```http
GET https://d.10jqka.com.cn/v6/line/hs_600519/01/2024.js
```

- 路径结构：`/v6/line/{平台代码}/{复权类型}/{年份}.js`
  - 复权类型：`00` 不复权、`01` **前复权**、`02` 后复权；
  - `last.js` 返回最近 140 根，`all.js` 返回全部，按年份取整年最省流量。
- 返回是 JSONP：`quotebridge_v6_line_hs_600519_01_2024({...})`，
  用第一个 `(` 和最后一个 `)` 截取即得 JSON。
- `data` 字段为分号分隔的行，每行列顺序 **`日期, 开, 高, 低, 收, 成交量, 成交额, 换手率, ...`**
  （与腾讯相反：这里是「开高低收」）。
- `name` 字段为中文名称。

常用指数编码（已内置在 `IndexCatalog`）：

| 指数 | 代码 | 同花顺标识 |
|------|------|-----------|
| 沪深300 | 000300 | `hs_1B0300` |
| 中证500 | 000905 | `hs_1B0905` |
| 中证1000 | 000852 | `hs_1B0852` |
| 中证A500 | 000510 | `hs_1B0510` |
| 上证指数 | 000001 | `hs_1A0001` |
| 上证50 | 000016 | `hs_1B0016` |
| 科创50 | 000688 | `hs_1B0688` |
| 深证成指 | 399001 | `hs_399001` |
| 创业板指 | 399006 | `hs_399006` |

> 个股统一为 `hs_` + 6 位代码；请求务必带 `Referer: https://stockpage.10jqka.com.cn/` 与常见 UA。

## 4. 东方财富

```http
GET https://push2his.eastmoney.com/api/qt/stock/kline/get
    ?secid=1.600519&fields1=f1,f2,f3,f4,f5,f6
    &fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61
    &klt=101&fqt=1&beg=20240101&end=20241231
```

- `secid`：沪市 `1.` + 代码，深市 `0.` + 代码；指数同样适用（如 `1.000300`）。
- `klt=101` 日线；`fqt=1` 前复权（`0` 不复权、`2` 后复权）。
- `data.klines` 每行：`日期,开,收,高,低,成交量,成交额,振幅,涨跌幅,涨跌额,换手率`。
- `data.name` 为名称。

## 5. 同花顺 iFinD（商业接口）

同花顺官方提供 **iFinD 数据接口**（Python 包 `iFinDPy`、`THS_iFinDLogin` 等），
需要购买终端账号，属于**商业授权**，不能随本项目分发，因此没有放进默认注册表。

如需接入，可按下面的骨架封装，然后注册为 `DataProviderKind.Commercial`：

```csharp
public sealed class IFindBarSource : IBarSource
{
    public string Name => "同花顺 iFinD";
    public bool IsOffline => false;

    public Task<BarSeries> GetDailyBarsAsync(SymbolInfo symbol, DateTime from, DateTime to, CancellationToken ct = default)
    {
        // 1) 通过你自建的 HTTP 网关调用 iFinD（推荐，避免把账号放进客户端）
        //    网关内部：THS_iFinDLogin(user, pwd) -> THS_HistoryQuotes(...)
        // 2) 把返回的 time/open/high/low/close/volume 转成 Bar，复权口径按 iFinD 的
        //    「前复权」参数处理
        throw new NotSupportedException("需配置 iFinD 网关地址与授权信息");
    }
}
```

实现要点：

- 账号密码不要写进客户端（桌面可反编译、Web 等于公开），请放在自建网关里；
- 网关对客户端暴露统一的 `GET /bars?code=&from=&to=` 即可，客户端只依赖这一个约定；
- iFinD 的复权参数与 10jqka 公开接口不同，切换口径时要做一次收益对比校验。

另外，开源社区还有 **pywencai（问财）** 这类自然语言选股库，定位是「按条件筛标的」而不是取 K 线，
适合作为「选股 → 回测」的前置步骤，不替代本文的行情源。

---

## 6. 浏览器（Web 版）跨域问题

腾讯、同花顺、东方财富接口都不返回 CORS 响应头，因此 WASM 版直接 `fetch` 会被浏览器拦截
（桌面 / Android 不受同源策略约束，可直连）。

三种可行做法：

1. **离线演示数据**：默认可用，适合演示与界面验收；
2. **自建轻量代理**（推荐），部署在任何能出网的位置：

```python
# proxy.py —— 仅转发白名单域名，附带 Referer，供 WASM 端调用
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.request import Request, urlopen

ALLOW = {"web.ifzq.gtimg.cn", "d.10jqka.com.cn", "push2his.eastmoney.com"}

class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        target = self.path.lstrip("/")
        host = target.split("/")[0]
        if host not in ALLOW:
            self.send_error(403, "host not allowed")
            return
        req = Request("https://" + target, headers={
            "User-Agent": "Mozilla/5.0",
            "Referer": "https://stockpage.10jqka.com.cn/",
        })
        with urlopen(req, timeout=15) as resp:
            body = resp.read()
        self.send_response(200)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Content-Type", resp.headers.get("Content-Type", "application/json"))
        self.end_headers()
        self.wfile.write(body)
    def log_message(self, *args):
        pass

HTTPServer(("0.0.0.0", 8787), Handler).serve_forever()
```

3. **同源反代**：把静态站点和代理放在同一个域名下（Nginx `location /api/ { proxy_pass ... }`），
   客户端只请求相对路径，天然无跨域问题。

接入代理时，把 `TencentBarSource` 等实现里的基地址改成可配置字段即可，其余逻辑不变。

---

## 7. 复权口径与常见差异

- 各家「前复权」都以**最近一个交易日**为基准回推，除权日附近的相对价格会有细微差别，
  因此同一段区间的收益率、交易次数可能相差零点几个百分点，属于正常现象；
- 建议固定使用同一个平台做参数调优，跨平台对比时只看趋势不看绝对数值；
- 停牌、退市、上市首日等边界情况各平台处理不同，代码里已做「价格必须为正、高低价关系校验」的清洗。

## 8. 限频与合规

- 所有请求均为串行、带 20 秒超时，单次回测最多产生「标的 + 基准」两次区间请求（分页除外）；
- 同一「标的 + 区间 + 平台」结果会在内存中缓存，重复回测不会重复联网；
- 请勿高频轮询或用于商业分发；如需生产级数据，建议购买正式授权（iFinD / Wind 等）。

---

## 9. 新增平台检查清单

- [ ] 实现 `IBarSource`，返回按日期升序、已去重、价格为正的日线；
- [ ] 在 `DataProviderRegistry.All` 增加 `DataProviderInfo`（`Id` 唯一，`Kind` 选对）；
- [ ] 若支持指数，补全 `IndexCatalog` 中对应的平台编码（接口标识不同时）；
- [ ] 在 `tests/StockLab.Tests/DataSourceTests.cs` 补一个解析测试（用固定样例字符串，不联网）；
- [ ] 跑 `dotnet run --project tools/StockLab.SelfTest -- --live` 做一次真实链路冒烟；
- [ ] 在本文第 1 节表格补一行，说明复权口径与浏览器可用性。
