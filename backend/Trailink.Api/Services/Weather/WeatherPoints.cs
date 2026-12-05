using Trailink.Api.Models;
using Trailink.Api.Services.Route;

namespace Trailink.Api.Services.Weather;

/// <summary>
/// 每一轮要查天气的地点，以及从住宿文字认出城镇用的名字。
/// <list type="bullet">
/// <item>代码里写了坐标的 <see cref="ForecastPoints"/>（10 个）；</item>
/// <item>活动库里定过位的其他目的地（补进去的城镇、公司账户自己定位的），查询键是目的地 Id。</item>
/// </list>
/// 目的地每轮刷新天气前从数据库重读一次（<see cref="WeatherRefresh"/>），新定位的目的地下一轮（最多 3 小时）就有天气。
/// </summary>
public sealed class WeatherPoints
{
    /// <summary>目的地最多查这么多个（按名字排），防止活动库越来越大时每轮查询变慢、收费来源的费用变高。</summary>
    public const int MaxDestinations = 60;

    /// <summary>住宿文字里至少这么长的名字才拿来认城镇，免得「特」「瓦」这样的单字到处都对上。</summary>
    private const int MinNameLength = 2;

    /// <summary>只有代码里的 10 个地点：数据库还没读出来之前、测试里都用它。</summary>
    public static readonly WeatherPoints BuiltInOnly = new();

    private volatile Snapshot _current = Snapshot.Create([]);

    /// <summary>这一轮要查的全部地点，代码里的 10 个在前。</summary>
    public IReadOnlyList<ForecastPoints.Point> All => _current.Points;

    /// <summary>超过 <see cref="MaxDestinations"/> 没收进来的目的地个数，刷新时记日志。</summary>
    public int Dropped => _current.Dropped;

    /// <summary>换成新的一批目的地。只收定过位、不是常用地点、名字和代码里的天气地点不重复的。</summary>
    public void Load(IEnumerable<Destination> destinations) => _current = Snapshot.Create(destinations);

    /// <summary>
    /// 文字里提到的地点键：任一名字（中文名、英文名、别名，不分大小写）出现在文字里就算，
    /// 例如「MacKenzie Country Hotel, Twizel」认成特威泽尔、「Tekapo Lodge」认成特卡波。
    /// <list type="bullet">
    /// <item>英文名要是一个完整的词：「Gorge Road」不算戈尔（Gore），「Foxton」不算福克斯。</item>
    /// <item>库克山、米尔福德是地标，很多酒店名里带（「Aoraki Court Motel, Twizel」「Mt Cook View Motel」「Milford Rd, Te Anau」），
    /// 文字里还提到别的城镇时按城镇，只提到地标才算住在那里。</item>
    /// <item>同时出现几个时取名字最长的，一样长取靠前的。</item>
    /// </list>
    /// 都没有返回 null。
    /// </summary>
    public string? Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var names = _current.Names;
        return Best(text, names.Where(item => !Landmarks.Contains(item.Key))) ?? Best(text, names.Where(item => Landmarks.Contains(item.Key)));
    }

    /// <summary>当地点用时排在城镇后面的地标。</summary>
    private static readonly HashSet<string> Landmarks = [ForecastPoints.MountCook, ForecastPoints.Milford];

    private static string? Best(string text, IEnumerable<(string Name, string Key)> names)
    {
        string? best = null;
        var bestLength = 0;
        var bestIndex = int.MaxValue;
        foreach (var (name, key) in names)
        {
            var index = IndexOfName(text, name);
            if (index >= 0 && (name.Length > bestLength || (name.Length == bestLength && index < bestIndex)))
            {
                (best, bestLength, bestIndex) = (key, name.Length, index);
            }
        }

        return best;
    }

    /// <summary>名字在文字里的位置；拉丁字母开头或结尾的名字，前后不能紧挨着字母（整词）。</summary>
    private static int IndexOfName(string text, string name)
    {
        for (var start = 0; start <= text.Length - name.Length;)
        {
            var index = text.IndexOf(name, start, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return -1;
            }

            var end = index + name.Length;
            var headOk = !IsLatin(name[0]) || index == 0 || !char.IsLetter(text[index - 1]);
            var tailOk = !IsLatin(name[^1]) || end == text.Length || !char.IsLetter(text[end]);
            if (headOk && tailOk)
            {
                return index;
            }

            start = index + 1;
        }

        return -1;
    }

    private static bool IsLatin(char value) => value < 0x250 && char.IsLetter(value);

    private sealed record Snapshot(
        IReadOnlyList<ForecastPoints.Point> Points,
        IReadOnlyList<(string Name, string Key)> Names,
        int Dropped)
    {
        public static Snapshot Create(IEnumerable<Destination> destinations)
        {
            var points = new List<ForecastPoints.Point>(ForecastPoints.All);
            var names = new List<(string, string)>();
            // 返回这次新收进来的名字个数：同名的目的地只算第一个，后面的不再单独查天气。
            int AddNames(string key, IEnumerable<string?> values)
            {
                var added = 0;
                foreach (var name in values.Select(item => item?.Trim()))
                {
                    if (name is { Length: >= MinNameLength } &&
                        !names.Any(item => string.Equals(item.Item1, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        names.Add((name, key));
                        added++;
                    }
                }

                return added;
            }

            foreach (var point in ForecastPoints.All)
            {
                var preset = Places.All.FirstOrDefault(item => item.Mark == point.Key);
                AddNames(point.Key, [preset?.Name, preset?.NameEn, .. ForecastPoints.Aliases.GetValueOrDefault(point.Key, [])]);
            }

            var located = destinations
                .Where(item => item.Mark is null && item.Latitude is not null && item.Longitude is not null)
                .Where(item => RoutePlaceBook.BuiltIn(item) is null)
                .OrderBy(item => item.NameZh ?? item.NameEn, StringComparer.Ordinal)
                .ThenBy(item => item.Id)
                .ToList();
            var dropped = 0;
            foreach (var destination in located)
            {
                if (points.Count - ForecastPoints.All.Count >= MaxDestinations)
                {
                    dropped++;
                    continue;
                }

                var key = destination.Id.ToString();
                if (AddNames(key, [destination.NameZh, destination.NameEn]) == 0)
                {
                    continue;
                }

                points.Add(new ForecastPoints.Point(
                    key,
                    destination.NameZh ?? destination.NameEn ?? key,
                    Math.Round(destination.Latitude!.Value, 4),
                    Math.Round(destination.Longitude!.Value, 4)));
            }

            return new Snapshot(points, names, dropped);
        }
    }
}
