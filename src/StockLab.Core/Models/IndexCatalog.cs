namespace StockLab.Core.Models;

/// <summary>
/// 可用于「基准对比」的指数。为避免 000001 既指上证指数又指平安银行的歧义，
/// 指数统一使用带交易所前缀的标识，不从代码前缀推断。
/// </summary>
public sealed record IndexOption(
    string Code,
    string Name,
    string TencentId,
    string EastmoneySecId,
    string TonghuashunId)
{
    public string Display => $"{Name} · {Code}";

    public override string ToString() => Display;
}

/// <summary>内置指数清单，同时给出腾讯 / 东方财富 / 同花顺 三套平台标识。</summary>
public static class IndexCatalog
{
    public const string DefaultCode = "000300";

    public static IReadOnlyList<IndexOption> All { get; } = new[]
    {
        new IndexOption("000300", "沪深300", "sh000300", "1.000300", "hs_1B0300"),
        new IndexOption("000905", "中证500", "sh000905", "1.000905", "hs_1B0905"),
        new IndexOption("000852", "中证1000", "sh000852", "1.000852", "hs_1B0852"),
        new IndexOption("000510", "中证A500", "sh000510", "1.000510", "hs_1B0510"),
        new IndexOption("000001", "上证指数", "sh000001", "1.000001", "hs_1A0001"),
        new IndexOption("000016", "上证50", "sh000016", "1.000016", "hs_1B0016"),
        new IndexOption("000688", "科创50", "sh000688", "1.000688", "hs_1B0688"),
        new IndexOption("399001", "深证成指", "sz399001", "0.399001", "hs_399001"),
        new IndexOption("399006", "创业板指", "sz399006", "0.399006", "hs_399006"),
    };

    public static IndexOption Get(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return All[0];
        }

        foreach (var item in All)
        {
            if (string.Equals(item.Code, code.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return All[0];
    }

    public static bool Exists(string? code) =>
        !string.IsNullOrWhiteSpace(code) &&
        All.Any(x => string.Equals(x.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));
}
