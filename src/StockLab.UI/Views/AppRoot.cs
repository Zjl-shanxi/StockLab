using Avalonia.Controls;

namespace StockLab.UI.Views;

/// <summary>
/// 单视图平台（安卓 / 浏览器）的根：先挂启动占位（logo），首帧渲染后再换成真正的 MainView。
/// 这样点击图标后很快就有画面，重型界面树（持仓页等）的构建与布局放在第一帧之后。
/// </summary>
public sealed class AppRoot : UserControl
{
    private readonly ContentControl _content;

    public AppRoot()
    {
        _content = new ContentControl { Content = new SplashView() };
        Content = _content;
    }

    /// <summary>把真正的界面挂进来。</summary>
    public void ShowMain(Control view) => _content.Content = view;

    /// <summary>当前是否已经显示正式界面。</summary>
    public bool HasMain => _content.Content is not SplashView;

    /// <summary>系统返回键交给当前 MainView 处理；未消费时由 Activity 按系统默认退出。</summary>
    public bool TryHandleBack() => _content.Content is MainView main && main.TryHandleBack();
}
