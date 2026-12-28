using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using StockLab.UI.Common;

namespace StockLab.UI.Controls;

/// <summary>
/// 参数旁的新手说明文字。跟随全局 <see cref="HelpHints"/> 开关自动显隐，
/// 关掉时布局会完全折叠，不留空白。
/// </summary>
public sealed class HelpNote : TextBlock
{
    private bool _hooked;

    public HelpNote()
    {
        Classes.Add("HelpNote");
        TextWrapping = TextWrapping.Wrap;
        IsVisible = HelpHints.Current.IsVisible;
        AttachedToVisualTree += (_, _) =>
        {
            if (!_hooked)
            {
                HelpHints.Current.PropertyChanged += OnStateChanged;
                _hooked = true;
            }

            IsVisible = HelpHints.Current.IsVisible;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_hooked)
            {
                HelpHints.Current.PropertyChanged -= OnStateChanged;
                _hooked = false;
            }
        };
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HelpHintsState.IsVisible))
        {
            IsVisible = HelpHints.Current.IsVisible;
        }
    }
}
