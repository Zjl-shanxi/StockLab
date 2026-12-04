// ********************************************
//  ClassName：       SettingsView.axaml.cs
//  CreateTime：      2026-12-02  11:42
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  11:42
//  UpdateAuthor：    DeepSeek
//  ********************************************

using Avalonia.Controls;
using Avalonia.Input;
using StockLab.UI.Common;

namespace StockLab.UI.Views;

/// <summary>设置页：快捷键、数据源优先级与外观说明。</summary>
public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }
    /// <summary>点「按键捕获」时把焦点拿到按钮上，方便立刻接收按键。</summary>
    private void OnCapturePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control control)
        {
            control.Focus();
        }
    }

    /// <summary>捕获用户按下的组合键，直接写入并应用。</summary>
    private void OnHotkeyKeyDown(object? sender, KeyEventArgs e)
    {
        var text = HotkeyCapture.FromKey(e.Key, e.KeyModifiers);
        if (text is null)
        {
            return;
        }

        if (DataContext is ViewModels.SettingsViewModel viewModel)
        {
            viewModel.HotkeyText = text;
            viewModel.ApplyHotkeyCommand.Execute(null);
        }

        e.Handled = true;
    }
}