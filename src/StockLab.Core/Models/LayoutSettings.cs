// ********************************************
//  ClassName：       LayoutSettings.cs
//  CreateTime：      2026-12-01  14:46
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  14:48
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>
/// 页面卡片布局设置：每张卡片一条记录，允许排序、隐藏，隐藏后可在「自定义」里重新加回来，
/// 交互参照手机下拉通知栏的快捷开关编辑。
/// </summary>
public sealed class LayoutWidgetSetting
{
    /// <summary>卡片标识（如 kpi / table / detail / edit / deviation / fields / quote）。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>是否显示。</summary>
    public bool Visible { get; set; } = true;

    /// <summary>排序序号，小的在上。</summary>
    public int Order { get; set; }
}
