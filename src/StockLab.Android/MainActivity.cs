// ********************************************
//  ClassName：       MainActivity.cs
//  CreateTime：      2026-11-30  20:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  20:34
//  UpdateAuthor：    DeepSeek
// ********************************************

using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia.Android;
using StockLab.UI;
using StockLab.UI.Common;

namespace StockLab.Android;

/// <summary>
/// Android 入口。窄屏下 <see cref="MainView"/> 会自动切换成「参数抽屉」布局，
/// 与桌面端共用同一套 <see cref="App"/> 和视图模型。
/// </summary>
[Activity(
    Label = "JaSeq 持仓统筹",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@mipmap/ic_launcher",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
    private static int _crashHookInstalled;

    private FrameCallback? _frameCallback;

    private Choreographer? _choreographer;

    /// <inheritdoc />
    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        // 原生线程/未捕获异常也落盘，闪退后可以从 files/logs 里取
        // 静态事件只在进程内订阅一次；Activity 重建时重复订阅会让每个异常被写多次。
        if (global::System.Threading.Interlocked.Exchange(ref _crashHookInstalled, 1) == 0)
        {
            global::Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += OnUnhandledException;
        }

        base.OnCreate(savedInstanceState);
        ApplyMaxFrameRate();
        StartFrameMeter();
        ThemeManager.ThemeChanged += OnThemeChanged;
        Window?.DecorView?.Post(ApplySystemBarAppearance);
    }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        // 必须在销毁时移除逐帧回调，否则字体缩放 / 语言变化导致重建后会有多份回调叠加。
        _frameCallback?.Cancel();
        _frameCallback = null;
        _choreographer = null;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        base.OnDestroy();
    }

    private static void OnUnhandledException(object? sender, global::Android.Runtime.RaiseThrowableEventArgs e) =>
        CrashLog.Write(e.Exception);

    /// <inheritdoc />
    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        Window?.DecorView?.Post(ApplySystemBarAppearance);
    }

    private void OnThemeChanged(object? sender, EventArgs e) =>
        Window?.DecorView?.Post(ApplySystemBarAppearance);

    /// <summary>
    /// LuminaShell 默认把内容画到状态栏 / 导航栏下面（透明系统栏）。
    /// 深色主题用浅色图标，浅色主题用深色图标，否则浅色模式会看不清时间 / 电量。
    /// </summary>
    private void ApplySystemBarAppearance()
    {
        var window = Window;
        if (window is null)
        {
            return;
        }

        var useDarkIcons = !ThemeManager.IsDark;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var controller = window.InsetsController;
            if (controller is not null)
            {
                var appearance = useDarkIcons
                    ? (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars)
                    : 0;
                controller.SetSystemBarsAppearance(appearance, appearance);
            }

            return;
        }

        var decor = window.DecorView;
        if (decor is null)
        {
            return;
        }

        var flags = decor.SystemUiFlags;
        if (OperatingSystem.IsAndroidVersionAtLeast(23))
        {
            flags &= ~SystemUiFlags.LightStatusBar;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            flags &= ~SystemUiFlags.LightNavigationBar;
        }

        if (useDarkIcons)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(23))
            {
                flags |= SystemUiFlags.LightStatusBar;
            }

            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                flags |= SystemUiFlags.LightNavigationBar;
            }
        }

        decor.SystemUiFlags = flags;
    }

    /// <summary>
    /// 用 Choreographer 逐帧回调统计真实帧率，写进 FrameMeter 供界面显示、并每秒打一条日志。
    /// Avalonia 在 SurfaceView 上绘制，gfxinfo 拿不到它的帧，只能自己数。
    /// </summary>
    private void StartFrameMeter()
    {
        try
        {
            var choreographer = global::Android.Views.Choreographer.Instance;
            if (choreographer is null)
            {
                return;
            }

            var callback = new FrameCallback(choreographer);
            _choreographer = choreographer;
            _frameCallback = callback;
            callback.Schedule();
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Warn("JaSeq", "帧率计量启动失败：" + ex.Message);
        }
    }

    /// <summary>逐帧回调：转发给 FrameMeter，并每秒打一条日志。</summary>
    private sealed class FrameCallback : Java.Lang.Object, global::Android.Views.Choreographer.IFrameCallback
    {
        private readonly global::Android.Views.Choreographer _choreographer;
        private long _lastLogNanos;

        private bool _running = true;

        public FrameCallback(global::Android.Views.Choreographer choreographer) => _choreographer = choreographer;

        public void Schedule() => _choreographer.PostFrameCallback(this);

        public void Cancel()
        {
            _running = false;
            try
            {
                _choreographer.RemoveFrameCallback(this);
            }
            catch
            {
                // Activity 已在销毁流程中，忽略。
            }
        }

        public void DoFrame(long frameTimeNanos)
        {
            if (!_running)
            {
                return;
            }

            StockLab.UI.Common.FrameMeter.ReportFrame(frameTimeNanos);

            if (_lastLogNanos == 0)
            {
                _lastLogNanos = frameTimeNanos;
            }
            else if (frameTimeNanos - _lastLogNanos >= 2_000_000_000L)
            {
                _lastLogNanos = frameTimeNanos;
                var text = StockLab.UI.Common.FrameMeter.Describe();
                global::Android.Util.Log.Info("JaSeq",text);
            }

            if (_running)
            {
                _choreographer.PostFrameCallback(this);
            }
        }
    }

    /// <summary>
    /// 申请屏幕支持的最高刷新率。华为/鸿蒙等系统默认把普通应用锁在 60Hz，
    /// 不显式申请的话 120Hz 屏也只会按 60Hz 合成，滚动就会显得"拖"。
    /// </summary>
    private void ApplyMaxFrameRate()
    {
        try
        {
            if (global::Android.OS.Build.VERSION.SdkInt < global::Android.OS.BuildVersionCodes.M)
            {
                return;
            }

            var window = Window;
            var attrs = window?.Attributes;
            if (window is null || attrs is null)
            {
                return;
            }

            var display = window.WindowManager?.DefaultDisplay;
            var native = display?.RefreshRate ?? 60f;

            // 直接按 120Hz 申请：系统会挑最接近的可用模式（60Hz 屏仍是 60，120Hz 屏才给 120）。
            // 注意：Release 开了裁剪，反射枚举 SupportedModes 会被裁掉，所以这里用常量而不是反射。
            var target = Math.Max(native, 120f);
            attrs.PreferredRefreshRate = target;
            window.Attributes = attrs;
            global::Android.Util.Log.Info("JaSeq", $"刷新率申请={target:0.##}Hz 当前={native:0.##}Hz");        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Warn("JaSeq", "刷新率申请失败：" + ex.Message);
        }
    }

    /// <inheritdoc />
    protected override void OnResume()
    {
        base.OnResume();

        // 从后台回到前台：先恢复因后台暂停的监测（保留用户「手动停止」的意图），再处理交易时段自动监测
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var portfolio = StockLab.UI.ViewModels.MainViewModel.Instance.Portfolio;
                portfolio.ResumeMonitorFromBackground();
                portfolio.StartMonitorIfConfigured();
                // Android 端启动 / 回到前台只自动检查一次 GitHub Releases（只检查，用户确认后才下载安装）。
                _ = StockLab.UI.ViewModels.MainViewModel.Instance.Settings.AutoCheckForUpdatesAsync();
            }
            catch
            {
                // 恢复失败不影响前台展示
            }
        });
    }

    /// <inheritdoc />
    protected override void OnPause()
    {
        // 进入后台立刻停止 600ms 轮询，避免不可见时继续耗电、耗流量。
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            try
            {
                StockLab.UI.ViewModels.MainViewModel.Instance.Portfolio.PauseMonitorForBackground();
            }
            catch
            {
                // 忽略
            }
        });
        base.OnPause();
    }

    /// <summary>
    /// 系统返回键优先交给共享 UI：关闭导航抽屉 / 回测参数面板，再从设置 / 回测 / 天梯返回持仓首页。
    /// 只有已在首页且无浮层时才交给系统退出，避免在设置或回测页按返回直接退到桌面。
    /// </summary>
    public override void OnBackPressed()
    {
        try
        {
            if (Avalonia.Application.Current?.ApplicationLifetime
                    is Avalonia.Controls.ApplicationLifetimes.ISingleViewApplicationLifetime single
                && single.MainView is StockLab.UI.Views.AppRoot root
                && root.TryHandleBack())
            {
                return;
            }
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Warn("JaSeq", "处理返回键失败，使用系统默认行为：" + ex.Message);
        }

        base.OnBackPressed();
    }

}
/// <summary>把崩溃写到应用私有目录，便于从手机上取出排查。</summary>
internal static class CrashLog
{
    public static void Write(Exception? exception)
    {
        try
        {
            var dir = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.Personal), "logs");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
            File.WriteAllText(file, (exception?.ToString() ?? "unknown") + System.Environment.NewLine + "--- android");
        }
        catch
        {
            // 写不了就算了，不能因为日志再崩一次
        }
    }
}
