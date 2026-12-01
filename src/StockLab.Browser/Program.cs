// ********************************************
//  ClassName：       Program.cs
//  CreateTime：      2026-11-30  20:24
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  20:24
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Browser;
using StockLab.UI;

namespace StockLab.Browser;

/// <summary>浏览器(WASM)入口：把 <see cref="App"/> 挂到 index.html 中 id 为 out 的容器。</summary>
internal sealed partial class Program
{
    private static Task Main(string[] args) => BuildAvaloniaApp().StartBrowserAppAsync("out");

    /// <summary>Avalonia 构建配置。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseBrowser()
            .LogToTrace();
}
