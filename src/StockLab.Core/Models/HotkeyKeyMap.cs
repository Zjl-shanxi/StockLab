// ********************************************
//  ClassName：       HotkeyKeyMap.cs
//  CreateTime：      2026-12-02  11:56
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  12:00
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>
/// 热键主键表：把用户输入的符号 / 名称映射到 Win32 虚拟键码。
/// 覆盖字母、数字、F1-F24、标点符号、空格 Tab、导航键、小键盘。
/// </summary>
public static class HotkeyKeyMap
{
    /// <summary>符号 / 名称 → (虚拟键, 是否需要强制 Shift)。</summary>
    private static readonly Dictionary<string, (uint Vk, bool NeedsShift)> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        // 标点（US 布局，~ 与 ` 共用一个物理键，~ 需要 Shift）
        ["`"] = (0xC0, false),
        ["~"] = (0xC0, true),
        ["-"] = (0xBD, false),
        ["_"] = (0xBD, true),
        ["="] = (0xBB, false),
        ["+"] = (0xBB, true),
        ["["] = (0xDB, false),
        ["{"] = (0xDB, true),
        ["]"] = (0xDD, false),
        ["}"] = (0xDD, true),
        ["\\"] = (0xDC, false),
        ["|"] = (0xDC, true),
        [";"] = (0xBA, false),
        [":"] = (0xBA, true),
        ["'"] = (0xDE, false),
        ["\""] = (0xDE, true),
        [","] = (0xBC, false),
        ["<"] = (0xBC, true),
        ["."] = (0xBE, false),
        [">"] = (0xBE, true),
        ["/"] = (0xBF, false),
        ["?"] = (0xBF, true),

        // 功能键
        ["space"] = (0x20, false),
        ["空格"] = (0x20, false),
        ["tab"] = (0x09, false),
        ["enter"] = (0x0D, false),
        ["return"] = (0x0D, false),
        ["esc"] = (0x1B, false),
        ["escape"] = (0x1B, false),
        ["backspace"] = (0x08, false),
        ["insert"] = (0x2D, false),
        ["ins"] = (0x2D, false),
        ["delete"] = (0x2E, false),
        ["del"] = (0x2E, false),
        ["home"] = (0x24, false),
        ["end"] = (0x23, false),
        ["pgup"] = (0x21, false),
        ["pageup"] = (0x21, false),
        ["pgdn"] = (0x22, false),
        ["pagedown"] = (0x22, false),
        ["left"] = (0x25, false),
        ["up"] = (0x26, false),
        ["right"] = (0x27, false),
        ["down"] = (0x28, false),

        // 小键盘
        ["num0"] = (0x60, false),
        ["num1"] = (0x61, false),
        ["num2"] = (0x62, false),
        ["num3"] = (0x63, false),
        ["num4"] = (0x64, false),
        ["num5"] = (0x65, false),
        ["num6"] = (0x66, false),
        ["num7"] = (0x67, false),
        ["num8"] = (0x68, false),
        ["num9"] = (0x69, false),
        ["num*"] = (0x6A, false),
        ["num+"] = (0x6B, false),
        ["num-"] = (0x6D, false),
        ["num."] = (0x6E, false),
        ["num/"] = (0x6F, false),
    };

    /// <summary>尝试解析主键。</summary>
    public static bool TryResolve(string token, out uint virtualKey, out bool needsShift)
    {
        virtualKey = 0;
        needsShift = false;

        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        if (token.Length == 1)
        {
            var ch = char.ToUpperInvariant(token[0]);
            if (ch is >= 'A' and <= 'Z')
            {
                virtualKey = ch;
                return true;
            }

            if (ch is >= '0' and <= '9')
            {
                virtualKey = ch;
                return true;
            }
        }

        if (token.Length is 2 or 3 && (token[0] is 'F' or 'f')
            && int.TryParse(token[1..], out var fn) && fn is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + fn - 1);
            return true;
        }

        if (Map.TryGetValue(token, out var entry))
        {
            virtualKey = entry.Vk;
            needsShift = entry.NeedsShift;
            return true;
        }

        return false;
    }

    /// <summary>已支持的符号，用于界面提示。</summary>
    public static string SupportedSymbols => "` ~ - = [ ] \\ ; ' , . /";
}
