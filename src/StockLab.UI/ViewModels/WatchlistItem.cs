// ********************************************
//  ClassName：       WatchlistItem.cs
//  CreateTime：      2026-11-30  20:58
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  21:00
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>
/// 自选股列表项。勾选状态决定是否参与「多标的对比」。
/// </summary>
public sealed class WatchlistItem : ViewModelBase
{
    private string _name = string.Empty;

    private bool _isSelected = true;

    /// <summary>标准化代码，如 sh510500。</summary>
    public string Symbol { get; init; } = string.Empty;

    /// <summary>用于列表展示的短代码（去掉交易所前缀）。</summary>
    public string ShortCode => Symbol.Length > 2 ? Symbol[2..].ToUpperInvariant() : Symbol.ToUpperInvariant();

    /// <summary>标的名称，首次取数成功后回填。</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                OnPropertyChanged(nameof(DisplayName));
            }
        }
    }

    /// <summary>名称缺省时给出可读占位。</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(_name) ? "待获取名称" : _name;

    /// <summary>是否参与对比。</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    private bool _isFromHolding;

    /// <summary>是否由持仓派生（持仓里已录入成本 / 数量的标的）。</summary>
    public bool IsFromHolding
    {
        get => _isFromHolding;
        set
        {
            if (SetProperty(ref _isFromHolding, value))
            {
                // 自选加入持仓后，✕ 应隐藏、角标应从「自选」变「持仓」。
                OnPropertyChanged(nameof(SourceBadge));
            }
        }
    }

    /// <summary>列表右侧的角标文字：持仓 / 自选。</summary>
    public string SourceBadge => IsFromHolding ? "持仓" : "自选";
}
