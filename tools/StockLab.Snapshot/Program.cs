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
using Avalonia.Threading;
using Avalonia.VisualTree;
using StockLab.UI;
using StockLab.UI.ViewModels;
using StockLab.UI.Views;

// 无头渲染截图工具：用 Skia 在后台把界面渲染成 PNG，方便在没有显示器的环境里验收视觉。
// 用法：dotnet run --project tools/StockLab.Snapshot -- <输出路径> <宽> <高> [compact] [online] [compare] [page=portfolio|backtest] [settings=目录]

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

viewModel.Initialize(settingsDirectory);
Console.WriteLine($"配置目录：{settingsDirectory}");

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

if (theme == "toggle")
{
    viewModel.Portfolio.ToggleThemeCommand.Execute(null);
}
else
{
    StockLab.UI.Common.ThemeManager.Apply(theme);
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

window.Show();
Dispatcher.UIThread.RunJobs();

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

// 可选：开启日间监测，验证实时行情链路（截图会显示「实时 · 数据源」）
if (args.Contains("live", StringComparer.OrdinalIgnoreCase))
{
    viewModel.Portfolio.StartMonitor();
    PumpUntil(
        () => viewModel.Portfolio.QuoteStatusText.Contains('·') && !viewModel.Portfolio.IsQuoteBusy,
        20000);
    Console.WriteLine($"实时状态：{viewModel.Portfolio.QuoteStatusText}");
    PumpUntil(() => viewModel.Portfolio.Sectors.Count > 0, 12000);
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
