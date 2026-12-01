// ********************************************
//  ClassName：       MovingAverage.cs
//  CreateTime：      2026-11-30  15:58
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  15:58
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Indicators;

/// <summary>均线指标计算。</summary>
public static class MovingAverage
{
    /// <summary>
    /// 计算收盘价简单移动平均（SMA）。
    /// 返回数组与输入等长，前 period-1 个数据点为 null（数据不足）。
    /// </summary>
    /// <param name="bars">按日期升序排列的日线序列。</param>
    /// <param name="period">均线周期（交易日）。</param>
    public static double?[] Simple(IReadOnlyList<Bar> bars, int period)
    {
        var result = new double?[bars.Count];
        if (period <= 0 || bars.Count < period)
        {
            return result;
        }

        var sum = 0d;
        for (var i = 0; i < bars.Count; i++)
        {
            sum += bars[i].Close;
            if (i >= period)
            {
                sum -= bars[i - period].Close;
            }

            if (i >= period - 1)
            {
                result[i] = sum / period;
            }
        }

        return result;
    }

    /// <summary>
    /// 计算偏离率 =（收盘价 - 均线）/ 均线 × 100。
    /// </summary>
    public static double?[] Deviation(IReadOnlyList<Bar> bars, int period)
    {
        var ma = Simple(bars, period);
        var result = new double?[bars.Count];
        for (var i = 0; i < bars.Count; i++)
        {
            var value = ma[i];
            if (value is null || Math.Abs(value.Value) < 1e-9)
            {
                continue;
            }

            result[i] = (bars[i].Close - value.Value) / value.Value * 100d;
        }

        return result;
    }
}
