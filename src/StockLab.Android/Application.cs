using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Avalonia.Media;
using StockLab.UI;

namespace StockLab.Android;

/// <summary>
/// Android 进程级入口。Avalonia 12 把 AppBuilder 定制从 MainActivity
/// 移到了 <see cref="AvaloniaAndroidApplication{TApp}"/>。
/// </summary>
[Application]
public class Application : AvaloniaAndroidApplication<App>
{
    protected Application(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    /// <inheritdoc />
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder)
            // 优先硬件渲染（滚动才顺），失败时 Avalonia 会退到下一行声明的软件渲染
            .With(new AndroidPlatformOptions
            {
                RenderingMode = new[] { AndroidRenderingMode.Egl, AndroidRenderingMode.Software },
            })
            // 安卓镜像常只有常规体 CJK 字体：显式声明 CJK 回退，避免粗体中文变成方框
            .With(new FontManagerOptions
            {
                FontFallbacks = new[]
                {
                    new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") },
                    new FontFallback { FontFamily = new FontFamily("Noto Sans SC") },
                },
            })
            .LogToTrace();
}
