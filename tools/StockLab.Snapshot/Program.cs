// ********************************************
//  ClassName：       Program.cs
//  CreateTime：      2026-11-30  18:40
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  22:52
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using StockLab.Core.Updates;
using StockLab.UI;
using StockLab.UI.ViewModels;
using StockLab.UI.Views;

// 无头渲染截图工具：用 Skia 在后台把界面渲染成 PNG，方便在没有显示器的环境里验收视觉。
// 用法：dotnet run --project tools/StockLab.Snapshot -- <输出路径> <宽> <高> [compact] [online] [compare] [page=portfolio|backtest|settings] [settings=目录]
// 更新卡片自检：page=settings updates=check updateurl=<latest.json地址> [updateversion=1.0.0]

var output = args.Length > 0 ? args[0] : "snapshot.png";
var width = args.Length > 1 && int.TryParse(args[1], out var w) ? w : 1580;
var height = args.Length > 2 && int.TryParse(args[2], out var h) ? h : 1000;
var compact = args.Contains("compact", StringComparer.OrdinalIgnoreCase)
              || args.Contains("compact2", StringComparer.OrdinalIgnoreCase);
var compare = args.Contains("compare", StringComparer.OrdinalIgnoreCase);
var useOnline = args.Contains("online", StringComparer.OrdinalIgnoreCase);
var page = (args.FirstOrDefault(a => a.StartsWith("page=", StringComparison.OrdinalIgnoreCase))?["page=".Length..] ?? "portfolio")
    .ToLowerInvariant();
var mode = (args.FirstOrDefault(a => a.StartsWith("mode=", StringComparison.OrdinalIgnoreCase))?["mode=".Length..] ?? "main")
    .ToLowerInvariant();
var theme = (args.FirstOrDefault(a => a.StartsWith("theme=", StringComparison.OrdinalIgnoreCase))?["theme=".Length..] ?? "dark")
    .ToLowerInvariant();

// 可选：启用与真实桌面宿主相同的 GitHub Releases 更新卡片，并在本地 / 测试 feed 上执行一次检查。
// 只在 Snapshot 进程里使用假安装目录（只需存在 exe 文件），不影响真实程序和设置。
var updateUrlArg = args.FirstOrDefault(a => a.StartsWith("updateurl=", StringComparison.OrdinalIgnoreCase));
if (updateUrlArg is not null)
{
    var snapshotUpdateRoot = Path.Combine(Path.GetTempPath(), "StockLabSnapshotUpdates");
    var snapshotInstall = Path.Combine(snapshotUpdateRoot, "install");
    Directory.CreateDirectory(snapshotInstall);
    File.WriteAllText(Path.Combine(snapshotInstall, GitHubReleasesUpdater.DefaultExecutableName), "snapshot-update-probe");
    var updateVersionArg = args.FirstOrDefault(a => a.StartsWith("updateversion=", StringComparison.OrdinalIgnoreCase));
    var currentVersion = updateVersionArg is not null &&
                         UpdateVersion.TryParse(updateVersionArg["updateversion=".Length..], out var parsedVersion)
        ? parsedVersion
        : UpdateVersion.FromAssembly(typeof(SettingsViewModel).Assembly);
    AppUpdates.Current = new GitHubReleasesUpdater(
        currentVersion,
        snapshotInstall,
        Path.Combine(snapshotUpdateRoot, "updates"),
        manifestUri: new Uri(updateUrlArg["updateurl=".Length..]));
}

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
.SetupWithoutStarting();

var viewModel = MainViewModel.Instance;

// 默认用离线演示数据，保证截图过程不依赖网络；传 online 则走「自动」在线源
viewModel.SelectedSource = useOnline
    ? viewModel.SourceOptions.First(x => x.ProviderId is null)
    : viewModel.SourceOptions.First(x => x.ProviderId == "demo");

// 用临时目录初始化配置，避免污染用户真实配置，同时验证持久化链路
var settingsDirectory = args
    .FirstOrDefault(a => a.StartsWith("settings=", StringComparison.OrdinalIgnoreCase))?["settings=".Length..]
    ?? StockLab.Core.Storage.SettingsLocator.Resolve().Directory
    ?? Path.Combine(Path.GetTempPath(), "StockLabSnapshot");
// 文档截图需要示例数据：配置为空时先写入 3 条演示持仓（只影响截图用的目录）
SeedDemoHoldings(settingsDirectory);
if (args.Contains("seed=alerts", StringComparer.OrdinalIgnoreCase))
{
    SeedDemoAlerts(settingsDirectory);
}

viewModel.Initialize(settingsDirectory);
Console.WriteLine($"配置目录：{settingsDirectory}");
if (args.Contains("updates=check", StringComparer.OrdinalIgnoreCase))
{
    // UI 线程不能阻塞等待异步检查：用无头消息泵推进 CheckForUpdatesAsync 的 UI 上下文续体。
    var updateCheck = viewModel.Settings.CheckForUpdatesAsync();
    PumpUntil(() => updateCheck.IsCompleted, 25000);
    if (!updateCheck.IsCompleted) throw new TimeoutException("检查更新超时");
    updateCheck.GetAwaiter().GetResult();
    Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"[updates] support={viewModel.Settings.IsUpdateSupported} action={viewModel.Settings.UpdateActionText} status={viewModel.Settings.UpdateStatusText}");
}
if (args.Contains("help=off", StringComparer.OrdinalIgnoreCase))
{
    viewModel.Settings.ShowHelpHints = false;
    Dispatcher.UIThread.RunJobs();
}

// 配置载入会应用上次的主题，这里再按参数覆盖（theme=light 渲染白天主题）
if (args.Any(a => string.Equals(a, "layout=open", StringComparison.OrdinalIgnoreCase)))
{
    viewModel.Portfolio.IsLayoutOpen = true;
}

if (args.Any(a => string.Equals(a, "page=settings", StringComparison.OrdinalIgnoreCase)))
{
    viewModel.ShowSettingsCommand.Execute(null);
}


if (args.Any(a => string.Equals(a, "page=backtest", StringComparison.OrdinalIgnoreCase)))
{
    viewModel.ShowBacktestCommand.Execute(null);
}

if (args.Any(a => string.Equals(a, "page=sector", StringComparison.OrdinalIgnoreCase)))
{
    var sectorDemo = args.Any(a => a.StartsWith("sector=", StringComparison.OrdinalIgnoreCase));
    viewModel.Sector.AutoLoadEnabled = !sectorDemo;
    viewModel.ShowSectorCommand.Execute(null);
    if (sectorDemo)
    {
        viewModel.Sector.LoadDemoData();
        if (args.Any(a => string.Equals(a, "sector=detail", StringComparison.OrdinalIgnoreCase)))
        {
            var selectTask = viewModel.Sector.SelectBoardAsync(viewModel.Sector.VisibleBoards[0]);
            PumpUntil(() => selectTask.IsCompleted, 5000);
            selectTask.GetAwaiter().GetResult();
        }
    }
}

if (theme == "toggle")
{
    viewModel.Portfolio.ToggleThemeCommand.Execute(null);
}
else
{
    // 走设置页同一个入口：主题选择态与画面一致，并写入本次截图用的临时配置。
    viewModel.Settings.SetTheme(theme);
}

object? bgProbe = null;
Avalonia.Application.Current?.TryGetResource("BrushBg", null, out bgProbe);
Console.WriteLine($"主题={StockLab.UI.Common.ThemeManager.Current} BrushBg={(bgProbe as Avalonia.Media.SolidColorBrush)?.Color}");

var window = new MainWindow
{
    DataContext = viewModel,
    Width = width,
    Height = height,
};

// 手机宽度截图：窗口默认有 MinWidth=860 会把它拉回桌面布局，这里放开
if (width < window.MinWidth)
{
    window.MinWidth = width;
}

window.Show();
Dispatcher.UIThread.RunJobs();

// MainWindow 启动时只带占位（logo）；真正界面由 App 在首帧后 SetContent 挂进来，这里照做
window.SetContent(new StockLab.UI.Views.MainView { DataContext = viewModel });
Dispatcher.UIThread.RunJobs();

if (page == "ladder") { viewModel.ShowLadderCommand.Execute(null); Dispatcher.UIThread.RunJobs(); }

// 可选：把 LuminaShell 的导航抽屉打开（验证手机端抽屉菜单与统一导航）
if (args.Contains("nav=open", StringComparer.OrdinalIgnoreCase))
{
    var shell = window.GetVisualDescendants().OfType<LuminaUI.Controls.LuminaShell>().FirstOrDefault();
    if (shell is not null)
    {
        if (shell.Bounds.Width < 768)
        {
            shell.ToggleMenuCommand.Execute(null);
        }
        else
        {
            shell.IsMenuOpen = true;
        }
        Dispatcher.UIThread.RunJobs();
    }
}


// 默认页是「持仓总览」：先刷新组合
if (page != "backtest")
{
    if (viewModel.Portfolio.Rows.Count == 0)
    {
        viewModel.Portfolio.RefreshCommand.Execute(null);
        PumpUntil(() => !viewModel.Portfolio.IsBusy);
    }
}
else
{
    viewModel.ShowBacktestCommand.Execute(null);
    PumpUntil(() => !viewModel.IsBusy);
}

// 可选：回测页的「多标的对比」
if (compare)
{
    viewModel.ShowBacktestCommand.Execute(null);
    PumpUntil(() => !viewModel.IsBusy);

    viewModel.RunCompareCommand.Execute(null);
    PumpUntil(() => !viewModel.IsBusy);
    Console.WriteLine($"最终保存状态：{viewModel.SettingsHint}");
}

// 等资金流向（异步）回来，避免截图里资金一栏是空的
PumpUntil(() => viewModel.Portfolio.FlowStats.Count > 0, 8000);
PumpUntil(() => viewModel.Portfolio.DetailChart is not null && viewModel.Portfolio.RiskItems.Count > 0, 12000);

// 诊断用：直接走一遍提醒编辑器的保存命令，验证四类条件能落库并立即求值。
if (args.Contains("test=alerts", StringComparer.OrdinalIgnoreCase))
{
    var portfolio = viewModel.Portfolio;
    var before = portfolio.Alerts.Count;
    portfolio.SelectedAlertSymbol = portfolio.AlertSymbolOptions.FirstOrDefault(x => x.Symbol == "sh600519");
    portfolio.SelectedAlertKind = portfolio.AlertKindOptions.First(x => x.Kind == StockLab.Core.Models.AlertKind.PriceBelow);
    portfolio.AlertThresholdInput = 99999m;
    portfolio.AlertNoteInput = "snapshot-test";
    portfolio.SaveAlertCommand.Execute(null);
    Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"[alerts] before={before} after={portfolio.Alerts.Count} rows={portfolio.AlertRows.Count} toast={portfolio.ToastText}");
}

// 可选：开启日间监测，验证实时行情链路（截图会显示「实时 · 数据源」）
if (args.Contains("live", StringComparer.OrdinalIgnoreCase))
{
    viewModel.Portfolio.StartMonitor();
    PumpUntil(
        () => viewModel.Portfolio.QuoteStatusText.Contains('·') && !viewModel.Portfolio.IsQuoteBusy,
        20000);
    Console.WriteLine($"实时状态：{viewModel.Portfolio.QuoteStatusText}");
    PumpUntil(() => viewModel.Portfolio.Sectors.Count > 0, 12000);
    PumpUntil(() => viewModel.Portfolio.Ladders.Count > 0, 12000);
}

if (compact)
{
    window.Width = 900;
    window.Height = 980;
    Dispatcher.UIThread.RunJobs();

    PumpUntil(() => true, 500);
}

Dispatcher.UIThread.RunJobs();


// 可选：单独渲染「大屏监测」或「浮窗」窗口
Window captureTarget = window;

// 可选：把当前页面按 4K 导出（验证清晰度/尺寸）：export=路径
var exportArg = args.FirstOrDefault(a => a.StartsWith("export=", StringComparison.OrdinalIgnoreCase));
if (exportArg is not null)
{
    var exportPath = exportArg["export=".Length..];
    var tabArg = args.FirstOrDefault(a => a.StartsWith("tab=", StringComparison.OrdinalIgnoreCase));
    if (tabArg is not null && int.TryParse(tabArg[4..], out var tabIndex))
    {
        var tabs = window.GetVisualDescendants().OfType<TabControl>()
            .FirstOrDefault(tc => tc.Items.OfType<TabItem>().Any(i => (i.Header as string) == "成交记录"));
        tabs ??= window.GetVisualDescendants().OfType<TabControl>().OrderByDescending(tc => tc.ItemCount).FirstOrDefault();
        if (tabs is not null)
        {
            tabs.SelectedIndex = tabIndex;
            PumpUntil(() => true, 500);
        }
    }

    PumpUntil(() => true, 1200);
    if (args.Any(a => string.Equals(a, "scrolldown", StringComparison.OrdinalIgnoreCase)))
    {
        var sc = window.FindControl<ScrollViewer>("ExportScroll");
        if (sc is not null)
        {
            sc.Offset = new Avalonia.Vector(0, sc.Extent.Height);
            PumpUntil(() => false, 300);
        }
    }
    // 归零滚动：截图前把页面滚回顶部，避免焦点自动滚动影响首屏
    foreach (var sv in window.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Name == "ContentScroll").OrderByDescending(x => x.Extent.Height))
    {
        if (sv.Extent.Height > sv.Viewport.Height + 2) { sv.Offset = new Vector(0, 0); PumpUntil(() => false, 300); break; }
    }

    var root = window.FindControl<Control>("ExportRoot") ?? (Control)window.Content!;
    var exportSize = StockLab.UI.Common.VisualExporter.Save(root, exportPath, StockLab.UI.Common.VisualExporter.DefaultTargetWidth);
    Console.WriteLine(exportSize is { } es ? $"导出完成：{exportPath} {es.Width}×{es.Height}" : "导出失败");
}


// 浮窗位置记忆自检：checkfloat


// 滚动位置自检：checkscroll（滚到底 → 模拟被顶回顶部 → 看是否自动还原）
// 只在持仓页做：回测页也有一个叫 ContentScroll 的 ScrollViewer，滚到底会把首屏截成中段。
if (page == "portfolio")
{
    PumpUntil(() => false, 1500);
    var all = window.GetVisualDescendants().OfType<ScrollViewer>().ToList();
    Console.WriteLine("[scroll] 共 " + all.Count + " 个 ScrollViewer：" + string.Join(", ", all.Select(s => $"{s.Name ?? "-"}({s.Extent.Height:0}/{s.Viewport.Height:0})")));
    var scroll = all.Where(s => s.Name == "ContentScroll").OrderByDescending(s => s.Extent.Height).FirstOrDefault();
    if (scroll is null)
    {
        Console.WriteLine("[scroll] 没找到 ContentScroll");
    }
    else
    {
        var view = window.GetVisualDescendants().OfType<StockLab.UI.Views.PortfolioView>().FirstOrDefault();
        scroll.Offset = new Vector(0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
        PumpUntil(() => false, 300);
        var before = scroll.Offset.Y;
        var extent = scroll.Extent.Height;

        // 模拟截图工具导致的重新挂钩：重新赋同一个 DataContext → DataContextChanged → HookCardLayout
        if (view is not null)
        {
            view.DataContext = viewModel.Portfolio;
        }

        PumpUntil(() => false, 800);
        var after = scroll.Offset.Y;
        Console.WriteLine($"[scroll] 内容高 {extent:0} · 底部 {before:0} → 重排后 {after:0} => {(Math.Abs(after - before) < 3 ? "保持 ✓" : "跳回顶部 ✗")}");
    }
}


if (mode is "screen" or "float")
{
    if (mode == "screen")
    {
        var screenWindow = new MonitorWindow
        {
            DataContext = viewModel.Portfolio,
            Width = width,
            Height = height,
            WindowState = WindowState.Normal,
        };

        screenWindow.Show();
        Dispatcher.UIThread.RunJobs();

        PumpUntil(() => true, 600);
        captureTarget = screenWindow;
    }
    else
    {
        var floatWindow = new FloatingWindow
        {
            DataContext = viewModel.Portfolio,
            Width = 408,
        };

        floatWindow.Show();
        Dispatcher.UIThread.RunJobs();

        PumpUntil(() => true, 600);
        captureTarget = floatWindow;
    }
}

if (args.Contains("view=alerts", StringComparer.OrdinalIgnoreCase))
{
    var tabs = window.GetVisualDescendants().OfType<TabControl>().FirstOrDefault(tc =>
        tc.Items.OfType<TabItem>().Any(i => (i.Header as string)?.Contains("提醒", StringComparison.Ordinal) == true));
    var alertTab = tabs?.Items.OfType<TabItem>().FirstOrDefault(i => (i.Header as string)?.Contains("提醒", StringComparison.Ordinal) == true);
    if (tabs is not null && alertTab is not null)
    {
        tabs.SelectedItem = alertTab;
        Dispatcher.UIThread.RunJobs();
        var portfolioScroll = window.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(x => x.Name == "ContentScroll" && x.Bounds.Height > 0);
        if (portfolioScroll is not null)
        {
            portfolioScroll.Offset = new Vector(0, 0);
        }
        PumpUntil(() => false, 400);
    }
}

// 可选：切换分析面板的 Tab（risk / detail / book / sector / limitup / research）
var analysisTabArg = args.FirstOrDefault(a => a.StartsWith("tab=", StringComparison.OrdinalIgnoreCase))?["tab=".Length..];
if (!string.IsNullOrWhiteSpace(analysisTabArg))
{
    var tabButton = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AnalysisTab_" + analysisTabArg);
    if (tabButton is not null)
    {
        tabButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        PumpUntil(() => false, 300);
        if (analysisTabArg == "factor")
        {
            PumpUntil(() => viewModel.Portfolio.FactorRows.Count > 0, 15000);
            Console.WriteLine($"[factor] rows={viewModel.Portfolio.FactorRows.Count} cap={viewModel.Portfolio.FactorCaption}");
        }
        Console.WriteLine($"[tab] selected={analysisTabArg}");
    }
}

// 文档截图：去掉「已保存：C:\Users\...\Temp\...」这类只属于本机临时目录的状态提示。
if (args.Contains("docs=clean", StringComparer.OrdinalIgnoreCase))
{
    typeof(MainViewModel).GetProperty(nameof(MainViewModel.SettingsHint))?.SetValue(viewModel, string.Empty);
    Dispatcher.UIThread.RunJobs();
}

var frame = captureTarget.CaptureRenderedFrame();

Console.WriteLine($"window client = {captureTarget.ClientSize}");
foreach (var control in captureTarget.GetVisualDescendants().OfType<Control>())
{
    if (control.Name is "TopBarInner" or "ContentScroll" or "SidebarHost" or "Body" or "Root")
    {
        Console.WriteLine($"  {control.Name}: bounds={control.Bounds}");
    }
}

if (frame is null)
{
    Console.Error.WriteLine("渲染失败：未能捕获画面。");
    return 2;
}

frame.Save(output);
Console.WriteLine($"已保存截图：{Path.GetFullPath(output)} ({frame.PixelSize.Width}x{frame.PixelSize.Height})");
return 0;

static void PumpUntil(Func<bool> done, int millisecondsTimeout = 30000)
{
    var deadline = DateTime.UtcNow.AddMilliseconds(millisecondsTimeout);
    while (DateTime.UtcNow < deadline)
    {
        Dispatcher.UIThread.RunJobs();

        if (done())
        {
            Dispatcher.UIThread.RunJobs();

            return;
        }

        Thread.Sleep(15);
    }
}

// 截图专用的示例持仓（正式程序首次启动是空的，不预置数据）
static void SeedDemoHoldings(string settingsDirectory)
{
    var store = new StockLab.Core.Storage.SettingsStore(settingsDirectory);
    var settings = store.Load();
    if (settings.Portfolio.Holdings.Count > 0)
    {
        return;
    }

    settings.Portfolio.Holdings.AddRange(new[]
    {
        new StockLab.Core.Models.HoldingEntry { Symbol = "sh600519", Name = "贵州茅台", Cost = 1420d, Shares = 200d },
        new StockLab.Core.Models.HoldingEntry { Symbol = "sh510500", Name = "中证500ETF", Cost = 6.20d, Shares = 20000d },
        new StockLab.Core.Models.HoldingEntry { Symbol = "sz300750", Name = "宁德时代", Cost = 210d, Shares = 800d },
    });

    settings.Portfolio.VisibleColumns = new List<string>
    {
        "code", "name", "shares", "cost", "price", "value",
        "profit", "profitRate", "profitBeforeMonth", "monthProfit", "deviation", "signal",
    };

    store.Save(settings);
}

static void SeedDemoAlerts(string settingsDirectory)
{
    var store = new StockLab.Core.Storage.SettingsStore(settingsDirectory);
    var settings = store.Load();
    if (settings.Alerts.Count > 0)
    {
        return;
    }

    settings.Alerts.AddRange(new[]
    {
        new StockLab.Core.Models.AlertRule { Symbol = "sh600519", Name = "贵州茅台 600519", Kind = StockLab.Core.Models.AlertKind.PriceAbove, Threshold = 2000, Note = "突破目标价" },
        new StockLab.Core.Models.AlertRule { Symbol = "sh510500", Name = "中证500ETF 510500", Kind = StockLab.Core.Models.AlertKind.PriceBelow, Threshold = 5.5, Note = "跌破加仓" },
        new StockLab.Core.Models.AlertRule { Symbol = "sz300750", Name = "宁德时代 300750", Kind = StockLab.Core.Models.AlertKind.Deviation, Threshold = 12, MaPeriod = 20 },
        new StockLab.Core.Models.AlertRule { Symbol = "sh600519", Name = "贵州茅台 600519", Kind = StockLab.Core.Models.AlertKind.AbnormalLine },
    });
    store.Save(settings);
}
