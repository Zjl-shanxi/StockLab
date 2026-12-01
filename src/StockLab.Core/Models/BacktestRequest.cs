// ********************************************
//  ClassName：       BacktestRequest.cs
//  CreateTime：      2026-11-30  15:50
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  15:50
//  UpdateAuthor：    DeepSeek
// ********************************************

namespace StockLab.Core.Models;

/// <summary>
/// 一次回测的完整参数。
/// <para>偏离率阈值单位是「百分点」：买入 -4 表示收盘价低于均线 4% 时买入，卖出 5 表示高于均线 5% 时卖出。</para>
/// </summary>
public class BacktestRequest
{
    /// <summary>标的代码，支持 600519 / sh600519 / 600519.sh 等写法。</summary>
    public string Symbol { get; set; } = "510500";

    /// <summary>基准指数代码，取值见 <see cref="IndexCatalog"/>。</summary>
    public string BenchmarkCode { get; set; } = IndexCatalog.DefaultCode;

    /// <summary>回测起始日期（含）。</summary>
    public DateTime Start { get; set; } = DateTime.Today.AddYears(-1);

    /// <summary>回测截止日期（含）。</summary>
    public DateTime End { get; set; } = DateTime.Today;

    /// <summary>均线周期（交易日），范围 2 - 250。</summary>
    public int MaPeriod { get; set; } = 20;

    /// <summary>买入偏离率阈值，负数。</summary>
    public double BuyDeviation { get; set; } = -4d;

    /// <summary>卖出偏离率阈值，正数。</summary>
    public double SellDeviation { get; set; } = 5d;

    /// <summary>初始资金。</summary>
    public double InitialCapital { get; set; } = 100000d;

    /// <summary>佣金费率，双边收取，0.0005 即万五。</summary>
    public double CommissionRate { get; set; } = 0.0005d;

    /// <summary>最低佣金（单笔），A 股通常 5 元。</summary>
    public double MinCommission { get; set; } = 5d;

    /// <summary>印花税率，仅在卖出时收取。ETF 为 0，股票默认 0.0005。</summary>
    public double StampDutyRate { get; set; } = 0d;

    /// <summary>单次建仓占可用资金比例：1 = 满仓，0.5 = 半仓。</summary>
    public double PositionRatio { get; set; } = 1d;

    /// <summary>最小交易单位，A 股为 100 股。</summary>
    public int LotSize { get; set; } = 100;

    /// <summary>
    /// 参数归一化：纠正正负号写反、区间颠倒、越界数值等常见输入问题。
    /// </summary>
    public void Normalize()
    {
        Symbol = (Symbol ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(Symbol)) Symbol = "510500";

        if (!IndexCatalog.Exists(BenchmarkCode)) BenchmarkCode = IndexCatalog.DefaultCode;

        if (End < Start)
        {
            (Start, End) = (End, Start);
        }

        if (Start == default) Start = DateTime.Today.AddYears(-1);
        if (End == default || End > DateTime.Today.AddDays(1)) End = DateTime.Today;

        MaPeriod = Math.Clamp(MaPeriod, 2, 250);

        // 兼容「买入填正数、卖出填负数」的旧习惯
        if (BuyDeviation > 0) BuyDeviation = -BuyDeviation;
        if (SellDeviation < 0) SellDeviation = Math.Abs(SellDeviation);
        BuyDeviation = Math.Clamp(BuyDeviation, -50d, -0.1d);
        SellDeviation = Math.Clamp(SellDeviation, 0.1d, 50d);

        if (InitialCapital < 1000d) InitialCapital = 100000d;
        CommissionRate = Math.Clamp(CommissionRate, 0d, 0.01d);
        MinCommission = Math.Clamp(MinCommission, 0d, 100d);
        StampDutyRate = Math.Clamp(StampDutyRate, 0d, 0.01d);
        PositionRatio = Math.Clamp(PositionRatio, 0.05d, 1d);
        LotSize = Math.Clamp(LotSize, 1, 1000);
    }

    /// <summary>复制一份参数，避免运行期被界面改到。</summary>
    public BacktestRequest Clone() => (BacktestRequest)MemberwiseClone();

    /// <summary>生成一句话描述，用于结果页标题。</summary>
    public string Describe()
    {
        var index = IndexCatalog.Get(BenchmarkCode);
        return $"MA{MaPeriod} · 买{BuyDeviation:0.#}% / 卖{SellDeviation:0.#}% · 基准 {index.Name}";
    }
}
