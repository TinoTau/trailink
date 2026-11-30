using Trailink.Api.DTOs;

namespace Trailink.Api.Services.Route;

/// <summary>AI 识别出的整张单的路线，存进 <c>order_routes.result</c>。地名都是 <see cref="RoutePlaceBook"/> 里的标准名称。</summary>
public sealed class RecognizedRoute
{
    public List<RecognizedRouteDay> Days { get; set; } = [];
}

/// <summary>AI 识别出的一天。照订单原样，不纠正、不补全。</summary>
public sealed class RecognizedRouteDay
{
    public DateOnly ServiceDate { get; set; }

    /// <summary>当天写明的出发地（如「A → B」的 A）；没写为 null，表示接着前一晚住的地方。</summary>
    public string? Start { get; set; }

    /// <summary>当天按先后经过的地点（行程说明和活动里提到的），可含当晚住宿城镇。</summary>
    public List<string> Stops { get; set; } = [];

    /// <summary>当晚住宿所在城镇；看不出城镇或没写为 null。</summary>
    public string? Stay { get; set; }

    /// <summary>写了住宿但看不出城镇时，住宿原文（如酒店名）。</summary>
    public string? StayText { get; set; }

    /// <summary><see cref="RouteAirport.Pickup"/>、<see cref="RouteAirport.Dropoff"/>，或 null。</summary>
    public string? Airport { get; set; }

    /// <summary>订单写明的机场城镇：基督城或皇后镇；没写为 null。</summary>
    public string? AirportPlace { get; set; }

    /// <summary>提到了、但地点名单里没有的地点，原样记下。</summary>
    public List<string> Unknown { get; set; } = [];

    /// <summary>
    /// 把 AI 给的一天路线（建单草稿里的或单独识别的）整理成存库的样子：去掉空白，接送机只认 pickup / dropoff，
    /// 机场城镇只认基督城、皇后镇，其他值当作没写。
    /// </summary>
    public static RecognizedRouteDay From(DateOnly date, RouteDraftDto route) => new()
    {
        ServiceDate = date,
        Start = Clean(route.Start),
        Stops = Names(route.Stops),
        Stay = Clean(route.Stay),
        StayText = Clean(route.StayText),
        Airport = Clean(route.Airport) is RouteAirport.Pickup or RouteAirport.Dropoff ? route.Airport!.Trim() : null,
        AirportPlace = Clean(route.AirportPlace) is string town && RouteAirport.Towns.Contains(town) ? town : null,
        Unknown = Names(route.Unknown),
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> Names(IEnumerable<string>? values) =>
        (values ?? []).Select(Clean).OfType<string>().ToList();
}

public static class RouteAirport
{
    public const string Pickup = "pickup";
    public const string Dropoff = "dropoff";

    /// <summary>新西兰南岛接送机的两个机场所在城镇（地点名单里的标准名称）。</summary>
    public static readonly IReadOnlyList<string> Towns = ["基督城", "皇后镇"];
}
