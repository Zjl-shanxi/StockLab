using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace StockLab.UI.Views;

/// <summary>启动占位视图（logo + 文案），首帧即可显示。</summary>
public partial class SplashView : UserControl
{
    public SplashView()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
