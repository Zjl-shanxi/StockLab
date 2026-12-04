// ********************************************
//  ClassName：       LayoutWidget.cs
//  CreateTime：      2026-12-01  14:46
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  14:50
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Collections.ObjectModel;
using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>可自定义的页面卡片（排序 / 显隐 / 隐藏后重新添加）。</summary>
public sealed class LayoutWidget : ViewModelBase
{
    private bool _isVisible = true;

    private int _order;

    public string Id { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary>分组：左栏 / 右栏。</summary>
    public string Group { get; init; } = "右栏";

    public string Hint { get; init; } = string.Empty;

    /// <summary>上移 / 下移 / 显示开关（由 PortfolioViewModel 注入，避免模板里跨层绑定）。</summary>
    public RelayCommand? UpCommand { get; set; }

    public RelayCommand? DownCommand { get; set; }

    public RelayCommand? ToggleCommand { get; set; }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    public int Order
    {
        get => _order;
        set => SetProperty(ref _order, value);
    }
}

/// <summary>页面卡片清单：新增卡片只要在这里登记一条，视图里对应控件命名后即可参与自定义布局。</summary>
public static class LayoutCatalog
{
    /// <summary>默认顺序与标题。</summary>
    public static readonly IReadOnlyList<LayoutWidget> Defaults = new ReadOnlyCollection<LayoutWidget>(new[]
    {
        New("header", "概览标题", "右栏", "持仓总览标题、监测状态与快捷操作"),
        New("kpi", "关键指标", "右栏", "总市值 / 总成本 / 总盈亏 / 今日 / 本月至今 / 涨跌分布"),
        New("table", "持仓明细", "右栏", "持仓表格与合计行"),
        New("risk", "风险指标", "右栏", "区间与年化收益、波动率、最大回撤、夏普、Beta"),
        New("watch", "自选", "右栏", "只跟踪价格的标的，记录加入以来涨跌，不计成本"),
        New("book", "盘口五档", "右栏", "买卖五档价格与挂单手数"),
        New("limitup", "涨停分析", "右栏", "未来 10 日涨停推演与异动阈值"),
        New("research", "研究 · AI 对话", "右栏", "左侧相关文章，右侧多轮 AI 对话与历史会话"),
        New("sector", "热门板块", "右栏", "今日行业板块涨跌榜"),
        New("detail", "持仓详情", "右栏", "区间 K 线、均线、成交量与主力资金"),
        New("edit", "持仓维护", "左栏", "录入成本 / 数量并保存"),
        New("deviation", "偏离率参数", "左栏", "均线周期与买卖偏离率"),
        New("fields", "显示字段", "左栏", "表格列开关"),
        New("quote", "行情", "左栏", "刷新行情与重新读取配置"),
    });

    private static LayoutWidget New(string id, string title, string group, string hint) => new()
    {
        Id = id,
        Title = title,
        Group = group,
        Hint = hint,
    };

    /// <summary>按 id 取标题（找不到时返回 id 本身）。</summary>
    public static string TitleOf(string id) => Defaults.FirstOrDefault(w => w.Id == id)?.Title ?? id;
}
