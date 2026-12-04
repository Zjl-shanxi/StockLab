// ********************************************
//  ClassName：       HotkeyCapture.cs
//  CreateTime：      2026-12-02  12:04
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  12:06
//  UpdateAuthor：    DeepSeek
//  ********************************************

using Avalonia.Input;

namespace StockLab.UI.Common;

/// <summary>
/// 把一次按键（含修饰键）转成可保存的热键文本，例如 Ctrl+~、Ctrl+Shift+F5、Alt+Space。
/// 与 <see cref="StockLab.Core.Models.HotkeyParser"/> 的解析结果保持一一对应。
/// </summary>
public static class HotkeyCapture
{
    /// <summary>转换按键；返回 null 表示这次按键不足以构成热键（只按了修饰键）。</summary>
    public static string? FromKey(Key key, KeyModifiers modifiers)
    {
        var name = NameOf(key, modifiers);
        if (name is null)
        {
            return null;
        }

        var parts = new List<string>();
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(KeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(KeyModifiers.Meta))
        {
            parts.Add("Win");
        }

        parts.Add(name);
        return string.Join("+", parts);
    }

    private static string? NameOf(Key key, KeyModifiers modifiers)
    {
        var shifted = modifiers.HasFlag(KeyModifiers.Shift);

        // 字母 / 数字
        if (key is >= Key.A and <= Key.Z)
        {
            return ((char)('A' + (key - Key.A))).ToString();
        }

        if (key is >= Key.D0 and <= Key.D9)
        {
            return ((char)('0' + (key - Key.D0))).ToString();
        }

        if (key is >= Key.F1 and <= Key.F24)
        {
            return "F" + (key - Key.F1 + 1);
        }

        if (key is >= Key.NumPad0 and <= Key.NumPad9)
        {
            return "Num" + (key - Key.NumPad0);
        }

        return key switch
        {
            Key.OemTilde => shifted ? "~" : "`",
            Key.OemMinus => shifted ? "_" : "-",
            Key.OemPlus => shifted ? "+" : "=",
            Key.OemOpenBrackets => shifted ? "{" : "[",
            Key.OemCloseBrackets => shifted ? "}" : "]",
            Key.OemPipe => shifted ? "|" : "\\",
            Key.OemSemicolon => shifted ? ":" : ";",
            Key.OemQuotes => shifted ? "\"" : "'",
            Key.OemComma => shifted ? "<" : ",",
            Key.OemPeriod => shifted ? ">" : ".",
            Key.OemQuestion => shifted ? "?" : "/",
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Enter => "Enter",
            Key.Escape => "Esc",
            Key.Back => "Backspace",
            Key.Insert => "Insert",
            Key.Delete => "Delete",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PgUp",
            Key.PageDown => "PgDn",
            Key.Left => "Left",
            Key.Up => "Up",
            Key.Right => "Right",
            Key.Down => "Down",
            Key.Divide => "Num/",
            Key.Multiply => "Num*",
            Key.Add => "Num+",
            Key.Subtract => "Num-",
            Key.Decimal => "Num.",
            _ => null,
        };
    }
}
