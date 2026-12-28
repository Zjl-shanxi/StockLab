using System.ComponentModel;

namespace StockLab.UI.Common;

/// <summary>新手说明开关的全局状态（所有 HelpNote 绑定这一份）。</summary>
public sealed class HelpHintsState : INotifyPropertyChanged
{
    private bool _isVisible = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value)
            {
                return;
            }

            _isVisible = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
        }
    }
}

/// <summary>参数新手说明的全局开关：默认打开，可在设置页关闭。</summary>
public static class HelpHints
{
    public static HelpHintsState Current { get; } = new();
}
