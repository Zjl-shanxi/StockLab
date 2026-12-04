using StockLab.Core.Models;
using Xunit;

namespace StockLab.Tests;

/// <summary>全局热键文本解析。</summary>
public sealed class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Alt+F", true)]
    [InlineData("ctrl+shift+k", true)]
    [InlineData("Win+F12", true)]
    [InlineData("F", false)]
    [InlineData("Ctrl", false)]
    [InlineData("Ctrl+Alt+F+G", false)]
    [InlineData("Ctrl+Alt+F25", false)]
    [InlineData("Ctrl+~", true)]
    [InlineData("Ctrl+Shift+`", true)]
    [InlineData("Alt+-", true)]
    [InlineData("Ctrl+[", true)]
    [InlineData("Alt+Space", true)]
    [InlineData("Ctrl+Left", true)]
    [InlineData("Ctrl+Num5", true)]
    [InlineData("Ctrl+$", false)]
    [InlineData("", false)]
    public void TryParse_ShouldValidate(string text, bool expected)
    {
        Assert.Equal(expected, HotkeyParser.TryParse(text, out _, out _));
    }

    [Fact]
    public void TryParse_ShouldMapModifiersAndVirtualKey()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+F", out var spec, out _));
        Assert.Equal(HotkeyParser.ModControl | HotkeyParser.ModAlt, spec.Modifiers);
        Assert.Equal((uint)'F', spec.VirtualKey);
    }

    [Fact]
    public void TryParse_ShouldAutoAddShiftForShiftedSymbols()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+~", out var spec, out _));
        Assert.Equal(HotkeyParser.ModControl | HotkeyParser.ModShift, spec.Modifiers);
        Assert.Equal(0xC0u, spec.VirtualKey);
    }

    [Fact]
    public void TryParse_ShouldAcceptNavAndNumpadKeys()
    {
        Assert.True(HotkeyParser.TryParse("Alt+Space", out var space, out _));
        Assert.Equal(0x20u, space.VirtualKey);

        Assert.True(HotkeyParser.TryParse("Ctrl+Num5", out var num, out _));
        Assert.Equal(0x65u, num.VirtualKey);
    }

    [Fact]
    public void TryParse_ShouldMapFunctionKeys()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Shift+F5", out var spec, out _));
        Assert.Equal(0x74u, spec.VirtualKey);
        Assert.Equal(HotkeyParser.ModControl | HotkeyParser.ModShift, spec.Modifiers);
    }
}