# JaSeq 持仓统筹（StockLab）

**持仓统筹 + 偏离率量化**工具：一边管理自己的持仓（成本、数量、总收益、日 / 月 / 周期收益、量能、偏离率），
一边用「收盘价相对均线的偏离率」做策略回测。一套代码同时面向
**桌面（Windows / macOS / Linux）× Web(WASM) × Android**。

> **Agent 默认配置 / 基础设计：** 见 [AGENTS.md](AGENTS.md)（DSH 等 agent 进入仓库会自动加载）。默认禁止自动发布；只有用户在当前对话中明确要求发布更新到 GitHub 后，才可手动运行 Release workflow，普通 push 和版本 tag 都不再触发发布。

界面采用 LuminaUI 风格的量化终端：侧栏五个页面——**持仓总览**（默认）、**回测分析**、**板块分析**、**连板天梯**、**设置**。
持仓表的每一列都是一个「字段标签」，可以按需勾选显示 / 隐藏；窄屏自动切换为上下布局，
桌面、平板、手机共用同一套视图。

### LuminaUI 统一界面（2026-12-16）

界面层基于 [LuminaUI 0.7.0](https://github.com/j4587698/LuminaUI)（Avalonia 12.2）。Windows 与 Android 共用同一个外壳与同一份导航，设置页为宽屏双列 / 窄屏单列。

- **≥ 1500px**：展开 232px 侧栏；**768–1500px**：收成 64px 图标栏；**< 768px**：抽屉导航（点选后自动收起）。
- Windows 使用集成的 Lumina 标题栏；Android 的深浅色会同步状态栏 / 导航栏图标明暗。
- 主题切换位于顶栏 / 侧栏底部 / 手机抽屉底部；设置页保留「跟随系统 / 深色 / 浅色」三态。
- Android 最低版本为 **Android 14（API 34）**（项目按要求只支持 Android 14 及以上），
  AppBuilder 定制移至 `src/StockLab.Android/Application.cs`。

![桌面持仓总览 · 深色](docs/images/lumina-desktop-dark.png)

![桌面持仓总览 · 浅色](docs/images/lumina-desktop-light.png)

桌面设置页（宽屏双列）：

![桌面设置](docs/images/lumina-desktop-settings.png)

<p>
  <img src="docs/images/lumina-android-home.png" width="300" alt="Android 持仓总览" />
  <img src="docs/images/lumina-android-drawer.png" width="300" alt="Android 抽屉导航" />
</p>

更多： [1280px 紧凑图标栏](docs/images/lumina-desktop-rail.png) · [Android 设置页（深色）](docs/images/lumina-android-settings.png)

> 以上截图均为当前 LuminaUI 界面（2026-12-28 用当前代码重新截取；Android 三张为 Android 14 模拟器实拍）。

### 2026-12-31 新增：板块强度分析 + Android 更新断点续传

- **板块分析页**：读取东方财富概念 / 行业板块全量列表，剔除「昨日连板 / 涨停统计 / ST / 融资融券」等交易型或成分集合后，
  按当日速览强度 + 成交额 + 今日涨幅 + 关注主题关键词（量子 / 创新药 / CPO / PCB 等）初筛出约 30 个重点板块，并发拉取近 3 个月日线（数据源优先东方财富 push2test CDN，push2/push2his 为备用）；展示 3 月 / 1 月 / 5 日涨跌、
  主力净流入、换手、涨跌家数、今日龙头、阶段信号（主升趋势 / 高位回调 / 底部反转 / 弱势下行 / 震荡）与 3 个月迷你走势。
  点击任一板块（含搜索到的量子科技 / 创新药 / CPO / PCB 等）按需加载详情：走势曲线、相对沪深300、最大回撤、年化波动、
  区间高低点、最佳 20 日阶段、强度拆解与近 3 个月领涨龙头；支持「全部速览」、搜索与按强度 / 近1月 / 近3月 / 今日涨幅 / 主力净流入排序。
  强度口径：动量 30% + 趋势 20% + 相对沪深300 15% + 资金 15% + 广度 10% + 活跃度 10% − 回撤/波动风险扣分（0-12）。
- **Android 更新下载加速与断点续传**：支持 HTTP Range 分片并行下载（最多 4 连接）、单分片断线自动重试、跨镜像续传；
  取消 / 断网 / 应用被杀时保留 `.partN` 分片与状态，下次点击从已有进度继续，合并完成后统一校验大小与 SHA-256，校验失败自动丢弃重下。

### 2026-12-17 修复

- **连板天梯不再依赖「今天必须开盘」**：盘前 / 周末 / 节假日今日涨停池为空时，自动向前找最近一个有数据的交易日作为主表，
  再用它的前一交易日做「上一交易日连板对照」；标题会明确写「最近交易日」，不会空白。
- **提醒策略真正可用**：价格 ≥ / 价格 ≤ / 偏离率 ± / 异动线四类条件；可新增、编辑、启停、删除；
  自选和提醒专用标的会一起抓报价、按规则自己的均线周期求值，开启监测或手动刷新都会每轮检查，触发后弹出底部提醒气泡。
- **手机 / PC 持仓页统一**：删除独立的手机简化版，手机也使用同一个 `PortfolioView`，因此手机也能看
  K 线 / 成交量 / 资金流向、风险指标、盘口五档、热门板块、资讯和完整提醒策略；
  窄屏仅自动重排（KPI 2 列、动作换行、悬浮「＋」），手机隐藏「大屏 / 浮窗」这两个桌面专属入口。
- **异动空间按你的口径重做**：取最近 30 个交易日真实收盘，逐日滚动计算 T+1..T+10 的 10 日 / 30 日累计涨幅约束价
  （主板 +100%/+200%，创业板 / 科创板 +150%/+300%），取先触发者；「可涨点数」= 该日异动价 − 当前价，
  高亮未来 10 日的最大绕异动点数（元）与对应 T+ 日和空间百分比。旧版固定 10 日 / 30 日异动线表已替换。
- **识图导入持仓已移除**：AI/OCR 相关依赖（RapidOcrNet、ONNX Runtime、内嵌模型）、截图选择器、解析器与待确认导入界面全部删除，
  持仓统一在左侧「持仓维护」手工录入（或点击表格行载入后修改保存），APK 体积回到约 77 MB。
- **分析面板改为 Tab 切换**：因子诊断 / 风险指标 / K线详情 / 盘口五档 / 热门板块 / 异动空间 / 相关资讯集中在一张卡片里，
  点标签即可上下对照切换，一次只显示一个页，页面高度明显减少；默认停在「K线详情」，窄屏标签自动换行。
- **持仓因子诊断（价量因子）**：新增「因子诊断」Tab，只用现有日线与沪深300基准、不引入新依赖：
  每只持仓显示权重、20/60/120 日动量（表内显示 60 日）、相对沪深300的 RS20/RS60、MA20/MA60 趋势、RSI(14)、MACD(12,26,9) 柱、
  ADX(14)、20/60 日年化波动、ATR14%、5日/前20日均量比、60日夏普（无风险 2%）、250日最大回撤、Beta/相关（250日）、风险贡献与综合分；
  组合层显示最大权重、前五权重、HHI、等效持仓数、60日协方差年化波动、加权Beta、风险贡献最高持仓。
  综合分 = 当前持仓组内百分位加权（动量30% + RS60 20% + 趋势15% + 低波15% + 夏普20%），只作相对比较，不是收益预测；不含基本面。

### 2026-12-18 新手说明 + 标准指标

- **新手说明默认打开，可在设置页关闭**：设置页新增「新手说明」开关，开启时在因子诊断、风险指标、K 线均线、异动空间、偏离率参数、
  回测策略参数、提醒策略条件旁显示「这个参数看什么、影响什么」的小字说明；关闭后这些说明自动折叠，只保留数据与参数，
  开关保存在 `settings.json` 的 `showHelpHints`（旧配置缺省时默认打开）。
- **手机端统计卡不再单列浪费宽度**：因子摘要、风险指标由 `WrapPanel + MinWidth` 改为 `UniformGrid`，手机（<720px）固定 2 列、
  桌面 3 列（`PortfolioView.ApplyPhoneLayout` 按宽度设置 `FactorStatsPanel` / `RiskStatsPanel` 的 Columns），窄屏半屏空白的问题已消除。
- **手机端大数字 / 金额不再截断**：持仓表 23 个字段的列宽按数值位数加宽（盈亏、盈亏率、市值、成本额、各周期涨幅、成交量等）；
  顶部 KPI 的数值改用 `Viewbox`（`StretchDirection=DownOnly`），千万 / 亿级盈亏在手机 2 列卡片中会自动缩小到整行显示，不再省略或折行。
- **因子诊断新增三个标准指标**：RSI(14)（Wilder，>70 偏热 / <30 偏冷）、MACD(12,26,9) 柱 = 2×(DIF−DEA)（由负转正偏多、由正转负偏空）、
  ADX(14)（>25 趋势较强 / <20 多为震荡）。三者均纯由现有日线计算，数据不足显示「—」；不计印花税与佣金。

因子诊断与新手说明（当前 LuminaUI）：

![因子诊断与新手说明](docs/images/lumina-desktop-factor.png)

---

## 功能特性

| 类别 | 内容 |
|------|------|
| 持仓管理 | 每只标的可录入 **成本价 + 数量**，自动算市值、成本额、盈亏、盈亏率；点表格任意一行可载入编辑 |
| 因子诊断 | 持仓因子体检：60日动量 / RS60、趋势、RSI14、MACD柱、ADX14、年化波动、ATR、量比、夏普、最大回撤、Beta、组内综合分；组合集中度 HHI / 等效持仓数 / 风险贡献最高持仓（纯日线，无外部数据依赖） |
| 新手说明 | 默认打开：在因子、风险指标、均线、偏离率、回测与提醒参数旁解释「看什么 / 影响什么」；设置页可一键关闭并持久化 |
| 组合汇总 | 总市值、总成本、总盈亏、**今日盈亏**、**本月盈亏**、涨跌分布，全部带金额与比例 |
| 可配置字段 | 23 个字段标签（基础 / 收益 / 周期 / 量能 / 偏离率 / 其他），勾选即显示、取消即隐藏，显示状态随配置保存 |
| 周期与量能 | 5 / 10 / 20 / 60 日涨跌幅、当日成交量、5 日均量、量比（当日量 ÷ 前 5 日均量） |
| 偏离率 | 每只持仓按可配置的均线周期与买入 / 卖出阈值计算偏离率与信号（买入区 / 卖出区 / 持有区） |
| 持仓详情 | 点任意持仓行看该标的**区间 K 线**：MA5/10/20/60 可任选多条叠在一张图、成交量柱 + 5 日均量、主力资金（今日 / 5 日 / 20 日净流入、超大单） |
| 主题 | 白天 / 黑夜一键切换（顶栏 / 侧栏底部 / 抽屉底部），配色与图表、KPI、表格同步换色，选择随配置保存 |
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
| 版本更新 | PC 绿色版与 Android 14+ 都在「设置 → 版本更新」从 GitHub Releases 检查新版本并校验 SHA-256；PC 自动重启替换（失败自动回滚，保留 Settings / Logs），Android 启动时自动检查并交给系统安装器确认安装 |

### LuminaUI 页面预览

桌面总览与设置见文首；下面是其它主要 LuminaUI 页面（2026-12-28 截取）：

回测分析页：参数面板 + KPI + 三联图表 + 绩效指标 + 成交明细。

![回测分析 · LuminaUI](docs/images/lumina-desktop-backtest.png)

多标的对比：一套参数同时跑多只标的，点击任意一行切换到该标的的明细图表：

![多标的对比 · LuminaUI](docs/images/lumina-desktop-compare.png)

连板天梯：涨停复盘、连板梯队与上一交易日断板对照：

![连板天梯 · LuminaUI](docs/images/lumina-desktop-ladder.png)

窄屏（手机 / 平板）自动改为上下布局；Android 14+ 与桌面共用同一套 Lumina 导航和持仓页（文首为当前 Android 模拟器截图）。

---

## 快速开始

```powershell
# 1) 还原 + 构建
dotnet build StockLab.sln

# 2) 运行桌面端
dotnet run --project src/StockLab.Desktop

# 3) 跑单元测试（179 个用例，覆盖信号时点、撮合、费用、指标、持仓收益、实时行情解析、配置持久化、GitHub 更新器、断点续传、板块强度）
dotnet run --project tools/StockLab.SelfTest

# 4) 联网实测各数据平台是否可用
dotnet run --project tools/StockLab.SelfTest -- --live
```

> 首次构建需要联网还原 NuGet 包（Avalonia 12.2.0、LuminaUI 0.7.0、Serilog、xunit 等）。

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

## 板块热力 · 涨停梯队 · 盘口 · 相关文章

- **今日热门板块**：东财行业板块涨跌榜，磁贴热力图（底色随涨幅加深），多主机轮询 + 上次结果缓存兜底
- **涨停梯队**：涨停池按连板高度分层（5连板 / 4连板 / … / 首板），角标标识 **一字**（开盘即封未开板）、**断板**（炸板池）、**回封**（开板后回封）
- 换手率与量比走腾讯行情（38 / 49 字段），避开东财 push2 的偶发限流
## 盘口 · 相关文章 · 金额单位

- **盘口五档**：选中标的自动拉买卖各五档（腾讯实时接口），价格红买绿卖、挂单量按比例画条，手数按量级显示（万 / 亿）
- **相关文章 · 热点**：按标的名称搜东方财富资讯，列出时间 / 来源 / 标题 / 摘要，可「打开」原文
- **金额单位**：资金流、挂单量等大数按 **亿 / 千万 / 百万 / 万** 缩写（`Format.AmountShort`），一眼能看出量级
## 设置页（外观 · 新手说明 · 数据备份 · 版本更新 · 数据源）

从左侧 Lumina 导航（手机端是抽屉）点「设置」进入；设置页宽屏双列、窄屏单列，改动即时写入 `settings.json`：

| 配置 | 说明 | 生效方式 |
|------|------|----------|
| **外观** | 跟随系统 / 深色 / 浅色三态 | 立即换色并保存 |
| **新手说明** | 参数旁「看什么、影响什么」解释的总开关（默认开） | 立即生效并保存 `showHelpHints` |
| **数据备份** | 导出 / 导入配置（导入覆盖当前配置） | 手动操作 |
| **版本更新** | PC 与 Android 从 GitHub Releases 检查新版本（公开仓库）；下载后校验 SHA-256。PC 自动重启替换并保留 Settings / Logs；Android 启动自动检查一次，点击后由系统安装器确认安装 | 点「检查更新」/「下载并更新到 vX」；Android 需按系统提示允许安装未知应用。完整说明见 [docs/github-releases.md](docs/github-releases.md) |
| **快捷键** | 桌面端默认 `Ctrl+Alt+F`，用于显示 / 隐藏浮窗；支持 Ctrl / Alt / Shift / Win + A-Z / 0-9 / F1-F24、方向键与符号，输入后点「应用热键」 | Win32 `RegisterHotKey`，注册失败会提示（被占用等）；手机端隐藏此卡片 |
| **实时行情源优先级** | 东方财富·实时 / 腾讯财经·实时，↑↓ 调整；排前面的先发请求，其余备用同时竞速 | 立即生效 |
| **日线数据源优先级** | 腾讯 / 同花顺 / 东方财富，↑↓ 调整 | 下次取数生效 |

配置字段：`theme`、`showHelpHints`、`hotkeyToggleFloat`、`realtimePriority[]`、`dailyPriority[]`。设置页当前截图见文首「桌面设置」；Android 的深色设置页见「更多」里的链接。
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

![持仓详情 · LuminaUI 分析面板](docs/images/lumina-desktop-detail.png)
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

![大屏监测](docs/images/lumina-monitor.png)

![浮窗监测](docs/images/lumina-float.png)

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
| Windows / macOS / Linux | **解决方案根目录**的 `Settings\settings.json`（例：`D:\VS\Avalonia\StockLab\Settings\settings.json`）；每次保存同时往 `bin\Debug\net10.0\Settings\settings.json` 写一份镜像。发布后没有 .sln 时主目录落在 exe 同级的 `Settings\` |
| macOS / Linux | 同上（`Environment.SpecialFolder.ApplicationData` 对应目录） |
| Android | 应用私有目录（`SpecialFolder.ApplicationData`） |
| Web(WASM) | 浏览器不支持文件系统，配置仅在本次会话内有效，界面会明确提示 |

**数据安全**（配置不放在 bin 里，编译不会丢）：

- **主文件**：解决方案根目录的 `Settings\settings.json`（`D:\VS\Avalonia\StockLab\Settings\settings.json`）——它不在 `bin` 下，`dotnet build` / `Rebuild` / VS「清理」都不会动它。
- **镜像**：每次保存同时写 `src\StockLab.Desktop\bin\Debug\net10.0\Settings\settings.json`，方便你在调试目录里直接看到、编辑同一份配置。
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
## Lumina 窗口外壳

- 桌面主窗口使用 LuminaUI 的 `LuminaWindow`，主体使用 `LuminaShell + LuminaNavigationView`；不再维护旧的自绘标题栏 / 横向顶栏 / 底部导航
- ≥1500px 展开 232px 侧栏；768–1500px 收成 64px 图标栏；<768px（手机 / 窄窗口）使用抽屉导航，点选后自动收起
- Windows 使用集成的 Lumina 标题栏（图标、最小化 / 最大化 / 关闭），保留系统拖动、缩放与最大化 / 还原；Android 状态栏 / 导航栏图标随深浅色切换
- 顶部、内容区与卡片统一使用 Lumina 设计令牌，白天 / 黑夜整体一致，不再出现「深色界面顶一条白标题栏」

## 白天 / 黑夜主题

顶栏右侧有 **☀ 白天 / 🌙 黑夜** 按钮（侧栏底部和手机抽屉底部也可切换），设置页还提供「跟随系统 / 深色 / 浅色」三态；点一下整套界面换色：

- 两套样式表 `Styles/Theme.Dark.axaml` 与 `Styles/Theme.Light.axaml`，运行时由 `ThemeManager` 整体替换（含输入框、下拉框、滚动条等 Fluent 控件）
- 代码里生成的 KPI 涨跌色、表格单元格前景、图例用可变画刷（`Palette`），换主题时只改颜色，已绑定的控件自动重绘，不会闪
- 主题选择写入 `settings.json` 的 `theme` 字段，下次启动沿用；白天效果见文首 [桌面持仓总览 · 浅色](docs/images/lumina-desktop-light.png)

> 顶栏副标题会显示 ``BUILD MM-dd HH:mm``，可用来确认当前运行的确实是最新编译的版本。

## 火绒 / 杀毒软件弹「未知程序」

如果每次双击 exe 都弹「未知程序，是否允许运行」，那是**杀毒软件**的拦截，不是 Windows：

- 本机装的是**火绒安全软件**，它会把每次重新编译出来的新 exe 当成未知程序询问一次
- 处理：火绒 → 右上角菜单 → **信任区** → 添加目录 → 选 `D:\VS\Avalonia\StockLab`
  （或只加 `src\StockLab.Desktop\bin\Debug\net10.0`）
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

- 验证：`icacls .\JaSeq 持仓统筹.exe | findstr Mandatory` 应显示 `Medium`
- 一句话判据：把同一个 exe 复制到 `C:\Temp` 再双击 —— **不弹就是目录级问题**，与本项目无关

> 这也解释了「别的项目不弹、只有 `D:\VS` 下的弹」：那些项目位于 `D:\Document` 等
> 正常 Medium 目录中。

### 2. exe 带网络标记（Zone.Identifier）

如果 exe 是下载、网盘同步或别人拷贝过来的，Windows 会打上「来自网络」标记，
双击时弹「打开文件 - 安全警告」。这与 manifest 无关，代码也改不掉（弹窗出现在进程启动之前）：

- 编译时已加 `UnblockBuildOutput` / `UnblockPublishOutput` 目标（`Directory.Build.targets`），
  `bin` 与 `publish` 产物都会自动 `Unblock-File`，本机编译运行不会再弹
- 手动解除：右键 exe → 属性 → 勾选「解除锁定」，或 `Unblock-File .\JaSeq 持仓统筹.exe`
- 确认是否带标记：`Get-Item .\JaSeq 持仓统筹.exe -Stream Zone.Identifier`
- 给别人分发时无法靠代码消除，需购买正式代码签名证书（OV/EV）对 exe 签名

### 3. app.manifest 缺少 `requestedExecutionLevel` 声明

缺这一段时，Windows 会把程序当「旧版遗留程序」，走 UAC / 安装程序启发式判定，
可能弹「未知发布者」类提示，配置文件也可能被重定向到 VirtualStore。
`src/StockLab.Desktop/app.manifest` 已显式声明 `level="asInvoker"`、完整的
`supportedOS`（Vista → Win11）和高 DPI 设置，并移除了 .NET Framework 时代的
`applicationRequestMinimum` / `PermissionSet`（.NET 8 已不使用 CAS）；
程序集元信息也已补齐（`Company` / `Product` / `AssemblyTitle`），文件属性里显示
`JaSeq 持仓统筹`，不再是 `StockLab.Desktop`。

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

### GitHub Releases 免费发布与安装（PC + Android）

不需要自建更新服务器：**公开仓库的 GitHub Releases 就是安装包仓库和版本源**，
`.github/workflows/release.yml` 在 GitHub 免费的 `windows-latest` runner 上同时构建 PC 自包含绿色包和已签名的 Android 安装包并发布。
首次使用需把仓库设为 **Public**（私有仓库的 Release 资产匿名请求会 404），并确保已启用 Actions。

> **发布门禁：** 只有用户在当前对话中明确要求“发布更新到 GitHub”时，才能运行发布 workflow。
> 改代码、构建、测试、写文档、提交或推送 master 都不构成发布授权；不要顺手打 tag、创建 Release 或发新版本。
> **push tag 不再触发发布**。收到明确发布指令后，在 GitHub Actions → **Release PC and Android** → **Run workflow**，
> 填写 `version`（例如 `1.0.4`）并把 `confirm_publish` 选为 **`PUBLISH`**；不做发布时不要运行该 workflow。
> 详细规则与 agent 默认配置见 [AGENTS.md](AGENTS.md)。

版本号由手动 workflow 的 version 输入注入（不用手改 csproj），资产用文件名明确区分两个平台：

| 平台 | Release 下载资产 | 安装方式 |
|------|------------------|----------|
| **PC · Windows 10/11 x64** | `StockLab-<版本>-pc-win-x64.zip` | 解压整个文件夹到有写入权限的位置，运行 `JaSeq 持仓统筹.exe`。内置 **设置 → 版本更新**：点「检查更新」读取 `latest.json`，有新版本时点「下载并更新到 vX」，校验 SHA-256 后自动重启、保留 `Settings` / `Logs`，启动失败自动回滚 |
| **Android 14+** | `StockLab-<版本>-android.apk` | 首次传到手机，允许「安装未知应用」后安装。之后应用会启动时自动检查（也可在 **设置 → 版本更新** 手动点「检查更新」）；点「下载并更新到 vX」会下载并校验 APK，再打开系统安装器，用户确认安装即可覆盖升级。普通 Android 应用不能静默覆盖自身；APK 由 CI 用仓库 Secrets 中的个人签名密钥签名 |

另外还有两份同名 `.sha256` 校验文件与机器可读更新清单 `latest.json`（`win-x64` 给 PC 更新器，`android` 给 Android 更新器；两边都先校验 SHA-256 再安装）。
PC 自动替换只支持可写的 Windows 绿色版目录（不要放到 `bin\Debug` 或只读的 Program Files），其他情况可打开发布页手动下载。
Android 直连 GitHub 失败时会**自动回退**到两个公开免费下载代理 `ghproxy.net` / `gh-proxy.com`（仅 Android，官方源优先；Windows 更新器不使用第三方代理）。下载的 APK 仍必须通过 `latest.json` 的 SHA-256 校验，并由 Android 系统安装器校验与已安装版本相同的 keystore 签名；若代理也不可达，可在手机系统里开启代理 / VPN 后重试，或点「打开发布页」手动下载最新 `android.apk`。

详细步骤、资产格式与排障（404 / 超时 / 更新回滚日志）见 [docs/github-releases.md](docs/github-releases.md)。

**各端注意点**

- 桌面端把日志写入 `程序目录/Logs/`，只读目录会静默降级，不影响使用。
- Web 端受浏览器同源策略限制，腾讯 / 同花顺 / 东方财富接口均无 CORS 响应头，
  直连会被拦截；如需在浏览器里用真实行情，请自建代理（见数据源文档）或使用离线演示数据。
- Android 端首次启动需要联网权限（已在 Manifest 声明），窄屏自动进入抽屉布局；应用内更新复用 GitHub Releases，直连失败会自动尝试公开下载代理（系统代理 / VPN 也可帮助访问）。

---

## 工程结构

```
StockLab/
├─ StockLab.sln
├─ Directory.Build.props        # 统一 LangVersion / Nullable / 包版本
├─ Directory.Build.targets      # 关闭 Avalonia 构建遥测（离线环境会报错）
├─ global.json                  # 固定 .NET 10 SDK，保证 wasm / android 构建一致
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

## Android 打包（按需手动发布）

桌面开发时的 `dotnet build StockLab.sln` **不包含 Android 项目**（保持 3 秒级构建）。需要出包时再执行：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-android-release.ps1
# 指定版本号：
powershell -ExecutionPolicy Bypass -File scripts\build-android-release.ps1 -Version 1.0.1 -VersionCode 2
```

产物：`dist\JaSeq 持仓统筹.apk`（Release，47 MB 左右，用 `keystore\stocklab.jks` 签名）。

- 签名配置由 `keystore\signing.props` 注入（从 `keystore\keystore-secrets.txt` 生成，均不入库）；文件不存在时退回调试签名
- 单独构建 Android 项目（Debug）只产出 `bin\Debug\net10.0-android\*-Signed.apk`，不会再自动覆盖 `dist`
