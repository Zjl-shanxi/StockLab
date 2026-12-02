# JaSeq 股票管理（StockLab）

**持仓统筹 + 偏离率量化**工具：一边管理自己的持仓（成本、数量、总收益、日 / 月 / 周期收益、量能、偏离率），
一边用「收盘价相对均线的偏离率」做策略回测。一套代码同时面向
**桌面（Windows / macOS / Linux）× Web(WASM) × Android**。

界面采用深色量化终端风格，顶栏两个页面：**持仓总览**（默认）与 **回测分析**。
持仓表的每一列都是一个「字段标签」，可以按需勾选显示 / 隐藏；窄屏自动切换为上下布局，
桌面、平板、手机共用同一套视图。

![持仓总览](docs/images/screenshot-portfolio.png)

---

## 功能特性

| 类别 | 内容 |
|------|------|
| 持仓管理 | 每只标的可录入 **成本价 + 数量**，自动算市值、成本额、盈亏、盈亏率；点表格任意一行可载入编辑 |
| 组合汇总 | 总市值、总成本、总盈亏、**今日盈亏**、**本月盈亏**、涨跌分布，全部带金额与比例 |
| 可配置字段 | 23 个字段标签（基础 / 收益 / 周期 / 量能 / 偏离率 / 其他），勾选即显示、取消即隐藏，显示状态随配置保存 |
| 周期与量能 | 5 / 10 / 20 / 60 日涨跌幅、当日成交量、5 日均量、量比（当日量 ÷ 前 5 日均量） |
| 偏离率 | 每只持仓按可配置的均线周期与买入 / 卖出阈值计算偏离率与信号（买入区 / 卖出区 / 持有区） |
| 持仓详情 | 点任意持仓行看该标的**区间 K 线**：MA5/10/20/60 可任选多条叠在一张图、成交量柱 + 5 日均量、主力资金（今日 / 5 日 / 20 日净流入、超大单） |
| 主题 | 白天 / 黑夜一键切换（顶栏 ☀/🌙），配色与图表、KPI、表格同步换色，选择随配置保存 |
| 日间监测 | 盘中按 2~60 秒轮询公开实时接口（东方财富 / 腾讯），现价驱动市值、今日盈亏、偏离率、量比实时刷新 |
| 大屏 / 浮窗 | 大屏：全屏大字看板（副屏常驻）；浮窗：置顶无边框，可拖动，支持列表与单只轮播两种模式，一键互切 |
| 回测参数 | 标的代码（自动识别沪深北交易所）、基准指数、起止日期、均线周期、买入 / 卖出偏离率、仓位模式（满仓 / 半仓）、初始资金、佣金费率、印花税 |
| 自选股 | **与持仓共用同一份配置**：持仓里的标的自动出现在回测页并标「持仓」；也可临时加只「自选」做对比。增删自动同步、去重并规范化，随配置保存 |
| 多标的对比 | 勾选多只标的后一键批量回测，汇总当前偏离率、区间最大 / 最小偏离率、策略 / 基准 / 超额收益、交易次数、胜率、最大回撤；点击任意一行即可查看该标的的完整明细与图表 |
| 快捷操作 | 近 1 年 / 3 年 / 5 年 / 全部；稳健 / 均衡 / 激进三档预设；恢复默认；导入本地 CSV |
| 数据平台 | 自动优先（腾讯 → 同花顺 → 东方财富）、可单独指定任一平台、离线演示数据兜底；内存缓存避免重复请求 |
| 偏离率分析 | 当前偏离率、区间最大 / 最小偏离率（含日期）、均值、标准差、均线上方占比、买卖信号次数 |
| 回测结果 | 策略收益、基准收益、个股持有收益、超额收益、年化收益、最大回撤（含区间）、年化波动率、夏普比率、胜率、盈亏比、平均盈利 / 亏损、平均持仓、持仓占比、累计手续费、期末净值 |
| 图表 | 偏离率走势（买卖阈值线 + 区间色带 + 成交点）、价格与均线（K 线 + MA + 买卖点）、收益对比（策略 / 基准 / 个股持有），支持十字光标与数值提示 |
| 交易明细 | 每笔买卖的日期、价格、股数、盈亏、收益率、持有天数、持仓中标记 |
| 多端 | 桌面（Win/macOS/Linux）、Web(WASM)、Android 共享同一 UI 与回测内核 |

![完整页面](docs/images/screenshot-full.png)

回测分析页：参数面板 + KPI + 三联图表 + 绩效指标 + 成交明细。

![回测分析](docs/images/screenshot-main.png)

窄屏（手机 / 平板）自动改为上下布局：持仓页参数区折叠在上方，回测页则把参数面板收进顶部抽屉。

![窄屏持仓页](docs/images/screenshot-portfolio-compact.png)

多标的对比：一套参数同时跑多只标的，点击任意一行切换到该标的的明细图表：

![多标的对比](docs/images/screenshot-compare.png)

---

## 快速开始

```powershell
# 1) 还原 + 构建
dotnet build StockLab.sln

# 2) 运行桌面端
dotnet run --project src/StockLab.Desktop

# 3) 跑单元测试（52 个用例，覆盖信号时点、撮合、费用、指标、持仓收益、实时行情解析、配置持久化）
dotnet run --project tools/StockLab.SelfTest

# 4) 联网实测各数据平台是否可用
dotnet run --project tools/StockLab.SelfTest -- --live
```

> 首次构建需要联网还原 NuGet 包（Avalonia 11.3.11、Serilog、xunit 等）。

---

## 持仓总览（默认页）

**录入与编辑**：左侧填「代码 / 成本价 / 数量」→「保存持仓」（同代码即更新），或点表格任意一行把它的成本与数量载入编辑区；
「删除」移除当前代码。首次启动是空的，录入后即写入 `Settings\settings.json`。

**组合指标**（顶部 6 张卡）：

| 指标 | 口径 |
|------|------|
| 总市值 | Σ 现价 × 数量 |
| 总成本 | Σ 成本价 × 数量 |
| 总盈亏 | 总市值 − 总成本（相对成本，持有至今）；卡片副标题直接给出拆分：**上月前累计 + 本月至今** |
| 今日盈亏 | Σ（现价 − 上一交易日收盘）× 数量 |
| 本月至今 | Σ（现价 − 上月最后一个交易日收盘）× 数量；只含本月价格变化，卡片副标题写明基准日期 |
| 涨跌分布 | 当日上涨 / 下跌只数 + 行情日期 |

> **两个「月」不要混**：`总盈亏` 是相对你录入的成本，`本月至今` 是相对上月最后一个交易日的收盘价。
> 例如某票总盈亏 +2275、本月至今 +4000，说明上月之前累计是 −1725（本月涨得多、但成本更高）。
> 为了让人一眼看懂，总盈亏卡片直接写成「上月前 −1725 + 本月 +4000」，表格里也有
> **上月前累计**、**月基准价** 两个可选字段，可自行核对。

**流程**：左侧填代码、成本、数量 → 保存 → 自动刷新行情（也可随时点「刷新行情」）。

**可配置字段**：表格的每一列都是一个字段标签，左侧「显示字段」按 6 组列出，
勾选即显示、取消即隐藏，表头、数据行、合计行会同步重建；显示状态随配置保存。

- 基础：代码、名称、成本、数量、现价、市值、成本额
- 收益：盈亏、盈亏率、**上月前累计**、今日盈亏、日涨幅、**本月浮动**、月涨幅、**月基准价**
- 周期：5 日、10 日、20 日、60 日涨跌幅
- 量能：成交量、5 日均量、量比（当日量 ÷ 前 5 日均量）
- 偏离率：偏离率、均线值、信号（买入区 / 卖出区 / 持有区，阈值可配）
- 其他：仓位占比（市值权重）

每个字段都有口径说明：把鼠标放在表头或左侧字段标签上即可看到计算公式（例如「本月浮动」提示：
`（现价 − 上月最后一个交易日收盘）× 数量，只反映本月价格变化`）。

---

## K 线交互：缩放 / 平移 / 图例

- **滚轮缩放**：以鼠标所在 K 线为锚点放大缩小（最少 12 根，最大全部）
- **按住拖动**：左右平移查看历史；拖动时不会触发十字线
- **双击**或点右上角 **复位视图**：回到「显示全部」
- **图例**：左上角固定显示 MA5 1472.55 / MA10 1465.04 / MA20 1452.26（颜色条 + 名称 + 当前值，悬停时显示光标处的值）；缩放状态下右上角提示「显示 N 根」
- 悬停时十字线 + OHLC 与各均线数值气泡
## 持仓详情：区间 K 线 · 多均线 · 量能 · 主力资金

点表格里任意一行，下方（右侧栏）立即显示该标的的详情——同时把它的成本 / 数量载入左侧编辑区：

- **区间**：近 1 月 / 3 月 / 6 月 / 1 年 / 全部（对应 20 / 60 / 120 / 250 / 全部交易日），点一下即时重绘（用已缓存日线，不重新联网）；切换后副标题与状态行都会刷新
- **多均线叠加**：MA5 / MA10 / MA20 / MA60 可任意勾选，同时显示在一张 K 线图上，颜色自动区分；副标题会写明当前区间、交易日数量与已选均线
- **成交量**：红涨绿跌柱 + 5 日均量线，独立一层，不挤压价格轴
- **主力资金**：今日主力净流入、5 日 / 20 日累计、超大单今日（含主力净占比、大单对照）；口径为主力 = 大单 + 超大单
- 数据来源：K 线与成交量复用日线接口（腾讯 / 同花顺 / 东财自动切换），资金流向走东方财富 fflow 接口；ETF、指数没有资金流向数据时会明确提示「暂不可用」

首次进入会自动展示第一只有效持仓的 K 线；手工改过数据后可点「刷新详情」。右侧顶部有一条**吸顶快捷条**，把当前所有持仓做成小卡片（名称 / 现价 / 涨跌），滚到任何位置都能一键换股，不用再滚回表格。

![持仓详情](docs/images/screenshot-portfolio.png)
## 日间监测 · 大屏 · 浮窗

持仓页右上角三个按钮：**开始监测 / 大屏 / 浮窗**。

**实时数据**：东方财富实时接口（主）→ 腾讯财经（备），一次请求批量拿全部持仓的最新价、昨收、成交量；
两个源**同时并发请求、谁先回来用谁**（不再串行等待失败源），实测单轮 250~450ms；1~2 秒档强制拉最新、不吃缓存。刷新间隔可选 **1 / 2 / 3 / 5 / 10 / 30 / 60 秒**（默认 1 秒），状态栏会显示数据源、时间与当轮耗时（如 `腾讯财经 · 10:10:04 · 258ms`），开关与间隔随配置保存。

**盘中口径**（与收盘价不同，界面会标出「实时」）：

| 指标 | 盘中算法 |
|------|----------|
| 现价 | 最新成交价 |
| 今日盈亏 | （现价 − 昨收）× 数量 |
| 偏离率 | 把现价当作「今日收盘」参与均线：先重算 MA，再算（现价 − MA）/ MA |
| 量比 | 当日成交量 ÷ 前 5 日均量 |

日线、周期收益、月基准仍用日线数据，不随实时价抖动，保证口径一致。

**大屏监测**：全屏无边框，大时钟 + 6 张 KPI + 大字号持仓表；`Esc` 退出、`F11` 在最大化 / 窗口化之间切换，适合副屏常驻盯盘。

**浮窗监测**：置顶、无边框、拖标题栏可移动；两种模式——**列表**（全部持仓紧凑排列）与**轮播**（每 4 秒切一只，
适合只有一条位置的小窗，思路参考 iNeedMyMoneyBack 的「数据滚动显示」）；底部常显总浮动盈亏与今日盈亏，右上角可一键切大屏。

![大屏监测](docs/images/screenshot-screen.png)

![浮窗监测](docs/images/screenshot-float.png)

> 交易时段判断只按周一至周五 09:15–11:35 / 12:55–15:05 粗判，不含节假日日历；非交易时段仍可刷新，只是价格不再变化。
> 独立窗口仅在桌面端可用，Web / Android 上按钮不生效（数据仍可手动刷新）。

---

## 持仓标的与多标的对比

**配置与保存**：回测页左侧「持仓标的 · 多标的对比」**与持仓页共用同一份配置**——你在持仓页录入的标的会自动出现在这里，
并带一个「持仓」角标；勾选框决定是否参与批量回测，右侧 ✕ 删除（来自持仓的标的会一并从持仓移除）。
想临时对比一只没持有的标的，在上方输入框回车即可，它会以「自选」角标追加，不影响持仓。
持仓、自选股、字段显示、偏离率参数、上次使用的回测参数与数据平台都会写入 `settings.json`：

| 平台 | 配置文件位置 |
|------|--------------|
| Windows / macOS / Linux | **解决方案根目录**的 `Settings\settings.json`（例：`D:\VS\Avalonia\StockLab\Settings\settings.json`）；每次保存同时往 `bin\Debug\net8.0\Settings\settings.json` 写一份镜像。发布后没有 .sln 时主目录落在 exe 同级的 `Settings\` |
| macOS / Linux | 同上（`Environment.SpecialFolder.ApplicationData` 对应目录） |
| Android | 应用私有目录（`SpecialFolder.ApplicationData`） |
| Web(WASM) | 浏览器不支持文件系统，配置仅在本次会话内有效，界面会明确提示 |

**数据安全**（配置不放在 bin 里，编译不会丢）：

- **主文件**：解决方案根目录的 `Settings\settings.json`（`D:\VS\Avalonia\StockLab\Settings\settings.json`）——它不在 `bin` 下，`dotnet build` / `Rebuild` / VS「清理」都不会动它。
- **镜像**：每次保存同时写 `src\StockLab.Desktop\bin\Debug\net8.0\Settings\settings.json`，方便你在调试目录里直接看到、编辑同一份配置。
- 读取时取两份里**较新且能解析**的一份；任何一份缺失或损坏，都会自动用另一份补回来（镜像缺失时启动即补写）。
- 同目录保留 `settings.json.bak`（上一版）+ `settings.json.corrupt-时间戳`（损坏快照）。
- 首次启动生成为空配置（不预置示例持仓）；持仓页左侧有「打开配置目录」按钮。
- 只有当**主文件与镜像同时被删**（例如把整个项目目录还原）时才会丢，这种情况把 `Settings` 文件夹纳入备份即可。

> 提示：**重新编译前请先退出正在运行的程序**（否则 DLL 被占用会编译失败）。

配置文件是普通 JSON，可以手工编辑、提交到 Git 或团队共享（持仓成本、数量也能直接改文件）：

```json
{
  "version": 1,
  "watchlist": [
    { "symbol": "sh510500", "name": "中证500ETF", "selected": true },
    { "symbol": "sh600519", "name": "贵州茅台", "selected": true }
  ],
  "portfolio": {
    "maPeriod": 20,
    "buyDeviation": -5,
    "sellDeviation": 5,
    "visibleColumns": ["code", "name", "cost", "shares", "price", "value", "profit", "deviation", "signal"],
    "holdings": [
      { "symbol": "sh510500", "name": "中证500ETF", "cost": 6.2, "shares": 20000 },
      { "symbol": "sh600519", "name": "贵州茅台", "cost": 1420, "shares": 200 }
    ]
  },
  "parameters": { "symbol": "sh510500", "maPeriod": 20, "buyDeviation": -4, "sellDeviation": 5 },
  "providerId": "tencent"
}
```

**批量对比**：点「回测选中标的（N）」后按顺序逐只回测（同一套参数、同一个数据平台），
顶部表格汇总每只标的的偏离率与绩效，最后一列开始失败的行会直接显示原因（代码写错、停牌、接口异常等）；
点击任意一行，下方 KPI、三张图表、绩效指标、成交明细都会切换成该标的的结果。
汇总行会给出「N 只成功 · 平均策略收益 · 跑赢基准几只」，便于横向筛标的。

---

## 回测口径

策略逻辑与常见「偏离率网格 / 均值回归」实现保持一致：

```
偏离率 = (收盘价 - MA) / MA × 100%
买入：空仓 且 偏离率 ≤ 买入阈值（默认 -4%）
卖出：持仓 且 偏离率 ≥ 卖出阈值（默认 +5%）
```

成交假设（避免未来函数）：

1. 信号在**收盘后**产生，于**下一交易日开盘价**成交；
2. 买入按「可用资金 × 仓位比例」计算，取整到 **100 股**整数倍，并预留手续费；
3. 费用：双边佣金（默认万五，**单笔最低 5 元**）+ 卖出印花税（默认 0，ETF 免税；个股可设为 0.05%）；
4. 回测结束仍持仓的记为「持仓中」，按最后收盘价市值计入净值，不强制平仓；
5. 买入偏离率填正数、卖出填负数会被自动纠正（兼容旧写法）。

绩效计算：

- 年化收益 = `(1 + 总收益) ^ (365 / 自然日天数) - 1`
- 年化波动 = 日收益率标准差 × √252
- 夏普比率 = `(年化收益 - 2%) / 年化波动`
- 最大回撤取逐日净值峰谷差，并记录峰值 / 谷底日期

---

## 启动自动同步（打开即最新）

- **打开程序立刻拉一次实时价**：市值、盈亏、今日 / 本月至今统计、偏离率全部按最新价重算（休市时也刷新，取最新收盘价）
- **交易时段（工作日 09:15-11:35 / 12:55-15:05）自动开启日间监测**，并把频率压到最快档；1 秒档实际按 **600ms** 触发（单轮抓取 250~450ms，完成后立刻再拉），再快会被公开行情接口限流
- 非交易时段不自动监测；若上次退出时正在监测则恢复
- **收盘（15:05 后）自动停止监测**，避免无意义请求
## 自定义布局（类手机下拉通知栏）

程序启动默认**最大化**。持仓页标题右侧有「自定义」按钮，点开后可：

- **上下移动**：调整卡片顺序（右栏：概览标题 / 关键指标 / 持仓明细 / 持仓详情；左栏：持仓维护 / 偏离率参数 / 显示字段 / 行情）
- **点眼睛隐藏**：隐藏后的卡片不占空间，可从同一面板随时**重新加回来**
- **恢复默认**：一键回到出厂排布

布局写入 `settings.json` 的 `layout` 数组（`id` / `visible` / `order`），下次启动沿用；新增卡片只要在 `LayoutCatalog` 里登记一条、视图里给对应控件命名即可参与排序。
## 自绘窗体（类 Ursa 风格）

- 关闭 Windows 原生标题栏（`ExtendClientAreaToDecorationsHint` + `NoChrome`），顶栏即标题栏：左侧图标与名称、中间页面导航、右侧主题切换与窗口按钮
- 按住顶栏空白处可拖动，双击最大化 / 还原；保留系统缩放与贴边
- 顶部栏、内容区、面板统一用同一套设计令牌，白天 / 黑夜整体一致，不再出现「深色界面顶一条白标题栏」

## 白天 / 黑夜主题

顶栏最右侧有 **☀ 白天 / 🌙 黑夜** 按钮（与最小化 / 最大化 / 关闭同一组），点一下整套界面换色：

- 两套样式表 `Styles/Theme.Dark.axaml` 与 `Styles/Theme.Light.axaml`，运行时由 `ThemeManager` 整体替换（含输入框、下拉框、滚动条等 Fluent 控件）
- 代码里生成的 KPI 涨跌色、表格单元格前景、图例用可变画刷（`Palette`），换主题时只改颜色，已绑定的控件自动重绘，不会闪
- 主题选择写入 `settings.json` 的 `theme` 字段，下次启动沿用

![白天主题](docs/images/screenshot-portfolio-light.png)

> 顶栏副标题会显示 ``BUILD MM-dd HH:mm``，可用来确认当前运行的确实是最新编译的版本。

## 火绒 / 杀毒软件弹「未知程序」

如果每次双击 exe 都弹「未知程序，是否允许运行」，那是**杀毒软件**的拦截，不是 Windows：

- 本机装的是**火绒安全软件**，它会把每次重新编译出来的新 exe 当成未知程序询问一次
- 处理：火绒 → 右上角菜单 → **信任区** → 添加目录 → 选 `D:\VS\Avalonia\StockLab`
  （或只加 `src\StockLab.Desktop\bin\Debug\net8.0`）
- 若行情一直取不到，再到火绒 → 防护中心 → **联网控制** 里给同一个目录放行

> 这类弹窗与 exe 签名、manifest、UAC 都无关；Windows 的提示文字是「未知发布者」，
> 而「未知程序」是国产安全软件的措辞。

## 关于「无法验证发布者 / 安全警告」

这类弹窗有三种**完全不同的来源**，先定位来源再动手，否则会白改一通：

### 1. 程序所在目录被设成了「低完整性」级别（本项目实际遇到的情况）

Windows 对存放在**低完整性（Low Mandatory Level）**位置的可执行文件，一律按不受信任内容
处理，双击即弹「打开文件 - 安全警告：无法验证发布者」。此时签名、manifest、网络标记
全都无关 —— 把 `notepad.exe` 复制进该目录一样会弹。

- 诊断：`icacls "D:\VS" | findstr Mandatory`
  输出 `Low Mandatory Level` 即命中；输出 `Medium` 或根本没有该行则正常
- 为什么会中：目录被某次 `icacls ... /setintegritylevel Low` 或沙箱类工具改过，
  之后所有子目录、文件都通过继承带着 Low 标签，整棵树下每个 exe 都会弹
- 修复（目录的 WRITE_DAC 权限即可，一般无需管理员）：

  ```powershell
  icacls "D:\VS" /setintegritylevel (OI)(CI)Medium            # 修父目录，子项动态继承
  icacls "D:\VS\Avalonia\StockLab" /setintegritylevel (OI)(CI)Medium /T   # 子项残留显式标签时补一刀
  ```

- 验证：`icacls .\StockLab.Desktop.exe | findstr Mandatory` 应显示 `Medium`
- 一句话判据：把同一个 exe 复制到 `C:\Temp` 再双击 —— **不弹就是目录级问题**，与本项目无关

> 这也解释了「别的项目不弹、只有 `D:\VS` 下的弹」：那些项目位于 `D:\Document` 等
> 正常 Medium 目录中。

### 2. exe 带网络标记（Zone.Identifier）

如果 exe 是下载、网盘同步或别人拷贝过来的，Windows 会打上「来自网络」标记，
双击时弹「打开文件 - 安全警告」。这与 manifest 无关，代码也改不掉（弹窗出现在进程启动之前）：

- 编译时已加 `UnblockBuildOutput` / `UnblockPublishOutput` 目标（`Directory.Build.targets`），
  `bin` 与 `publish` 产物都会自动 `Unblock-File`，本机编译运行不会再弹
- 手动解除：右键 exe → 属性 → 勾选「解除锁定」，或 `Unblock-File .\StockLab.Desktop.exe`
- 确认是否带标记：`Get-Item .\StockLab.Desktop.exe -Stream Zone.Identifier`
- 给别人分发时无法靠代码消除，需购买正式代码签名证书（OV/EV）对 exe 签名

### 3. app.manifest 缺少 `requestedExecutionLevel` 声明

缺这一段时，Windows 会把程序当「旧版遗留程序」，走 UAC / 安装程序启发式判定，
可能弹「未知发布者」类提示，配置文件也可能被重定向到 VirtualStore。
`src/StockLab.Desktop/app.manifest` 已显式声明 `level="asInvoker"`、完整的
`supportedOS`（Vista → Win11）和高 DPI 设置，并移除了 .NET Framework 时代的
`applicationRequestMinimum` / `PermissionSet`（.NET 8 已不使用 CAS）；
程序集元信息也已补齐（`Company` / `Product` / `AssemblyTitle`），文件属性里显示
`JaSeq 股票管理`，不再是 `StockLab.Desktop`。

> 本地开发构建**不签名**，和普通 Avalonia 项目一样双击即可运行。
> 不要给开发用 exe 加自签名证书 —— 证书不受信任时反而会触发「无法验证发布者」。
> 需要对外分发时再考虑正式代码签名证书。

> 如果看到的是「Windows 已保护你的电脑」（SmartScreen），那是应用信誉库判断
> （新 exe 没有信誉积累），点「更多信息 → 仍要运行」即可；要彻底消除同样需要正式代码签名证书。

## 常见持仓软件功能与参数（详见 docs/portfolio-features.md）
## 数据平台

| 平台 | 标识 | 类型 | 说明 |
|------|------|------|------|
| 腾讯财经 | `tencent` | 在线·公开 | 分页拉取前复权日线，长期稳定，默认首选 |
| 同花顺 | `ths` | 在线·公开 | `10jqka` 公开行情接口，按年份回补前复权日线，个股与指数均可取 |
| 东方财富 | `eastmoney` | 在线·公开 | 一次请求返回整段区间，作为备用源 |
| 离线演示 | `demo` | 内置 | 确定性生成的行情，断网 / 演示时使用 |
| 本地 CSV | — | 本地 | 通过「导入 CSV」按钮加载任意日线文件 |

数据源在界面上可直接切换，默认「自动」会按 `腾讯 → 同花顺 → 东方财富` 依次尝试，
全部失败才回退离线演示数据，并在界面顶部提示降级原因。

> 各平台的「前复权」基准日期不同，同一标的的收益率会有细微差异，属于复权口径差异而非 bug。
> 接入细节、限频、CORS 与商用接口（同花顺 iFinD）说明见 [docs/data-providers.md](docs/data-providers.md)。

---

## 多端发布

| 平台 | 状态 | 命令 |
|------|------|------|
| Windows / macOS / Linux | ✅ 已构建运行验证 | `pwsh scripts/build-desktop.ps1 -Runtime win-x64` |
| Android | 🧱 工程完整，需安装 workload 后构建 | `dotnet workload install android` → `pwsh scripts/build-android.ps1` |
| Web (WASM) | 🧱 工程完整、可编译发布，运行需完整 wasm 工具链 | `dotnet workload install wasm-tools` → `pwsh scripts/build-web.ps1` |

```powershell
# 桌面版（框架依赖，产物在 artifacts/desktop-win-x64）
pwsh scripts/build-desktop.ps1

# 自包含单目录发布（目标机无需安装 .NET）
pwsh scripts/build-desktop.ps1 -SelfContained

# Web 版
pwsh scripts/build-web.ps1
python -m http.server 8099 --directory artifacts/web

# Android APK
pwsh scripts/build-android.ps1
```

**各端注意点**

- 桌面端把日志写入 `程序目录/Logs/`，只读目录会静默降级，不影响使用。
- Web 端受浏览器同源策略限制，腾讯 / 同花顺 / 东方财富接口均无 CORS 响应头，
  直连会被拦截；如需在浏览器里用真实行情，请自建代理（见数据源文档）或使用离线演示数据。
- Android 端首次启动需要联网权限（已在 Manifest 声明），窄屏自动进入抽屉布局。

---

## 工程结构

```
StockLab/
├─ StockLab.sln
├─ Directory.Build.props        # 统一 LangVersion / Nullable / 包版本
├─ Directory.Build.targets      # 关闭 Avalonia 构建遥测（离线环境会报错）
├─ global.json                  # 固定 .NET 8 SDK，保证 wasm / android 构建一致
├─ src/
│  ├─ StockLab.Core/            # 回测内核（无 UI 依赖，可单独复用）
│  │  ├─ Models/                # Bar、BarSeries、指数清单、参数、结果、指标、持仓、配置
│  │  ├─ Indicators/            # SMA 与偏离率
│  │  ├─ Backtest/              # 撮合引擎 + 绩效计算
│  │  ├─ Data/                  # 平台注册表、腾讯/同花顺/东财/演示/CSV 数据源
│  │  ├─ Storage/               # settings.json 读写（自选股、持仓、参数持久化）
│  │  └─ Services/              # BacktestService（回测）、PortfolioService（持仓看板）
│  ├─ StockLab.UI/              # 共享界面层（Avalonia）
│  │  ├─ Styles/Theme.axaml     # 设计令牌与控件样式
│  │  ├─ Controls/              # 自绘图表控件 ChartView（K线/折线/色带/十字光标）
│  │  ├─ ViewModels/            # MainViewModel、PortfolioViewModel、表格列/行模型
│  │  ├─ Views/                 # MainView（响应式）+ PortfolioView + MainWindow
│  │  └─ Common/                # MVVM 基类、命令、格式化、配色、图表构建
│  ├─ StockLab.Desktop/         # 桌面宿主（Serilog + Avalonia.Desktop）
│  ├─ StockLab.Browser/         # Web 宿主（WASM + wwwroot）
│  └─ StockLab.Android/         # Android 宿主（MainActivity + 资源）
├─ tests/StockLab.Tests/        # xunit 测试
├─ tools/
│  ├─ StockLab.SelfTest/        # 反射式测试运行器（无 VSTest 环境可用）
│  ├─ StockLab.Snapshot/        # 无头渲染截图工具（生成文档截图）
│  └─ make-icons.py             # 生成 .ico / Android mipmap 图标
├─ scripts/                     # 各平台构建脚本
└─ docs/                        # 数据源接入文档与截图
```

### 分层与扩展点

- **内核对 UI 零依赖**：`StockLab.Core` 只依赖 BCL，可以单独给 CLI / 服务端 / 小程序复用。
- **一次写、多端跑**：`StockLab.UI` 只依赖 Avalonia，桌面 / Web / Android 三个宿主各 20 行左右。
- **数据源可插拔**：实现 `IBarSource` 并在 `DataProviderRegistry` 注册一条 `DataProviderInfo`，
  界面下拉框、自动降级链、说明文案会自动生效。
- **图表自绘**：`ChartView` 直接基于 `DrawingContext` 渲染，不依赖第三方图表库，
  WASM / Android 下同样可用。

新增一个数据平台的最小改动：

```csharp
// 1) 实现接口
public sealed class MyBarSource : IBarSource
{
    public string Name => "我的行情";
    public bool IsOffline => false;

    public async Task<BarSeries> GetDailyBarsAsync(
        SymbolInfo symbol, DateTime from, DateTime to, CancellationToken ct = default)
    {
        // 请求你的接口，返回按日期升序的前复权日线
        return new BarSeries { Symbol = symbol.TencentId, Name = "名称", SourceName = Name, Bars = bars };
    }
}

// 2) 在 DataProviderRegistry.All 里追加一条
new DataProviderInfo
{
    Id = "mine",
    Name = "我的行情",
    Vendor = "自建",
    Kind = DataProviderKind.Online,
    Note = "内部行情服务，支持前复权日线。",
    Source = new MyBarSource(),
},
```

---

## 测试

```powershell
dotnet test StockLab.sln                # 有 VSTest 环境时
dotnet run --project tools/StockLab.SelfTest   # 受限环境 / CI 冒烟
```

覆盖范围：

- 均线与偏离率计算（含预热期空值）
- 买入股数取整、最低佣金、印花税
- **信号在收盘产生、次日开盘成交**的时点正确性
- 净值 = 现金 + 持仓市值的一致性、持仓不重复建仓
- 胜率 / 盈亏比 / 回撤等指标口径
- 参数归一化（正负号写反、区间颠倒、周期越界）
- 同花顺 JSONP 解析、CSV 解析、代码解析、平台注册表
- 配置持久化：写入 / 读回 / 文件损坏回退 / 无目录降级
- 持仓看板：市值 / 盈亏 / 日收益 / 月收益（上月收盘基准）/ 周期收益 / 量比 / 偏离率与买入卖出信号、组合汇总与权重

---

## 免责声明

行情来自第三方公开接口，仅用于学习研究，**不构成任何投资建议**。
历史回测结果不代表未来收益，据此操作风险自担。请遵守各数据平台的接口使用条款，控制请求频率。
