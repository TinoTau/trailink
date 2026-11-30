using Trailink.Api.Models;
using Trailink.Api.Services.Weather;

namespace Trailink.Api.Services.Route;

/// <summary>路线图上认得的一个地点。没定位的目的地 <see cref="Latitude"/> / <see cref="Longitude"/> 为 null，不画。</summary>
/// <param name="Key">同一地点的唯一键：天气地点用 <see cref="ForecastPoints"/> 的键，其他目的地用目的地 Id。</param>
/// <param name="WeatherKey">有天气预报的地点；其他为 null。</param>
public sealed record RoutePlace(string Key, string Name, double? Latitude, double? Longitude, string? WeatherKey)
{
    public bool Located => Latitude is not null && Longitude is not null;
}

/// <summary>
/// 路线图认得的全部地点：
/// <list type="bullet">
/// <item>天气地点（7 个常用住宿地点、奥马鲁、库克山、米尔福德峡湾），坐标写在 <see cref="ForecastPoints"/>；</item>
/// <item>活动库里公司账户定过位的目的地。没定位的也收进来，用来说明「没有定位」。</item>
/// </list>
/// 只认到城镇，不认酒店。和天气地点同名的目的地算同一个地点，用代码里的坐标。
/// 订单文字里提到的是哪个地点由 AI 识别（<see cref="OrderRouteRecognizer"/>），AI 只能用这里的名字。
/// </summary>
public sealed class RoutePlaceBook
{
    private const int MinNameLength = 2;

    /// <summary>天气地点在文字里的其他写法。</summary>
    private static readonly IReadOnlyDictionary<string, string[]> Aliases = new Dictionary<string, string[]>
    {
        ["基"] = ["Christchurch"],
        ["凯"] = ["Kaikoura", "Kaikōura"],
        ["特"] = ["Lake Tekapo", "Tekapo"],
        ["瓦"] = ["Wanaka", "Wānaka", "瓦娜卡"],
        ["皇"] = ["Queenstown"],
        ["蒂"] = ["Te Anau"],
        ["但"] = ["Dunedin", "达尼丁"],
        [ForecastPoints.Oamaru] = ["奥马鲁", "Oamaru"],
        [ForecastPoints.MountCook] = ["库克山", "Mount Cook", "Mt Cook", "Aoraki"],
        [ForecastPoints.Milford] = ["米尔福德", "Milford"],
    };

    /// <summary>天气地点在路线图上显示的名字（查询地点的全名太长）。</summary>
    private static readonly IReadOnlyDictionary<string, string> ShortNames = new Dictionary<string, string>
    {
        [ForecastPoints.MountCook] = "库克山",
        [ForecastPoints.Milford] = "米尔福德峡湾",
    };

    private readonly List<(string Name, RoutePlace Place)> _names = [];
    private readonly Dictionary<Guid, RoutePlace> _byDestination = [];

    public static RoutePlaceBook Build(IEnumerable<Destination> destinations)
    {
        var book = new RoutePlaceBook();
        foreach (var point in ForecastPoints.All)
        {
            var place = new RoutePlace(point.Key, ShortNames.GetValueOrDefault(point.Key, point.Name),
                (double)point.Latitude, (double)point.Longitude, point.Key);
            var preset = Places.All.FirstOrDefault(item => item.Mark == point.Key);
            // 标准名称（显示用的名字）放第一个：AI 照地点名单的标准名称回答，要按它对得回来。
            book.AddNames(place, [place.Name, point.Name, preset?.NameEn, .. Aliases.GetValueOrDefault(point.Key, [])]);
            if (preset is not null)
            {
                book._byDestination[preset.Id] = place;
            }
        }

        foreach (var destination in destinations.Where(item => !book._byDestination.ContainsKey(item.Id)))
        {
            var place = book.FindByName(destination.NameZh) ?? book.FindByName(destination.NameEn)
                ?? new RoutePlace(destination.Id.ToString(), destination.NameZh ?? destination.NameEn ?? string.Empty,
                    (double?)destination.Latitude, (double?)destination.Longitude, null);
            book._byDestination[destination.Id] = place;
            book.AddNames(place, [destination.NameZh, destination.NameEn]);
        }

        return book;
    }

    public RoutePlace? ByDestination(Guid destinationId) => _byDestination.GetValueOrDefault(destinationId);

    private static readonly RoutePlaceBook BuiltInOnly = Build([]);

    /// <summary>
    /// 坐标写在代码里的天气地点：7 个常用地点，或和天气地点同名的目的地（如手动建的「奥马鲁」）。
    /// 这些目的地的坐标不能在活动库里改；其他目的地返回 null。
    /// </summary>
    public static RoutePlace? BuiltIn(Destination destination) =>
        BuiltInOnly.ByDestination(destination.Id)
        ?? BuiltInOnly.FindByName(destination.NameZh)
        ?? BuiltInOnly.FindByName(destination.NameEn);

    /// <summary>按名字找地点：标准名称或任一别名（不分大小写），找不到返回 null。AI 识别结果里的地名用这个对回来。</summary>
    public RoutePlace? ByName(string? name) => FindByName(name);

    /// <summary>交给 AI 的地点名单：每个地点的标准名称（显示用的名字）和其他写法，按标准名称排。</summary>
    public List<(string Name, List<string> Aliases)> Catalog() =>
        _names.GroupBy(item => item.Place)
            .Select(group => (group.Key.Name, group.Select(item => item.Name).Where(name => name != group.Key.Name).OrderBy(name => name).ToList()))
            .OrderBy(item => item.Name, StringComparer.Ordinal)
            .ToList();

    private RoutePlace? FindByName(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : _names.FirstOrDefault(item => string.Equals(item.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)).Place;

    private void AddNames(RoutePlace place, IEnumerable<string?> names)
    {
        foreach (var name in names.Select(item => item?.Trim()).Distinct())
        {
            if (name is { Length: >= MinNameLength } && !_names.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                _names.Add((name, place));
            }
        }
    }
}
