// ********************************************
//  ClassName：       LadderView.axaml.cs
//  CreateTime：      2026-12-04  11:45
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  11:45
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using StockLab.UI.Common;

namespace StockLab.UI.Views;

/// <summary>连板天梯独立页：放大显示各梯队与个股（共用持仓页的数据）。</summary>
public partial class LadderView : UserControl
{
    public LadderView()
    {
        InitializeComponent();

        // 每次切到本页都拉一次涨停池，避免"切过去是空白"
        AttachedToVisualTree += (_, _) =>
        {
            if (DataContext is ViewModels.PortfolioViewModel viewModel)
            {
                _ = viewModel.RefreshLimitUpAsync();
            }
        };
    }
    /// <summary>把当前天梯页导出成 4K PNG（默认 3840 宽，可选 2K）。</summary>
    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        try
        {
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "保存连板天梯图片",
                SuggestedFileName = $"连板天梯-{DateTime.Now:yyyyMMdd-HHmm}.png",
                DefaultExtension = "png",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("PNG 图片") { Patterns = new[] { "*.png" } },
                },
            });

            if (file is null)
            {
                return;
            }

            var path = file.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            // 渲染前把滚动位置归零：否则 ScrollViewer 的位移会被画进去，导致文字错位/重叠
            var scroll = this.FindControl<ScrollViewer>("ExportScroll");
            var savedOffset = scroll?.Offset ?? default;
            if (scroll is not null)
            {
                scroll.Offset = new Avalonia.Vector(0, 0);
            }

            var size = VisualExporter.Save(ExportRoot, path, VisualExporter.DefaultTargetWidth);

            if (scroll is not null)
            {
                scroll.Offset = savedOffset;
            }
            if (size is { } actual)
            {
                StatusText.Text = $"已保存 {actual.Width}×{actual.Height}";
            }
            else
            {
                StatusText.Text = "保存失败（内容为空或渲染异常）";
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("保存天梯图片失败", ex);
        }
    }
}
