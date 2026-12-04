// ********************************************
//  ClassName：       DataProviderRegistry.cs
//  CreateTime：      2026-11-30  19:36
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  19:42
//  UpdateAuthor：    DeepSeek
// ********************************************

namespace StockLab.Core.Data;

/// <summary>数据平台类型。</summary>
public enum DataProviderKind
{
    /// <summary>公开在线接口。</summary>
    Online = 0,

    /// <summary>需要商业授权或本地终端的接口（例如同花顺 iFinD）。</summary>
    Commercial = 1,

    /// <summary>内置离线数据。</summary>
    Offline = 2,

    /// <summary>本地文件（CSV 导入）。</summary>
    Local = 3,
}

/// <summary>
/// 一个数据平台的描述信息。新增平台只需实现 <see cref="IBarSource"/> 并在此注册，
/// 界面下拉框、自动降级顺序和文档都会自动跟上。
/// </summary>
public sealed class DataProviderInfo
{
    /// <summary>唯一标识，如 tencent / ths / eastmoney / demo。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>平台展示名，如「同花顺」。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>厂商，如「同花顺」「腾讯」。</summary>
    public string Vendor { get; init; } = string.Empty;

    public DataProviderKind Kind { get; init; } = DataProviderKind.Online;

    /// <summary>接入说明，用于界面提示与文档。</summary>
    public string Note { get; init; } = string.Empty;

    /// <summary>浏览器(WASM)端是否可直接访问（受 CORS 限制的接口为 false）。</summary>
    public bool BrowserFriendly { get; init; }

    /// <summary>是否参与「自动」模式。</summary>
    public bool InAutoChain { get; init; } = true;

    /// <summary>实际实现。</summary>
    public IBarSource Source { get; init; } = null!;

    public override string ToString() => Name;
}

/// <summary>
/// 内置数据平台注册表。自动模式的尝试顺序即数组顺序：
/// 腾讯财经 → 同花顺 → 东方财富 → 离线演示数据。
/// </summary>
public static class DataProviderRegistry
{
    public const string OfflineProviderId = "demo";

    public static IReadOnlyList<DataProviderInfo> All { get; } = new[]
    {
        new DataProviderInfo
        {
            Id = "tencent",
            Name = "腾讯财经",
            Vendor = "腾讯",
            Kind = DataProviderKind.Online,
            Note = "分页拉取前复权日线，长期稳定，作为默认首选源。",
            Source = new TencentBarSource(),
        },
        new DataProviderInfo
        {
            Id = "ths",
            Name = "同花顺",
            Vendor = "同花顺",
            Kind = DataProviderKind.Online,
            Note = "10jqka 公开行情接口，按年回补前复权日线，个股与指数均可取。",
            Source = new TonghuashunBarSource(),
        },
        new DataProviderInfo
        {
            Id = "eastmoney",
            Name = "东方财富",
            Vendor = "东方财富",
            Kind = DataProviderKind.Online,
            Note = "一次请求返回整段区间，请求最少，作为备用源。",
            Source = new EastmoneyBarSource(),
        },
        new DataProviderInfo
        {
            Id = OfflineProviderId,
            Name = "离线演示数据",
            Vendor = "内置",
            Kind = DataProviderKind.Offline,
            Note = "本地确定性生成的行情，断网或演示时使用，不参与联网对比。",
            InAutoChain = false,
            Source = new DemoBarSource(),
        },
    };

    /// <summary>参与自动降级的在线平台，按优先级排列。</summary>
    private static IReadOnlyList<DataProviderInfo> _autoChain =
        All.Where(x => x.Kind == DataProviderKind.Online && x.InAutoChain).ToArray();

    /// <summary>自动链（按用户配置的优先级排序）。</summary>
    public static IReadOnlyList<DataProviderInfo> AutoChain => _autoChain;

    /// <summary>按 id 列表重排自动链：靠前的先用，未列出的保持原顺序排在后面。</summary>
    public static void ApplyPriority(IEnumerable<string>? ids)
    {
        var order = new List<string>();
        if (ids is not null)
        {
            foreach (var id in ids)
            {
                if (!string.IsNullOrWhiteSpace(id) && !order.Contains(id))
                {
                    order.Add(id);
                }
            }
        }

        _autoChain = All
            .Where(x => x.Kind == DataProviderKind.Online && x.InAutoChain)
            .OrderBy(x => order.IndexOf(x.Id) is var i && i >= 0 ? i : int.MaxValue)
            .ToArray();
    }

    /// <summary>可直接在界面选择的在线平台。</summary>
    public static IReadOnlyList<DataProviderInfo> OnlineChoices { get; } =
        All.Where(x => x.Kind == DataProviderKind.Online).ToArray();

    /// <summary>按标识查找平台。</summary>
    public static DataProviderInfo? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return All.FirstOrDefault(x => string.Equals(x.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>取离线数据平台。</summary>
    public static DataProviderInfo Offline => Find(OfflineProviderId)!;
}
