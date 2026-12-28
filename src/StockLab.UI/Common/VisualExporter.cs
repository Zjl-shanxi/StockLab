// ********************************************
//  ClassName：       VisualExporter.cs
//  CreateTime：      2026-12-04  15:45
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  16:05
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace StockLab.UI.Common;

/// <summary>
/// 把界面保存成高清图片：先按「无限高度」完整布局一次（保证整页都在），
/// 再用提高 DPI 的 RenderTargetBitmap 渲染 —— 文字线条是矢量绘制，4K 下依然锐利。
/// </summary>
public static class VisualExporter
{
    /// <summary>默认导出宽度（4K）。</summary>
    public const int DefaultTargetWidth = 3840;

    /// <summary>2K 宽度。</summary>
    public const int TwoKWidth = 2560;

    /// <summary>
    /// 渲染并保存为 PNG。
    /// </summary>
    /// <param name="visual">要导出的可视元素（内容容器，不含外层 ScrollViewer）。</param>
    /// <param name="path">输出文件路径。</param>
    /// <param name="targetWidth">目标像素宽度（默认 3840）。</param>
    /// <returns>实际导出的像素尺寸；失败返回 null。</returns>
    public static (int Width, int Height)? Save(Visual visual, string path, int targetWidth = DefaultTargetWidth)
    {
        try
        {
            if (visual is not Control control)
            {
                return null;
            }

            var width = control.Bounds.Width > 10 ? control.Bounds.Width : control.DesiredSize.Width;
            if (width < 10)
            {
                width = 1200;
            }

            // 1) 无限高度测一次 → 拿到整页自然高度
            control.Measure(new Size(width, double.PositiveInfinity));
            var height = control.DesiredSize.Height;

            // 2) 按自然高度排列，让 ScrollViewer 里的全部内容真正完成布局
            control.Arrange(new Rect(0, 0, width, height));

            // 3) 用真实内容底边修正高度（去掉底部空白，也不会切掉页脚）
            var contentBottom = GetContentBottom(control);
            if (contentBottom > 10 && contentBottom < height)
            {
                height = contentBottom;
                control.Arrange(new Rect(0, 0, width, height));
            }

            if (width < 10 || height < 10)
            {
                return null;
            }

            // 4) 提高 DPI 渲染：像素更多但布局不变
            var ratio = Math.Clamp(targetWidth / width, 1d, 8d);
            var pixelWidth = (int)Math.Round(width * ratio);
            var pixelHeight = (int)Math.Round(height * ratio);

            using var bitmap = new RenderTargetBitmap(
                new PixelSize(pixelWidth, pixelHeight),
                new Vector(96d * ratio, 96d * ratio));

            bitmap.Render(control);

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using (var stream = File.Create(path))
            {
                bitmap.Save(stream);
            }

            return (pixelWidth, pixelHeight);
        }
        catch (Exception ex)
        {
            AppLog.Error("导出图片失败", ex);
            return null;
        }
    }

    /// <summary>取内容树里最靠下的底边（含页脚），用作最终高度。</summary>
    private static double GetContentBottom(Control control)
    {
        if (control is Border { Child: Control inner })
        {
            return inner.Bounds.Bottom;
        }

        if (control is Panel panel && panel.Children.Count > 0)
        {
            return panel.Children[^1].Bounds.Bottom;
        }

        return control.Bounds.Height;
    }
}
