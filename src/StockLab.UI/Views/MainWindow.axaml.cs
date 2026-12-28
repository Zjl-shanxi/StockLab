using Avalonia.Controls;
using LuminaUI.Controls;
using StockLab.UI.Common;

namespace StockLab.UI.Views;

/// <summary>桌面窗口外壳，界面内容统一由 <see cref="MainView"/> 承载，便于浏览器/安卓复用。</summary>
public partial class MainWindow : LuminaWindow
{
    public MainWindow()
    {
        InitializeComponent();
        StartupTrace.Mark("MainWindow.InitializeComponent done");

        // 标题栏 / 窗口背景跟随当前主题
        Opened += (_, _) =>
        {
            StartupTrace.Mark("MainWindow.Opened");
            ThemeManager.Track(this);
        };
    }

    /// <summary>
    ///     首帧（启动占位）渲染完成后，把真正的界面挂进来。
    /// 只换 WindowHost 的子元素，窗口本身早已显示，所以用户点击后立即能看到 logo。
    /// </summary>
    public void SetContent(Control content)
    {
        var host = this.FindControl<Grid>("WindowHost");
        if (host is null)
        {
            return;
        }

        host.Children.Clear();
        host.Children.Add(content);
    }
}
