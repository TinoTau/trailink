using Trailink.Api.DTOs;

namespace Trailink.Api.Services.Route;

/// <summary>当天的活动，只用来在每天的列表里显示（地点已经由 AI 识别进 <see cref="RecognizedRouteDay.Stops"/>）。</summary>
public sealed record RouteActivityInput(string Content, DateTime? Time);

/// <summary>
/// 按 AI 识别结果把每天连成线：前一晚住宿城镇（或当天写明的出发地）→ 途经地 → 当晚住宿城镇；接机从机场开始，送机到机场结束。
/// 能连就连；连不上的地方照原样断开并说明原因，不替订单改正。
/// <list type="bullet">
/// <item>断开：住宿没写（最后一天、送机那天除外）、住宿看不出城镇、住宿城镇没定位、当天写明的出发地不是前一晚住的城镇。</item>
/// <item>要确认：送机 / 接机没写哪个机场（按离得近的基督城或皇后镇画）；送机那天除了去机场没有别的行程，前一晚住处离机场直线超过 <see cref="FarAirportKm"/> 公里。</item>
/// <item>送机后第二天：写了接机（比如坐国内航班到另一个机场）算接得上；没写接机算断开。</item>
/// </list>
/// 地名不在地点名单里、或没定位的，列在当天「没有定位」里，地图上不画。
/// </summary>
public static class RouteBuilder
{
    /// <summary>只送机的那天，前一晚住处离机场超过这个直线距离就要确认。</summary>
    public const double FarAirportKm = 100;

    public static OrderRouteDto Build(
        Guid orderId,
        RecognizedRoute recognized,
        IReadOnlyDictionary<DateOnly, IReadOnlyList<RouteActivityInput>> activities,
        RoutePlaceBook book,
        Func<string, DateOnly, string?> weather)
    {
        var result = new OrderRouteDto { OrderId = orderId };
        var days = recognized.Days.OrderBy(day => day.ServiceDate).ToList();
        RoutePlace? previousStay = null;
        var previousDropoff = false;
        for (var index = 0; index < days.Count; index++)
        {
            var builder = new DayBuilder(days[index], index + 1, index == 0, index == days.Count - 1, previousStay, previousDropoff, book);
            var dto = builder.Build(activities.GetValueOrDefault(days[index].ServiceDate, []), weather);
            result.Days.Add(dto);
            previousStay = builder.StayForNextDay;
            previousDropoff = days[index].Airport == RouteAirport.Dropoff;
        }

        return Count(result, result.Days.Select(day => day.ServiceDate).ToHashSet());
    }

    /// <summary>
    /// 只留下其中几天（抢单池的司导只看还没派的日期）。连线按整张单算好再挑，前一晚住宿、哪天是最后一天都照整张单。
    /// </summary>
    public static OrderRouteDto Only(OrderRouteDto route, IReadOnlySet<DateOnly> dates)
    {
        Count(route, dates);
        route.Days = route.Days.Where(day => dates.Contains(day.ServiceDate)).ToList();
        return route;
    }

    /// <summary>
    /// 只数看得到的日期（<paramref name="visible"/>）上的问题，按整张单的前后关系算：
    /// <list type="bullet">
    /// <item>断开：看得到的某天（不是整张单第一天）接不上前一天，算一处；看得到的某天住宿接不上，而整张单的下一天看不到或没有下一天，也算一处（不然没人算它）。</item>
    /// <item>要确认：看得到的日期上的全部「!」。</item>
    /// </list>
    /// </summary>
    private static OrderRouteDto Count(OrderRouteDto route, IReadOnlySet<DateOnly> visible)
    {
        var days = route.Days;
        route.BreakCount = 0;
        route.ConfirmCount = 0;
        for (var i = 0; i < days.Count; i++)
        {
            if (!visible.Contains(days[i].ServiceDate))
            {
                continue;
            }

            var nextHidden = i == days.Count - 1 || !visible.Contains(days[i + 1].ServiceDate);
            route.BreakCount += (i > 0 && !days[i].ConnectedFromPrevious ? 1 : 0) + (days[i].StayBroken && nextHidden ? 1 : 0);
            route.ConfirmCount += days[i].Issues.Count(issue => issue.Level == RouteIssueLevels.Confirm);
        }

        return route;
    }

    /// <summary>两点间的球面直线距离（公里）。</summary>
    public static double DistanceKm(RoutePlace a, RoutePlace b)
    {
        const double earthKm = 6371;
        double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(b.Latitude!.Value - a.Latitude!.Value);
        var dLon = Rad(b.Longitude!.Value - a.Longitude!.Value);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) +
                Math.Cos(Rad(a.Latitude.Value)) * Math.Cos(Rad(b.Latitude.Value)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * earthKm * Math.Asin(Math.Sqrt(h));
    }

    private static string Km(double km) => $"{Math.Round(km / 10) * 10:0}";

    /// <summary>一天的连线。按顺序：出发 → 接机 → 途经 → 住宿 / 送机。</summary>
    /// <param name="previousDropoff">前一天送机，行程在机场结束（这天要写接机才接得上，比如坐国内航班到另一个机场）。</param>
    private sealed class DayBuilder(
        RecognizedRouteDay day,
        int number,
        bool first,
        bool last,
        RoutePlace? previousStay,
        bool previousDropoff,
        RoutePlaceBook book)
    {
        private readonly RouteDayDto _dto = new() { Number = number, ServiceDate = day.ServiceDate };
        private readonly List<(RoutePlace Place, string Kind)> _places = [];
        private readonly List<string> _unlocated = [];

        /// <summary>第二天从哪里接：有坐标的住宿城镇；送机那天行程结束，没有。</summary>
        public RoutePlace? StayForNextDay { get; private set; }

        public RouteDayDto Build(IReadOnlyList<RouteActivityInput> activities, Func<string, DateOnly, string?> weather)
        {
            var dropoff = day.Airport == RouteAirport.Dropoff;
            var stay = Place(day.Stay);
            var start = AddStart();
            if (day.Airport == RouteAirport.Pickup)
            {
                Add(Airport(stay ?? Place(day.Stops.FirstOrDefault()) ?? previousStay, "接机"), RouteStopKinds.Via);
            }

            foreach (var name in day.Stops)
            {
                Add(Place(name), RouteStopKinds.Via);
            }

            AddStay(stay, dropoff);
            if (dropoff)
            {
                var airport = Airport(previousStay ?? LastLocated(), "送机");
                Add(airport, RouteStopKinds.Via);
                CheckLongDropoff(start, airport);
            }

            _unlocated.AddRange(day.Unknown);
            _dto.Unlocated = _unlocated.Distinct().ToList();
            _dto.Stops = Stops(weather);
            _dto.Activities = activities.OrderBy(item => item.Time ?? DateTime.MaxValue)
                .Select(item => new RouteActivityDto { Content = item.Content, Time = item.Time })
                .ToList();
            StayForNextDay = dropoff ? null : stay is { Located: true } ? stay : null;
            return _dto;
        }

        /// <summary>出发地：写明的出发地，没写就接着前一晚住的地方。写明的和前一晚不同算断开。</summary>
        private RoutePlace? AddStart()
        {
            var declared = Place(day.Start);
            if (declared is not null && previousStay is not null && declared != previousStay)
            {
                _dto.Issues.Add(Break($"写的是从{declared.Name}出发，但前一晚住在{previousStay.Name}"));
            }

            var start = declared ?? previousStay;
            var pickup = day.Airport == RouteAirport.Pickup;
            _dto.ConnectedFromPrevious = first || (previousStay is not null && start == previousStay) || (previousDropoff && pickup);
            if (previousDropoff && !pickup)
            {
                _dto.Issues.Add(Break("前一天已经送机，这天没写从哪里接"));
            }

            Add(start, RouteStopKinds.Start);
            return start;
        }

        /// <summary>住宿：没写只在最后一天和送机那天不算断开；看不出城镇、没定位都算断开。</summary>
        private void AddStay(RoutePlace? stay, bool dropoff)
        {
            string? problem = (stay, day.Stay, day.StayText) switch
            {
                ({ Located: true }, _, _) => null,
                ({ Located: false }, _, _) => $"{stay!.Name}还没有定位",
                (null, string name, _) => $"住宿「{name}」不在地点名单里",
                (null, null, string text) when !string.IsNullOrWhiteSpace(text) => $"住宿「{text}」看不出在哪个城镇",
                _ when last || dropoff => null,
                _ => "没写住宿城镇",
            };
            if (problem is not null)
            {
                _dto.StayBroken = true;
                _dto.Issues.Add(Break(problem));
            }

            if (stay is { Located: true })
            {
                Add(stay, RouteStopKinds.Stay);
            }
        }

        /// <summary>
    /// 接送机的机场：订单写明的基督城或皇后镇；没写就取离 <paramref name="near"/> 近的那个，并要求确认。
    /// 送机按前一晚住处（没有就按当天最后一个点），接机按当晚住处。
    /// </summary>
        private RoutePlace? Airport(RoutePlace? near, string what)
        {
            if (Place(day.AirportPlace) is { } stated)
            {
                return stated;
            }

            var towns = RouteAirport.Towns.Select(book.ByName).OfType<RoutePlace>().ToList();
            if (near is not { Located: true })
            {
                _dto.Issues.Add(Confirm($"{what}没写是哪个机场，地图上没画"));
                return null;
            }

            var nearest = towns.MinBy(town => DistanceKm(near, town))!;
            _dto.Issues.Add(Confirm($"{what}没写是哪个机场，按离得近的{nearest.Name}画", nearest));
            return nearest;
        }

        /// <summary>只送机（出发后直接去机场）的那天，前一晚住处离机场远要确认。</summary>
        private void CheckLongDropoff(RoutePlace? start, RoutePlace? airport)
        {
            var onlyTransfer = !_places.Any(item => item.Place != start && item.Place != airport);
            if (!onlyTransfer || start is not { Located: true } || airport is null || start == airport)
            {
                return;
            }

            var km = DistanceKm(start, airport);
            if (km > FarAirportKm)
            {
                _dto.Issues.Add(Confirm($"送机，但前一晚住在{start.Name}，离{airport.Name}直线约 {Km(km)} 公里", airport));
            }
        }

        private RoutePlace? Place(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var place = book.ByName(name);
            if (place is null)
            {
                _unlocated.Add(name.Trim());
            }

            return place;
        }

        private void Add(RoutePlace? place, string kind)
        {
            if (place is null)
            {
                return;
            }

            if (!place.Located)
            {
                _unlocated.Add(place.Name);
                return;
            }

            _places.Add((place, kind));
        }

        private RoutePlace? LastLocated() => _places.Count > 0 ? _places[^1].Place : null;

        /// <summary>相邻的同一地点合成一个（取后面的类型）。</summary>
        private List<RouteStopDto> Stops(Func<string, DateOnly, string?> weather)
        {
            var stops = new List<(RoutePlace Place, string Kind)>();
            foreach (var item in _places)
            {
                if (stops.Count > 0 && stops[^1].Place == item.Place)
                {
                    stops[^1] = item;
                }
                else
                {
                    stops.Add(item);
                }
            }

            return stops.Select(item => new RouteStopDto
            {
                Name = item.Place.Name,
                Latitude = item.Place.Latitude!.Value,
                Longitude = item.Place.Longitude!.Value,
                Kind = item.Kind,
                Weather = item.Place.WeatherKey is string key ? weather(key, day.ServiceDate) : null
            }).ToList();
        }

        private static RouteIssueDto Break(string text) => new() { Level = RouteIssueLevels.Break, Text = text };

        private static RouteIssueDto Confirm(string text, RoutePlace? at = null) => new()
        {
            Level = RouteIssueLevels.Confirm,
            Text = text,
            Latitude = at?.Latitude,
            Longitude = at?.Longitude
        };
    }
}

public static class RouteIssueLevels
{
    public const string Break = "break";
    public const string Confirm = "confirm";
}

public static class RouteStopKinds
{
    public const string Start = "start";
    public const string Via = "via";
    public const string Stay = "stay";
}
