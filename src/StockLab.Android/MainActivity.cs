// ********************************************
//  ClassName：       MainActivity.cs
//  CreateTime：      2026-11-30  20:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  20:34
//  UpdateAuthor：    DeepSeek
// ********************************************

using Android.App;
using Android.Content.PM;
using Avalonia;
using Avalonia.Android;
using StockLab.UI;

namespace StockLab.Android;

/// <summary>
/// Android 入口。窄屏下 <see cref="MainView"/> 会自动切换成「参数抽屉」布局，
/// 与桌面端共用同一套 <see cref="App"/> 和视图模型。
/// </summary>
[Activity(
    Label = "JaSeq 股票管理",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@mipmap/ic_launcher",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity<App>
{
    /// <inheritdoc />
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder)
            .LogToTrace();
}
