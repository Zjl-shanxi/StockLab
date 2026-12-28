using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace StockLab.UI.Views.Shared;

/// <summary>提醒策略编辑器：桌面持仓页的「提醒」Tab 与统一后的手机持仓页共用。</summary>
public partial class AlertStrategyView : UserControl
{
    public AlertStrategyView()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
