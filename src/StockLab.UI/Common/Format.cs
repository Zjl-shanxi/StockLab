// ********************************************
//  ClassName：       Format.cs
//  CreateTime：      2026-11-30  17:30
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  17:31
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Globalization;

namespace StockLab.UI.Common;

/// <summary>界面数值格式化：统一百分比、金额、净值的显示口径。</summary>
public static class Format
{
    /// <summary>百分比（带正负号），0.1234 → +12.34%。</summary>
    public static string Percent(double value, int digits = 2)
    {
        var text = (value * 100d).ToString("+#,##0." + new string('0', digits) + ";-#,##0." + new string('0', digits) + ";0." + new string('0', digits), CultureInfo.InvariantCulture);
        return value is double.NaN or double.PositiveInfinity or double.NegativeInfinity ? "—" : text + "%";
    }

    /// <summary>百分比（不带符号），0.1234 → 12.34%。</summary>
    public static string PercentPlain(double value, int digits = 2)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return "—";
        }

        return (value * 100d).ToString("0." + new string('0', digits), CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>金额，1234567 → ¥1,234,567。</summary>
    public static string Money(double value, int digits = 0)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return "—";
        }

        var format = digits > 0 ? "#,##0." + new string('0', digits) : "#,##0";
        return "¥" + value.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>普通数值。</summary>
    public static string Number(double value, int digits = 2)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return value > 0 ? "∞" : "—";
        }

        return value.ToString("0." + new string('0', digits), CultureInfo.InvariantCulture);
    }

    /// <summary>价格，按数量级自动选择 2 / 3 位小数。</summary>
    public static string Price(double value)
    {
        var digits = value < 10d ? 3 : 2;
        return value.ToString("0." + new string('0', digits), CultureInfo.InvariantCulture);
    }

    /// <summary>日期。</summary>
    public static string Date(DateTime value) => value == default ? "—" : value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>偏离率数值（已是百分点），-3.2 → -3.20%。</summary>
    public static string Deviation(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return "—";
        }

        return (value > 0 ? "+" : string.Empty) + value.ToString("0.00", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>短日期，用于图表横轴。</summary>
    public static string ShortDate(DateTime value, bool byMonth) =>
        value.ToString(byMonth ? "yyyy-MM" : "MM-dd", CultureInfo.InvariantCulture);
    /// <summary>金额按量级缩写：1.23亿 / 4567万 / 89.0万 / 1234。</summary>
    public static string AmountShort(double value)
    {
        var abs = Math.Abs(value);
        var sign = value < 0 ? "-" : string.Empty;

        if (abs >= 1e8)
        {
            return sign + (abs / 1e8).ToString("0.00") + "亿";
        }

        if (abs >= 1e7)
        {
            return sign + (abs / 1e7).ToString("0.0") + "千万";
        }

        if (abs >= 1e6)
        {
            return sign + (abs / 1e6).ToString("0.0") + "百万";
        }

        if (abs >= 1e4)
        {
            return sign + (abs / 1e4).ToString("0.0") + "万";
        }

        return sign + abs.ToString("N0");
    }

    /// <summary>手数按量级缩写。</summary>
    public static string VolumeShort(double value) => AmountShort(value) + "手";
}
