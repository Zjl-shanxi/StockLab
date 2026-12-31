# AGENTS.md — JaSeq 持仓统筹（StockLab）

本地量化/持仓桌面 + Android + WASM 共用 UI 的 Avalonia 应用。改代码前先读这一页就够了。

> 本文件是 StockLab 的**仓库级基础设计文档**，也是所有新 agent 会话的默认配置。
> DSH 会在新会话 / 恢复会话时自动加载项目根目录的 `AGENTS.md`（同类入口还有 `CLAUDE.md` 等）；
> 任何 agent 在修改、构建、测试、提交或发布前都必须遵守本文件。**发布门禁见第 0 节，优先级最高。**

## 0. 最高优先级：发布门禁（默认禁止发布）

**只有用户在当前对话中明确、单独地要求“发布更新到 GitHub”（同义明确说法：发版、发布新 Release、把新版本发到 GitHub）时，才允许执行 PC 与 Android 的 GitHub 发布流程。**

以下都不构成发布授权，只能做用户当前要求的开发动作，绝不能顺手发布：

- “改代码 / 修 bug / 加功能”“构建 / 跑测试 / 检查 / 截图”“更新 README / 文档 / 截图”“提交 / commit / push / sync 代码到 master”“看看更新有没有问题”“本地验证更新器”；
- 之前对话里的发布授权、以前发过 v1.0.x、仓库里已有 release workflow、测试通过、想验证发布流程、或者觉得“顺便发一版”；
- 用户只是泛泛地说“更新一下 / 同步一下”，没有明确说发布到 GitHub。含糊时先不发布并向用户确认。

**没有当前用户明确发布授权时（默认状态），禁止：**

- 创建 / 推送版本 tag：`git tag v...`、`git push origin v...`、GitHub API 创建 tag / ref；
- 运行 `.github/workflows/release.yml`：Actions 的 Run workflow、`workflow_dispatch` API、`gh workflow run` 或任何自动触发尝试；
- `gh release create / edit / delete / upload`、GitHub API 创建 / 修改 / 删除 Release 或资产；
- 上传 / 替换 PC zip、Android APK、`.sha256`、`latest.json` 或修改 Release 说明；
- 以“验证更新流程”“测试自动更新”为名操作真实 GitHub Release。更新器验证只能用本地隔离 HTTP feed、临时目录和 Debug 测试包，不能碰真实 Release。

普通 `git push` 源码 / 文档用于保存开发成果可以，但它**不会触发发布，也不是发布许可**；不要创建或推送版本 tag 来试图发布。

**只有获得当次明确授权后，才执行“发布更新清单”（默认同时发布 PC 与 Android；用户明确限定范围时按用户范围）：**

1. 确认要发布的提交与新版本号；用户没指定版本时，用 GitHub 最新发布版本的下一个 `MAJOR.MINOR.PATCH`。不要为发版手改 `Directory.Build.props` 的版本号。
2. 预检：`dotnet build StockLab.sln` 通过、SelfTest 全部通过（当前期望 179 个用例；合法新增测试后同步更新期望）、Android 能编译；不要把未验证的版本发出去。
3. 触发方式只有手动 dispatch：在 GitHub Actions → **Release PC and Android** → **Run workflow**，填 `version`（x.y.z，不带 v）并把 `confirm_publish` 选为 **`PUBLISH`**；或者由维护者 / 当次获授权 agent 调用带同样两个输入的 `workflow_dispatch` API。**push tag 不会再触发发布**，不要创建 / 推送真实版本 tag 来“发布”。
4. 等待并核验：workflow 成功创建非 draft / 非 prerelease 的 Latest Release；五个资产齐全（PC zip + sha256、Android APK + sha256、`latest.json`）；`latest.json.version` 与新版本一致，两个平台下载文件的 SHA-256 与清单 / `.sha256` 一致；APK `versionName` 等于版本、`versionCode = major*1000000 + minor*1000 + patch`，签名 keystore 与既有版本一致。
5. 向用户报告 Release 链接、版本、两端资产和验证结果。**发完当前这一个版本就停止**，绝不顺手递增 tag 再发一版；另一个版本必须等用户新的明确发布指令。
6. 发布后发现严重问题也不要自动删改已发布 tag / Release 或直接补发替代版本：先报告用户。已发布内容不可变；后续版本走新版本号和新授权。

> `confirm_publish` 只是防止误触的机械闸门，**不是用户授权的替代品**。没有当前对话用户明确指令时，不能填写 `PUBLISH`；即使用户以前授权过其它版本，也不向新版本扩展。

## 1. 基础设计（产品边界与更新链路）

- **产品**：JaSeq 持仓统筹 / StockLab，本地优先的 A 股持仓统计与偏离率回测工具；当前正式发布的客户端是 **Windows x64 绿色版（PC）** 与 **Android 14+（API 34）**，Web(WASM) 共享 UI 内核但无应用内更新。
- **技术栈**：.NET 10（本机 `D:\dotnet10\dotnet.exe`，`global.json` 固定 10.0.405）+ Avalonia 12.2 + LuminaUI 0.7.0；`StockLab.Core` 共享业务，`StockLab.UI` 共享界面，宿主为 `StockLab.Desktop` / `StockLab.Android` / `StockLab.Browser`。
- **版本与发布**：唯一发布流水线是 `.github/workflows/release.yml`（名为 `Release PC and Android`），运行在 GitHub 免费的 `windows-latest`。它**只能手动 `workflow_dispatch`**，且 `confirm_publish` 必须是 `PUBLISH`；`push` 和 `push tag` 都不触发。每次发布同时构建 PC 自包含 zip 与已签名 Android APK，上传各 `.sha256`、`latest.json`、发布说明，最后标记 Latest Release。版本号由 workflow 的 `version` 输入注入；发布产生的 Git tag 由 `gh release create` 自动创建。
- **更新后端**：不自建服务器、不调用 GitHub API 检查更新。两端都从 `https://github.com/Zjl-shanxi/StockLab/releases/latest/download/latest.json` 读取版本清单；资产按 `assets["win-x64"]`（PC zip）/ `assets["android"]`（APK）选择，并先校验清单里的大小与 SHA-256。仓库必须是 Public，改为 Private 时匿名下载会 404；换仓库 / 账号时同步修改 `GitHubReleasesUpdater` 的默认 owner / repository。
- **PC 更新**：`src/StockLab.Core/Updates/GitHubReleasesUpdater.cs` 下载验证 zip，解压到程序同级缓存，`apply-update.ps1` 等主程序退出后替换可写绿色版目录（保留 `Settings` / `Logs`）、新版本启动 8 秒内失败则回滚。开发构建（`bin\Debug` / `Release`）、只读目录和磁盘根目录拒绝自动替换。
- **Android 更新**：`src/StockLab.Android/Updates/AndroidAppUpdater.cs` 复用同一清单 / 下载 / SHA-256 校验（`assetKey=android`），启动时自动检查一次、设置页可手动检查；下载到 app cache，`FileProvider` 交给系统包安装器，用户必须在系统界面确认安装，App 不能静默覆盖自身（无需 root）。首次更新可能被要求授予「安装未知应用」权限。Android 版本号取 Android package 的 `versionName`，不只看托管程序集版本。
- **网络与代理不变量**：官方 GitHub 源始终优先。只有 Android 在官方检查 / 下载失败时自动回退到公开下载代理 `https://ghproxy.net/`、`https://gh-proxy.com/`（第三方、可用性不保证；只用于 APK / 清单）；PC 更新器不使用任何第三方代理。代理下载仍须 SHA-256 校验，APK 最终由 Android 系统安装器校验与已安装版本相同的签名，因此第三方代理不能安装别的签名 APK。
- **签名门禁**：Android Release 构建必须有正式签名（`-p:AndroidKeyStore=true` 或 `keystore/signing.props`），否则 csproj 直接失败，绝不允许静默用公开 debug 密钥签名的发布包。
- **安全不变量**：keystore、`keystore-secrets.txt`、签名密码只存在本地 `keystore/`（已被 `.gitignore` 忽略）与加密的 GitHub Actions secrets；绝不提交、打印、打包进 zip / APK / artifact。Actions secrets 名为 `ANDROID_KEYSTORE_BASE64`、`ANDROID_KEY_ALIAS`、`ANDROID_KEY_PASSWORD`、`ANDROID_STORE_PASSWORD`。`Settings/`、个人持仓、`Logs/` 不入库也不进 Release 包。
- **文档权威顺序**：用户当前明确指令 > 本 `AGENTS.md` > [docs/github-releases.md](docs/github-releases.md)（发布 / 更新细化流程与排障）> [README.md](README.md)（用户安装说明）> 历史记录。`docs/images/lumina-*` 是当前 LuminaUI 说明截图；更新界面或文档结论时同步刷新。

## 环境与命令（别用错 SDK）

- **必须用 `D:\dotnet10\dotnet.exe`**。`global.json` 固定 `10.0.405`，Program Files 的 `dotnet` 没有 net10 SDK。
  已安装：SDK 10.0.405 在 `D:\dotnet10`；android/wasm-tools workload 也在那里；Android SDK 在 `D:\Android\Sdk`。
- 构建：`D:\dotnet10\dotnet.exe build D:\VS\Avalonia\StockLab\StockLab.sln -v q --nologo`
- 测试：`D:\dotnet10\dotnet.exe run --project D:\VS\Avalonia\StockLab\tools\StockLab.SelfTest\StockLab.SelfTest.csproj -c Debug` → 期望 `合计 179 个用例，通过 179，失败 0`
- 截图（无头渲染）：`D:\dotnet10\dotnet.exe run --project tools\StockLab.Snapshot\StockLab.Snapshot.csproj -c Debug -- <png> <宽> <高> online live page=portfolio|backtest|ladder|settings settings=<临时配置目录>`
  - **Snapshot 在 `window.Show()` 后必须 `window.SetContent(new MainView { DataContext = viewModel })`**，否则只截到启动占位。
  - `page=ladder` 在 SetContent 之后切换（见 Program.cs）。
  - 手机宽度用 420，并会把 window.MinWidth 调小才走 mobile 布局（Snapshot 已处理）。
- **每次需求改动完成后必须重新发布桌面产物**：`powershell -File scripts\build-desktop.ps1`（或 `dotnet publish … -o artifacts\desktop-win-x64`）→ `artifacts\desktop-win-x64\`。任务栏快捷方式指向该目录，不重发则用户运行的仍是旧版本；脚本会检查 publish 退出码，失败必须报告。
  任务栏快捷方式 `JaSeq 持仓统筹.lnk` 已指向该 Release exe（不是 bin\Debug）。
- 安卓发布：`powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-android-release.ps1` → `dist\JaSeq 持仓统筹.apk`（约 77 MB，个人自签）。
  模拟器：AVD `probe34`，`D:\Android\Sdk\platform-tools\adb.exe`，`adb install -r` 前先把 apk 复制到不带中文的路径（如 `D:\Android\apk\x.apk`）。
  模拟器冷启动较慢（软件渲染），不要用模拟器的启动/帧率数字代表真机。
- 配置：`Settings\settings.json`（主）+ `bin\Debug\net10.0\Settings`（镜像）。**绝不能删 Settings 或 bin。** Android 配置在 app 私有目录。

## 代码地图（src/）

- `StockLab.Core/Models`、`Data`、`Services`：行情源（腾讯/东财/同花顺）、涨停池 `Data/LimitUp/EastmoneyLimitUpSource`。
- `StockLab.UI/ViewModels`：`MainViewModel`（页面/回测/设置）、`PortfolioViewModel`（持仓、行情、涨停池、天梯、提醒、净值…）、`PortfolioTable.cs` 里 `LadderRow`/`LadderStockRow`。
- `StockLab.UI/Views`：`MainWindow`（`LuminaWindow`，只含 `SplashView` 占位）、`MainView`（`LuminaShell` + `LuminaNavigationView` 根壳，页面仍由 `EnsurePages` 按需创建）、`PortfolioView`（桌面 / 手机共用持仓页）、`LadderView`（桌面天梯）、`MobileLadderView`、`SettingsView`、`AppRoot`；提醒策略编辑器在 `Views/Shared/AlertStrategyView`。
- `StockLab.UI/Common`：`ThemeManager`（主题画刷）、`UiFont`（图表字体，按平台）、`StartupTrace`（冷启动打点，日志 `[启动] xxx(line)`）、`FrameMeter`、`ScrollFling`、`VisualExporter`（4K 导出）。
- `src/StockLab.Desktop`（WinExe 入口，Serilog 日志在 `artifacts\desktop-win-x64\Logs`）、`src/StockLab.Android`（MainActivity、原生启动画面资源、`Updates/AndroidAppUpdater.cs`）、`src/StockLab.Core/Updates`（更新器、模型、内嵌替换脚本）、`tools/StockLab.Snapshot`、`tools/StockLab.SelfTest`。发布 / 更新细节在 `.github/workflows/release.yml` 与 `docs/github-releases.md`。

## 关键约定 / 踩过的坑

- **字体按平台**：`App.axaml` 的 `FontUI`/`FontNumber` 用系统字体（微软雅黑/Bahnschrift）——桌面加载内嵌 Noto(16MB) 会让冷启动 +3s；Android/Browser/iOS 在 `App.axaml.cs` 运行时覆盖成内嵌 `avares://StockLab.UI/Assets/Fonts#Noto Sans SC`。图表 `UiFont.Family` 逻辑相同。别再全局首选内嵌字体。
- **启动**：`MainWindow` XAML 只有 `SplashView`；`App.OnFrameworkInitializationCompleted` 里在 `MainWindow.Opened` 之后用 `DispatcherPriority.Background` 创建 `MainView` 并 `window.SetContent`。Android 用 `AppRoot`（先 SplashView，首帧后 `root.ShowMain(...)`）。`SettingsLocator.Resolve()` + `viewModel.Initialize(...)` 必须在创建视图**之前**。
- **页面按需创建**：`MainView` 里有 `*Host` Panel（`SettingsPageHost`/`DesktopLadderHost`…），`EnsurePages()` 按 `Is*Page` 新建视图；不要再把 `views:*View` 写回 XAML。
- **行情节拍**：`ApplyQuotes` 每 2 秒；`Render()` 里不要再放网络/250日风险计算——`RefreshOverviewAsync`/`UpdateRiskAsync` 只在 `ApplySnapshot`（全量刷新）调用。`EvaluateAlerts` 5s / `LoadEquityCurveAsync` 15s 限流。`_uiFrozenForScroll` 在滚动时冻结 UI 刷新。
- **桌面 LadderView 用 `UniformGrid Columns="4"`，不能用 `WrapPanel`**：外层 ScrollViewer `HorizontalScrollBarVisibility="Auto"` 会用无限宽度测量，WrapPanel 会把整页撑宽（统计卡只剩 1 列、股票变一列）。
- **LuminaUI 0.7.0（Avalonia 12.2）**：`StockLab.UI.csproj` 引用 `LuminaUI`，`App.axaml` 在 `FluentTheme` 后注册 `<lumina:LuminaTheme />`。主导航：≥1500 展开侧栏，768–1500 收 64px 图标栏，<768 用抽屉；`MainViewModel.NavigationKey/PageTitle/PageSubtitle` 与导航双向同步，手机点导航项由 `MainView.OnNavigationSelectionChanged` 收起抽屉。`MainWindow` 用 `LuminaWindow` + `WindowChromeMode=Extended`，`MainView` 不再自绘标题栏/窗口按钮。桌面持仓页顶部组合摘要是 `LuminaCard`，KPI 用 `LuminaCard` + `UniformGrid Columns=3`；设置页在 ≥1040 宽时左右两列（`SettingsLeft/SettingsRight`）。改样式时注意 Lumina 的 Button 模板是 `Border#PART_Border`，旧 `/template/ ContentPresenter#PART_ContentPresenter` 选择器已失效。
- **LuminaShell 0.7.0 已知坑**：模板里的 `Border#PART_MenuHeader[IsVisible=False]` / footer 自锁定样式会在首次模板应用时把菜单头/脚锁成不可见；`MainView.RepairShellMenuChrome()` 在 Loaded 与菜单状态变化后用本地值纠正。升级 LuminaUI 后先复测，再决定是否保留这个 workaround。
- **Android Avalonia 12**：`AvaloniaMainActivity<App>` 已改为非泛型 `AvaloniaMainActivity`，`CustomizeAppBuilder` 必须放进新的 `src/StockLab.Android/Application.cs`（`AvaloniaAndroidApplication<App>`）。LuminaUI 的 AndroidX 依赖要求 `SupportedOSPlatformVersion>=23`。`ThemeManager.ThemeChanged` 由 `MainActivity` 订阅，用于同步深浅色状态栏/导航栏图标明暗。
- 连板天梯「上一交易日连板对照」：`PrevLadders`/`PrevLadderCaption`/`LadderCompareText`；`BuildPrevLadders` 口径：主表日涨停池=晋级(红)，主表日炸板池=炸板(黄)，其余=断板(绿)。`LimitUpSnapshot.FailedStocks`；回退逻辑见 2026-12-17 记录。
- 改 XAML/C# 时别整文件回滚（会丢未提交改动）；PowerShell 里写 C# 字符串注意引号，用 `edit`/`write` 工具更稳。
- 发布：Android Release 开 `RunAOTCompilation=true`+`PublishTrimmed=true`+`TrimMode=partial`+`AndroidLinkMode=SdkOnly`（反射元数据会被裁：刷新率用常量 120，别反射枚举 Display modes）。Desktop Release 用 `-p:PublishReadyToRun=true`。

## 用户偏好（重要）

- 中文、红涨绿跌、暗色量化终端风格、紧凑高信息密度；按钮文字居中；没有交易记录页面（已从桌面 Tab 与手机卡片移除）。
- **先实测再汇报**：不接受“应该可以”。要构建/截图/在模拟器上真实看过的证据；不确定的直说。不喜欢交付已知缺陷的版本。
- 每轮任务结束顺手清掉本次产生的临时文件（脚本/截图/临时配置目录），只在 `docs/images` 留结论性截图。
- 滚动/启动/刷新性能敏感：任何 UI 改动都要留意别引入每帧或每节拍的重活。

## 2026-12-17 修复记录（状态 / 提醒 / 异动空间 / 手机统一）

- **手机 / PC 共用持仓页**：`PortfolioView` 现在是唯一持仓页，`MobilePortfolioView` 已删除；`DesktopPortfolioHost` 绑定 `IsPortfolioPage`，窄屏由 `PortfolioView.ApplyPhoneLayout` 把摘要动作换行、KPI / 盘口统计改 2 列、隐藏桌面专属按钮并显示底部悬浮「＋」；手机也能看到资讯、详情 K 线 / 成交量 / 手续费、风险指标、盘口等 PC 功能。
- **提醒策略**：新增共享 `Views/Shared/AlertStrategyView`（挂在「提醒」Tab 上），支持价格≥ / 价格≤ / 偏离率±（按规则自己的 MA）/ 异动线四类条件，可新增、编辑、启停、删除；`RebuildSymbols` 同时包含持仓、自选和提醒标的，`_latestPrices` 保存最近实时价，`ApplyWatchQuotes` 已接入轮询。`AlertEvaluator` 的异动线使用 10 日 / 30 日先触发价。首屏无持仓但自选 / 提醒有标的也能开启监测。
- **异动空间（新口径）**：`AbnormalLineAnalyzer.AnalyzeSpace` 取最近 30 个交易日真实收盘，滚动推演 T+1..T+10 的 10 日 / 30 日约束价（主板 100%/200%，创业板科创板 150%/300%），约束价取更低者；`SpacePoints = 该日约束价 − 当前价`，`MaxSpacePoints` 是 10 日内最大值（`MaxDay` 标出）。`AbnormalRowVm` 字段改为 `DayText / RulePriceText / SpacePointsText / SpacePercentText / RuleText / IsHit / IsMax`；旧的 `AbnormalLineAnalyzer.Analyze` 只保留给测试和兼容。详情渲染即使盘口接口失败也会先用最近收盘算异动空间；`_lastDetailQuote` 必须匹配当前详情标的，别让别的票的报价污染分析。
- **连板天梯**：`RefreshLimitUpAsync` 从今天向前最多 14 天找最近一个非空涨停池作为主表（周末 / 盘前 / 节假日自动回退），再找它的前一交易日作对照；`LadderIsToday` 为 false 时 `LadderStatus/LadderCaption` 明确显示「最近交易日」；`EastmoneyLimitUpSource.FetchAsync` 每次会重置 `LastError`，用来在真正网络错误时停止历史回退。
- **Snapshot 调试参数**：`nav=open`（打开抽屉）、`seed=alerts`（写 4 条示例提醒）、`view=alerts`（切到提醒 Tab）、`test=alerts`（执行一次新增并立即求值，输出 `[alerts] ...`）。`page=portfolio` 才跑滚动位置自检。
- **AI 功能已移除（2026-12-17）**：删除 AI 对话、AI 分析、AI 服务商/Key 配置、任务模板、历史会话与 `PortfolioPromptBuilder`，不再有 `AppSettings.Ai`；`SettingsView` 的 AI 配置与 `PortfolioView` 的研究/对话栏均已去掉。本机旧 `settings.json` 的 `ai` 字段与 `chat-history.json` 已清理。不要再把 AI provider 配置写回设置页。
- **识图导入持仓已移除（2026-12-17）**：用户要求减少臃肿，删除 `Services/HoldingOcrEngine`、`Core/Services/HoldingOcrParser`、`HoldingImportParser`、`SymbolNameLookup`、`PlatformImagePicker`、`src/StockLab.UI/OcrModels` 模型文件，以及 `StockLab.UI.csproj` 的 RapidOcrNet 包引用和 `MainActivity` 的 GET_CONTENT 选图代码；「导入持仓截图」按钮、`ImportRow`、`ImportFromImageAsync` / `ConfirmImport` / `CancelImport` 与快照 `ocr=` 参数一并删除。不要再恢复 OCR/图像导入入口。**Android 最低版本仍为 Android 14 / API 34（`SupportedOSPlatformVersion=34`），target SDK 36。**
- **分析面板 Tab（2026-12-17）**：`PortfolioView` 里原先的风险指标 / K线详情 / 盘口五档 / 热门板块 / 异动空间 / 相关资讯六张卡片合并为一个 `Tag="analysis"` 的外层卡片，内部用 `AnalysisTab_<id>` 按钮 + `AnalysisPane_<id>` 面板（`Border.TabPane`，透明无边框）切换；`PortfolioView.SelectAnalysisTab` 只显示当前页并给标签加 `active`。异动空间的标签/内部 id 用 `space`（不要叫 limitup，真正的连板天梯是独立左侧页面）。`LayoutCatalog` 里这些卡片合为一条 `analysis`（历史配置里的旧 id 不再显示）。Snapshot 可用 `tab=factor|risk|detail|book|sector|space|research` 在截图前切页，校验标签点击；`tab=factor` 时会等待因子计算完成。
- **持仓因子诊断（2026-12-17，2026-12-18 补充指标）**：`Core/Services/FactorAnalyzer.cs` 纯价量因子（不接基本面、无新依赖）：动量20/60/120、相对沪深300的 RS20/RS60、MA20/MA60 趋势（0~3 分 → 多头排列/偏多/偏弱/空头）、**RSI(14)（Wilder 平滑）、MACD(12,26,9) 的 DIF/DEA/柱（柱=2×(DIF−DEA)）、ADX(14)（Wilder，含 +DM/−DM、TR 平滑）**、20/60日年化波动（×√250）、ATR14%、近5日/前20日均量比、60日夏普（无风险2%）、250日最大回撤（负值）、250日 Beta/相关、组合权重 Top1/Top5、HHI、等效只数=1/HHI、近60日收益协方差风险贡献与组合波动。综合分只做持仓组内百分位：动量30%+RS60 20%+趋势15%+低波15%+夏普20%，需至少 2 只有效持仓；单只持仓时及数据不足返回 null 显示「—」。`PortfolioViewModel.UpdateFactorsAsync` 在 `ApplySnapshot`、空持仓清理与 15 秒重活节拍里调用，`FactorRowVm` 负责格式化。UI：`AnalysisPane_factor`（3 段新手说明 + 统计卡 + 横向可滚动因子表），测试 `tests/StockLab.Tests/FactorAnalyzerTests.cs`。表格为了容纳 15 列已压缩列宽，MinWidth=870。
- **新手说明开关（2026-12-18）**：`AppSettings.ShowHelpHints`（默认 true，持久化；旧 settings 缺字段仍为 true）。`MainViewModel._showHelpHints` ↔ `SettingsViewModel.ShowHelpHints`（setter 立刻 `_save()`）↔ `PortfolioViewModel.ShowHelpHints` → 更新全局 `UI.Common.HelpHints.Current.IsVisible`；所有说明用 `Controls/HelpNote`（TextBlock 子类，订阅全局状态自动显隐，隐藏时布局折叠）。设置页「新手说明」卡片带 ToggleSwitch；说明加在因子诊断、偏离率参数、风险指标、K 线均线、异动空间、回测页各参数、提醒策略编辑器。Snapshot 可用 `help=off` 关闭帮助后截图（会写入 settings 目录，换目录才能恢复默认 on）。
- **分析统计卡响应式列数（2026-12-18）**：`AnalysisPane_factor` 的 `FactorStatsPanel`、`AnalysisPane_risk` 的 `RiskStatsPanel` 改成 `UniformGrid`（去掉 MinWidth 158、允许 Label/Sub 换行）；`PortfolioView.ApplyPhoneLayout` 按宽度把这两组列数设为手机 2 列 / 桌面 3 列；`SelectAnalysisTab` 切换后及 `LayoutUpdated` 未取到面板时会重新套用。之前 `WrapPanel + MinWidth=158` 在 360 逻辑宽手机上只放得下 1 张卡，出现半屏空白。
- **手机端大数值显示（2026-12-18）**：`PortfolioViewModel.BuildColumns` 加宽了盈亏 / 盈亏率 / 市值 / 成本额 / 日盈亏 / 月浮动 / 上月前累计 / 周期涨幅 / 成交量等列（例如盈亏率 78→98、盈亏 96→114、利润列 114~116），确保大额和长百分比不被固定列宽截断；`PortfolioView` 的顶部 KPI `KpiValue` 用 `Viewbox`（`Stretch="Uniform" StretchDirection="DownOnly"`）包住，移除 `TextTrimming` 和折行，避免千万 / 亿级数字折行或截断。测试用 `StockLabLargeSeed` 临时配置（成本 10×100000 股等）在 360px 无头渲染验证。
