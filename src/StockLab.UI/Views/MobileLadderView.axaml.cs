using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace StockLab.UI.Views;

/// <summary>手机竖屏专用连板天梯：一层一个卡片，股票纵向排列，不再横向滚动。</summary>
public partial class MobileLadderView : UserControl
{
    public MobileLadderView()
    {
        InitializeComponent();

        // 松手后继续滑行（Avalonia 安卓没有内置惯性）
        var ladderScroll = this.FindControl<ScrollViewer>("LadderScroll");
        if (ladderScroll is not null)
        {
            Common.ScrollFling.Attach(ladderScroll);
        }
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
