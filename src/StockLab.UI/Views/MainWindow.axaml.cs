// ********************************************
//  ClassName：       MainWindow.axaml.cs
//  CreateTime：      2026-11-30  18:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  18:20
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia.Controls;
using StockLab.UI.Common;

namespace StockLab.UI.Views;

/// <summary>桌面窗口外壳，界面内容统一由 <see cref="MainView"/> 承载，便于浏览器/安卓复用。</summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // 标题栏 / 窗口背景跟随当前主题
        Opened += (_, _) => ThemeManager.Track(this);
    }
}
