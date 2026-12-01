// ********************************************
//  ClassName：       SymbolParser.cs
//  CreateTime：      2026-11-30  16:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:20
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>标准化后的标的标识。</summary>
public sealed class SymbolInfo
{
    /// <summary>6 位数字代码。</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>交易所：sh / sz / bj。</summary>
    public string Market { get; init; } = "sh";

    /// <summary>是否指数。</summary>
    public bool IsIndex { get; init; }

    /// <summary>腾讯行情标识，如 sh600519。</summary>
    public string TencentId => Market + Code;

    /// <summary>东方财富 secid，如 1.600519。</summary>
    public string EastmoneySecId => (Market == "sh" ? "1." : "0.") + Code;

    public override string ToString() => TencentId;
}

/// <summary>
/// 标的代码解析：兼容 600519 / sh600519 / 600519.sh / SH600519 等写法，
/// 并按代码段自动判断交易所（60/68 开头沪市、00/30 开头深市、8/4 开头北交所）。
/// </summary>
public static class SymbolParser
{
    /// <summary>解析代码，失败时返回 false 并给出提示。</summary>
    public static bool TryParse(string? raw, out SymbolInfo info, out string error)
    {
        info = new SymbolInfo();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "请输入标的代码，例如 510500、600519 或 sh600519。";
            return false;
        }

        var text = raw.Trim().ToLowerInvariant().Replace(" ", string.Empty);

        var market = string.Empty;
        string code;

        var dot = text.IndexOf('.');
        if (dot > 0)
        {
            // 600519.sh
            market = text[(dot + 1)..];
            code = text[..dot];
        }
        else if (text.Length == 8 && (text.StartsWith("sh") || text.StartsWith("sz") || text.StartsWith("bj")))
        {
            // sh600519
            market = text[..2];
            code = text[2..];
        }
        else
        {
            code = text;
        }

        if (code.Length != 6 || !code.All(char.IsAsciiDigit))
        {
            error = $"代码「{raw}」格式不正确，应为 6 位数字（如 510500）。";
            return false;
        }

        if (market is not ("sh" or "sz" or "bj"))
        {
            market = InferMarket(code);
        }

        info = new SymbolInfo { Code = code, Market = market };
        return true;
    }

    /// <summary>解析代码，失败时抛出 <see cref="FormatException"/>。</summary>
    public static SymbolInfo Parse(string? raw)
    {
        if (!TryParse(raw, out var info, out var error))
        {
            throw new FormatException(error);
        }

        return info;
    }

    /// <summary>由内置指数构造标的。</summary>
    public static SymbolInfo FromIndex(IndexOption index)
    {
        var id = index.TencentId;
        return new SymbolInfo
        {
            Code = id[2..],
            Market = id[..2],
            IsIndex = true,
        };
    }

    /// <summary>按代码段推断交易所。</summary>
    private static string InferMarket(string code)
    {
        var head = code[0];
        return head switch
        {
            '6' or '5' or '9' => "sh", // 沪市股票 / 沪市 ETF / 沪市 B 股
            '0' or '1' or '2' or '3' => "sz", // 深市股票 / 深市 ETF / 创业板
            '4' or '8' => "bj", // 北交所
            _ => "sh",
        };
    }
}
