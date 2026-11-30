namespace Trailink.Api.DTOs;

public static class RouteStatuses
{
    public const string Missing = "missing";
    public const string Current = "current";
    public const string Stale = "stale";
}

/// <summary>
/// 订单路线图，照 AI 对订单详情的识别结果画。每天的点按顺序连线，地点之间直接连，不算道路。
/// 前后两天接不上（<see cref="RouteDayDto.ConnectedFromPrevious"/> 为 false）时线断开，前端在两端打红 ✕。
/// </summary>
public class OrderRouteDto
{
    public Guid OrderId { get; set; }

    /// <summary>
    /// missing：还没识别过（没有 <see cref="Days"/>）；current：按订单现在的内容识别的；
    /// stale：订单详情在识别之后改过，地图还是按上次识别的画。
    /// </summary>
    public string Status { get; set; } = RouteStatuses.Missing;

    /// <summary>这个人能不能叫 AI 重新识别（调度员、派到的司导）。</summary>
    public bool CanRecognize { get; set; }

    /// <summary>上次识别的时间。</summary>
    public DateTimeOffset? RecognizedAt { get; set; }

    public List<RouteDayDto> Days { get; set; } = [];

    /// <summary>线断开的处数：前后两天接不上的次数，加上列出的最后一天住宿接不上（后面没有下一天可以算）。</summary>
    public int BreakCount { get; set; }

    /// <summary>要人确认的地方的个数。</summary>
    public int ConfirmCount { get; set; }
}

public class RouteDayDto
{
    /// <summary>订单里的第几天，从 1 开始。</summary>
    public int Number { get; set; }
    public DateOnly ServiceDate { get; set; }

    /// <summary>
    /// 第一个点就是前一晚住的城镇，线和前一天连着。第 1 天总是 true。
    /// 前一晚住宿找不到城镇、或当天写的出发地和前一晚住宿不同时为 false。
    /// </summary>
    public bool ConnectedFromPrevious { get; set; }

    /// <summary>当晚住宿接不上：不是最后一天、也不是送机那天却没写，住宿看不出城镇，或城镇没定位。原因在 <see cref="Issues"/> 里。</summary>
    public bool StayBroken { get; set; }

    /// <summary>当天按顺序经过的点：出发地、途经地、住宿城镇。只有一个点表示当天在同一个城镇。</summary>
    public List<RouteStopDto> Stops { get; set; } = [];

    public List<RouteIssueDto> Issues { get; set; } = [];

    /// <summary>当天提到、但地点名单里没有或还没定位的地点，地图上不画。</summary>
    public List<string> Unlocated { get; set; } = [];

    public List<RouteActivityDto> Activities { get; set; } = [];
}

public class RouteStopDto
{
    public string Name { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    /// <summary>start 出发地，via 途经地，stay 当晚住宿城镇。</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>这一天这个地点的天气短词（如「晴」「降雨6mm」）；没有预报的地点或超出预报天数时为 null。</summary>
    public string? Weather { get; set; }
}

public class RouteIssueDto
{
    /// <summary>break：线在这里断开；confirm：要人确认。</summary>
    public string Level { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>「!」画在哪里；断开的 ✕ 由前端按 <see cref="RouteDayDto.ConnectedFromPrevious"/> 画，这里为 null。</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

/// <summary>当天的活动（订单现在的内容），只在每天的列表里显示。</summary>
public class RouteActivityDto
{
    public string Content { get; set; } = string.Empty;
    public DateTime? Time { get; set; }
}
