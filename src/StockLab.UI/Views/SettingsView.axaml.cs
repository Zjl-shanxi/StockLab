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
    private bool _settingsStacked;

    private bool _capturingHotkey;

    /// <summary>手机竖屏：没有物理键盘，隐藏快捷键卡片。</summary>
    private void ApplyMobileLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var card = this.FindControl<Border>("HotkeyCard");
        if (card is not null)
        {
            card.IsVisible = width >= 720d;
        }

        // 桌面宽屏左右两列；可用宽度不足时把右列（行情源 / AI）叠到左列下面。
        var stacked = width < 1040d;
        if (stacked != _settingsStacked)
        {
            _settingsStacked = stacked;
            var root = this.FindControl<Grid>("SettingsRoot");
            var left = this.FindControl<StackPanel>("SettingsLeft");
            var right = this.FindControl<StackPanel>("SettingsRight");
            if (root is not null && left is not null && right is not null)
            {
                if (stacked)
                {
                    root.ColumnDefinitions = new ColumnDefinitions("*");
                    root.RowDefinitions = new RowDefinitions("Auto,Auto");
                    Grid.SetColumn(left, 0);
                    Grid.SetRow(left, 0);
                    Grid.SetColumn(right, 0);
                    Grid.SetRow(right, 1);
                    right.Margin = new Avalonia.Thickness(0, 13, 0, 0);
                }
                else
                {
                    root.ColumnDefinitions = new ColumnDefinitions("*,18,*");
                    root.RowDefinitions = new RowDefinitions("Auto");
                    Grid.SetColumn(left, 0);
                    Grid.SetRow(left, 0);
                    Grid.SetColumn(right, 2);
                    Grid.SetRow(right, 0);
                    right.Margin = new Avalonia.Thickness(0);
                }
            }
        }

    }
    public SettingsView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyMobileLayout(e.NewSize.Width);
        ApplyMobileLayout(Bounds.Width);
    }
    /// <summary>点「按键捕获」时把焦点拿到按钮上，方便立刻接收按键。</summary>
    private void OnCapturePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control control)
        {
            control.Focus();
        }
    }

    /// <summary>只有明确进入捕获模式后才读取按键；平时 Enter / Space / Tab 必须保持按钮激活与焦点导航。</summary>
    private void OnHotkeyKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            EndHotkeyCapture();
            e.Handled = true;
            return;
        }

        // 没有修饰键的单键（Tab / Enter / Space 等）不当作热键，避免把键盘导航键写进配置。
        if (e.KeyModifiers == KeyModifiers.None)
        {
            return;
        }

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

        EndHotkeyCapture();
        e.Handled = true;
    }

    private void OnHotkeyCaptureClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _capturingHotkey = true;
        var button = this.FindControl<Button>("HotkeyCaptureButton");
        if (button is not null)
        {
            button.Content = "请按组合键…（Esc 取消）";
            button.Focus();
        }
    }

    private void OnHotkeyCaptureLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => EndHotkeyCapture();

    private void EndHotkeyCapture()
    {
        if (!_capturingHotkey)
        {
            return;
        }

        _capturingHotkey = false;
        var button = this.FindControl<Button>("HotkeyCaptureButton");
        if (button is not null)
        {
            button.Content = "按键捕获";
        }
    }

    private void OnThemeSystemClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as ViewModels.SettingsViewModel)?.SetTheme(Common.ThemeManager.System);

    private void OnThemeDarkClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as ViewModels.SettingsViewModel)?.SetTheme("dark");

    private void OnThemeLightClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as ViewModels.SettingsViewModel)?.SetTheme("light");

    private async void OnUpdateActionClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is ViewModels.SettingsViewModel viewModel)
        {
            await viewModel.RunPrimaryUpdateActionAsync();
        }
    }

    private void OnUpdateReleasesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as ViewModels.SettingsViewModel)?.OpenUpdateReleases();

    private async void OnExportClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var result = await ViewModels.MainViewModel.Instance.ExportSettingsAsync();
        SetStatus(result);
    }

    private async void OnImportClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var result = await ViewModels.MainViewModel.Instance.ImportSettingsAsync();
        SetStatus(result);
    }

    private async void OnConfirmImportClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var result = await ViewModels.MainViewModel.Instance.ConfirmImportSettingsAsync();
        SetStatus(result);
    }

    private void OnCancelImportClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        SetStatus(ViewModels.MainViewModel.Instance.CancelPendingImport());
    }

    private void SetStatus(string text)
    {
        if (DataContext is ViewModels.SettingsViewModel vm)
        {
            vm.SetDataTransferStatus(text);
        }
    }}
