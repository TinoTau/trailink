using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Trailink.Api.DTOs;
using Trailink.Api.Models;
using Trailink.Api.Services.Recognition;
using Trailink.Api.Services.Route;

namespace Trailink.Api.Tests;

/// <summary>按 AI 识别结果连线：能连就连，连不上照原样断开并说明原因，不替订单改正。</summary>
public class RouteBuilderTests
{
    private static readonly Guid GlenorchyId = Guid.NewGuid();

    private static readonly RoutePlaceBook Book = RoutePlaceBook.Build(
    [
        new Destination { Id = GlenorchyId, NameZh = "格林诺奇", NameEn = "Glenorchy", Latitude = -44.85m, Longitude = 168.38m },
        new Destination { Id = Guid.NewGuid(), NameZh = "箭镇", NameEn = "Arrowtown", Latitude = -44.94m, Longitude = 168.83m },
        new Destination { Id = Guid.NewGuid(), NameZh = "普卡基湖", NameEn = "Lake Pukaki" },
        new Destination { Id = Guid.NewGuid(), NameZh = "奥马鲁" },
    ]);

    private static readonly DateOnly Start = new(2026, 12, 5);

    private static RecognizedRouteDay Day(
        int number,
        string? stay,
        string? start = null,
        string[]? stops = null,
        string? airport = null,
        string? airportPlace = null,
        string? stayText = null,
        string[]? unknown = null) => new()
    {
        ServiceDate = Start.AddDays(number - 1),
        Stay = stay,
        Start = start,
        Stops = [.. stops ?? []],
        Airport = airport,
        AirportPlace = airportPlace,
        StayText = stayText,
        Unknown = [.. unknown ?? []],
    };

    private static OrderRouteDto Build(params RecognizedRouteDay[] days) =>
        RouteBuilder.Build(
            Guid.NewGuid(),
            new RecognizedRoute { Days = [.. days] },
            new Dictionary<DateOnly, IReadOnlyList<RouteActivityInput>>
            {
                [Start.AddDays(1)] = [new("天空缆车", new DateTime(2026, 12, 6, 15, 0, 0)), new("喝咖啡", null), new("早餐", new DateTime(2026, 12, 6, 8, 0, 0))]
            },
            Book,
            (key, date) => key == "皇" && date == Start.AddDays(3) ? "降雨6mm" : null);

    private static string Names(RouteDayDto day) => string.Join(" → ", day.Stops.Select(stop => stop.Name));

    [Fact]
    public void Located_destination_has_weather_by_its_id()
    {
        // 定过位的目的地也查天气（WeatherPoints），路线图上用目的地 Id 取；没定位的没有。
        Assert.Equal(GlenorchyId.ToString(), Book.ByName("Glenorchy")!.WeatherKey);
        Assert.Null(Book.ByName("普卡基湖")!.WeatherKey);
        Assert.Equal("特", Book.ByName("Tekapo")!.WeatherKey);
    }

    [Fact]
    public void Counter_example_breaks_once_and_asks_to_confirm_the_long_airport_run()
    {
        var route = Build(
            Day(1, "基督城", airport: RouteAirport.Pickup, airportPlace: "基督城"),
            Day(2, "特卡波", start: "基督城", stops: ["特卡波"]),
            Day(3, "皇后镇", start: "特卡波", stops: ["库克山", "普卡基湖", "瓦纳卡", "皇后镇"]),
            Day(4, "皇后镇"),
            Day(5, "皇后镇", start: "皇后镇", stops: ["格林诺奇", "箭镇", "皇后镇"]),
            Day(6, "奥马鲁", start: "基督城", stops: ["奥马鲁"]),
            Day(7, null, start: "奥马鲁", airport: RouteAirport.Dropoff, airportPlace: "基督城"));

        Assert.Equal(1, route.BreakCount);
        Assert.Equal(1, route.ConfirmCount);
        Assert.All(route.Days.Take(5), day => Assert.True(day.ConnectedFromPrevious));
        Assert.Equal("基督城", Names(route.Days[0]));
        Assert.Equal("特卡波 → 库克山 → 瓦纳卡 → 皇后镇", Names(route.Days[2]));
        Assert.Equal(["普卡基湖"], route.Days[2].Unlocated);
        Assert.Equal("皇后镇 → 格林诺奇 → 箭镇 → 皇后镇", Names(route.Days[4]));

        // 第 6 天照订单原样从基督城出发，不替它连到皇后镇。
        var sixth = route.Days[5];
        Assert.False(sixth.ConnectedFromPrevious);
        Assert.Equal("基督城 → 奥马鲁", Names(sixth));
        Assert.Equal("写的是从基督城出发，但前一晚住在皇后镇", Assert.Single(sixth.Issues).Text);

        // 第 7 天送机不需要住宿；只送机，前一晚住在奥马鲁离基督城 200 多公里。
        var last = route.Days[6];
        Assert.True(last.ConnectedFromPrevious);
        Assert.False(last.StayBroken);
        Assert.Equal("奥马鲁 → 基督城", Names(last));
        var confirm = Assert.Single(last.Issues);
        Assert.Equal(RouteIssueLevels.Confirm, confirm.Level);
        Assert.StartsWith("送机，但前一晚住在奥马鲁，离基督城直线约", confirm.Text);
    }

    [Fact]
    public void Airport_not_stated_uses_the_nearer_one_and_asks_to_confirm()
    {
        var route = Build(
            Day(1, "皇后镇", airport: RouteAirport.Pickup),
            Day(2, "皇后镇"),
            Day(3, null, airport: RouteAirport.Dropoff),
            Day(4, "但尼丁", start: "皇后镇"));

        Assert.Equal("皇后镇", Names(route.Days[0]));
        Assert.Equal("接机没写是哪个机场，按离得近的皇后镇画", Assert.Single(route.Days[0].Issues).Text);
        Assert.Equal("送机没写是哪个机场，按离得近的皇后镇画", Assert.Single(route.Days[2].Issues).Text);

        // 送机那天不写住宿不算断开；行程在机场结束，下一天没写接机就接不上。
        Assert.False(route.Days[2].StayBroken);
        Assert.False(route.Days[3].ConnectedFromPrevious);
        Assert.Equal("前一天已经送机，这天没写从哪里接", Assert.Single(route.Days[3].Issues).Text);
        Assert.Equal(1, route.BreakCount);
        Assert.Equal(2, route.ConfirmCount);
    }

    [Fact]
    public void Dropoff_then_pickup_is_a_flight_not_a_break()
    {
        var route = Build(
            Day(1, "基督城"),
            Day(2, null, airport: RouteAirport.Dropoff, airportPlace: "基督城"),
            Day(3, "皇后镇", airport: RouteAirport.Pickup, airportPlace: "皇后镇"));

        Assert.True(route.Days[2].ConnectedFromPrevious);
        Assert.Empty(route.Days[2].Issues);
        Assert.Equal(0, route.BreakCount);
    }

    [Fact]
    public void Unstated_dropoff_airport_is_the_one_nearer_the_previous_stay()
    {
        // 前一晚住但尼丁，当天顺路去了基督城一带：没写机场仍按离但尼丁近的那个（皇后镇）画，并提醒。
        var route = Build(Day(1, "但尼丁"), Day(2, null, stops: ["奥马鲁", "基督城"], airport: RouteAirport.Dropoff));

        Assert.Equal("送机没写是哪个机场，按离得近的皇后镇画", Assert.Single(route.Days[1].Issues).Text);
        Assert.Equal("皇后镇", route.Days[1].Stops[^1].Name);
    }

    [Fact]
    public void Milford_answered_by_its_standard_name_is_drawn()
    {
        var route = Build(Day(1, "蒂阿瑙", stops: ["米尔福德峡湾", "蒂阿瑙"]));

        Assert.Equal("米尔福德峡湾 → 蒂阿瑙", Names(route.Days[0]));
        Assert.Empty(route.Days[0].Unlocated);
        Assert.All(Book.Catalog(), item => Assert.NotNull(Book.ByName(item.Name)));
    }

    [Fact]
    public void Pickup_mid_trip_goes_through_the_airport()
    {
        var route = Build(Day(1, "瓦纳卡"), Day(2, "皇后镇", airport: RouteAirport.Pickup, airportPlace: "皇后镇", stops: ["箭镇"]));

        Assert.True(route.Days[1].ConnectedFromPrevious);
        Assert.Equal("瓦纳卡 → 皇后镇 → 箭镇 → 皇后镇", Names(route.Days[1]));
        Assert.Empty(route.Days[1].Issues);
    }

    [Fact]
    public void Stay_problems_break_the_line()
    {
        var route = Build(
            Day(1, "特卡波"),
            Day(2, null, stayText: "冠冕山庄"),
            Day(3, "皇后镇"),
            Day(4, null),
            Day(5, "某某湖"),
            Day(6, "普卡基湖"),
            Day(7, null));

        Assert.Equal("住宿「冠冕山庄」看不出在哪个城镇", Assert.Single(route.Days[1].Issues).Text);
        Assert.False(route.Days[2].ConnectedFromPrevious);
        Assert.Empty(route.Days[2].Issues);
        Assert.Equal("没写住宿城镇", Assert.Single(route.Days[3].Issues).Text);
        Assert.Equal("住宿「某某湖」不在地点名单里", Assert.Single(route.Days[4].Issues).Text);
        Assert.Equal(["某某湖"], route.Days[4].Unlocated);
        Assert.Equal("普卡基湖还没有定位", Assert.Single(route.Days[5].Issues).Text);

        // 最后一天不写住宿是行程结束；第 3、5、6、7 天各接不上前一天。
        Assert.Empty(route.Days[6].Issues);
        Assert.Equal(4, route.BreakCount);
    }

    [Fact]
    public void A_broken_stay_on_the_last_day_still_counts()
    {
        var route = Build(Day(1, "基督城"), Day(2, null, stayText: "某某酒店"));

        Assert.True(route.Days[1].StayBroken);
        Assert.Equal(1, route.BreakCount);
    }

    [Fact]
    public void Unknown_names_are_listed_not_drawn()
    {
        var route = Build(Day(1, "皇后镇", stops: ["格林诺奇", "天堂谷"], unknown: ["魔戒取景地"]));

        Assert.Equal("格林诺奇 → 皇后镇", Names(route.Days[0]));
        Assert.Equal(["天堂谷", "魔戒取景地"], route.Days[0].Unlocated);
        Assert.Empty(route.Days[0].Issues);
    }

    [Fact]
    public void Weather_and_activities_follow_the_day()
    {
        var route = Build(Day(1, "皇后镇"), Day(2, "皇后镇"), Day(3, "皇后镇"), Day(4, "皇后镇"));

        Assert.Equal("降雨6mm", Assert.Single(route.Days[3].Stops).Weather);
        Assert.Null(route.Days[2].Stops[0].Weather);
        Assert.Equal(["早餐", "天空缆车", "喝咖啡"], route.Days[1].Activities.Select(item => item.Content));
        Assert.Equal(0, route.BreakCount);
    }

    [Fact]
    public void Pool_view_keeps_the_whole_order_context()
    {
        // 第 2 天派出去了，抢单池只看第 1、3 天：第 3 天接的是第 2 晚的住宿，不算断开。
        var gap = RouteBuilder.Only(Build(Day(1, "基督城"), Day(2, "特卡波"), Day(3, "皇后镇", start: "特卡波")), new HashSet<DateOnly> { Start, Start.AddDays(2) });
        Assert.Equal([1, 3], gap.Days.Select(day => day.Number));
        Assert.True(gap.Days[1].ConnectedFromPrevious);
        Assert.Equal(0, gap.BreakCount);

        // 只放出前两天：第 2 天没写住宿不是整趟的最后一天，照样算断开。
        var prefix = RouteBuilder.Only(Build(Day(1, "基督城"), Day(2, null), Day(3, "皇后镇"), Day(4, null)), new HashSet<DateOnly> { Start, Start.AddDays(1) });
        Assert.Equal("没写住宿城镇", Assert.Single(prefix.Days[1].Issues).Text);
        Assert.Equal(1, prefix.BreakCount);

        // 看得到第 2、4 天：第 2 晚住宿接不上，第 3 天看不到，这一处照样算。
        var gaps = RouteBuilder.Only(
            Build(Day(1, "基督城"), Day(2, null, stayText: "某酒店"), Day(3, "皇后镇"), Day(4, "皇后镇"), Day(5, null)),
            new HashSet<DateOnly> { Start.AddDays(1), Start.AddDays(3) });
        Assert.Equal(1, gaps.BreakCount);
    }

    [Fact]
    public void Copies_of_weather_places_use_the_fixed_location()
    {
        Assert.Equal(-45.0975, Book.ByName("奥马鲁")!.Latitude!.Value, 4);
        Assert.Equal("库克山", Book.ByName("Mount Cook")!.Name);
        Assert.Contains(Book.Catalog(), item => item.Name == "蒂阿瑙" && item.Aliases.Contains("Te Anau"));
        Assert.Null(RoutePlaceBook.BuiltIn(new Destination { Id = Guid.NewGuid(), NameZh = "格林诺奇" }));
    }
}

/// <summary>读 AI 返回的路线：日期要和订单一一对上；订单内容不变，哈希不变。</summary>
public class RouteRecognizerTests
{
    private static readonly List<RouteSourceDay> Days =
    [
        new(new DateOnly(2026, 12, 5), "基督城接机", "基督城", []),
        new(new DateOnly(2026, 12, 6), "基督城 → 特卡波", "特卡波", [new RouteSourceActivity("观星", new DateTime(2026, 12, 6, 21, 0, 0), ["特卡波"])]),
    ];

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    [Fact]
    public void Parses_each_day_and_drops_values_outside_the_rules()
    {
        var route = OrderRouteRecognizer.Parse(Json("""
            {"days":[
              {"date":"2026-12-06","start":"基督城","stops":["特卡波"," "],"stay":"特卡波","stayText":null,"airport":null,"airportPlace":null,"unknown":[]},
              {"date":"2026-12-05","start":null,"stops":[],"stay":"基督城","stayText":null,"airport":"pickup","airportPlace":"奥克兰","unknown":["某景点"]}
            ]}
            """), Days);

        Assert.Equal([new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 6)], route.Days.Select(day => day.ServiceDate));
        Assert.Equal(RouteAirport.Pickup, route.Days[0].Airport);
        Assert.Null(route.Days[0].AirportPlace);
        Assert.Equal(["某景点"], route.Days[0].Unknown);
        Assert.Equal(["特卡波"], route.Days[1].Stops);
    }

    [Theory]
    [InlineData("""{"days":[{"date":"2026-12-05"}]}""")]
    [InlineData("""{"days":[{"date":"2026-12-05"},{"date":"2026-12-07"}]}""")]
    [InlineData("""{"days":[{"date":"2026-12-05"},{"date":"2026-12-05"}]}""")]
    [InlineData("""{"route":[]}""")]
    public void Days_must_match_the_order(string reply)
    {
        Assert.Throws<DraftModelException>(() => OrderRouteRecognizer.Parse(Json(reply), Days));
    }

    [Fact]
    public void Hash_changes_only_with_the_order_content()
    {
        var (json, hash) = OrderRouteRecognizer.Source(Days);
        Assert.Contains("基督城 → 特卡波", json);
        Assert.Equal(hash, OrderRouteRecognizer.Source([Days[1], Days[0]]).Hash);
        Assert.NotEqual(hash, OrderRouteRecognizer.Source([Days[0], Days[1] with { EndLocation = "皇后镇" }]).Hash);
    }
}

/// <summary>
/// 路线图接口：看得到这张单的人能看；调度员和派到的司导能叫 AI 识别；
/// 抢单池里的司导只看还没派的日期、不能识别。目的地定位只有公司账户能改。
/// </summary>
public class RouteApiTests : IClassFixture<RecognitionFactory>
{
    private readonly RecognitionFactory _factory;

    public RouteApiTests(RecognitionFactory factory)
    {
        _factory = factory;
    }

    private static async Task<string> Detail(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString()!;

    private static string Reply(DateOnly start) => JsonSerializer.Serialize(new
    {
        days = new object[]
        {
            new { date = start.ToString("yyyy-MM-dd"), start = (string?)null, stops = Array.Empty<string>(), stay = "基督城", stayText = (string?)null, airport = "pickup", airportPlace = "基督城", unknown = Array.Empty<string>() },
            new { date = start.AddDays(1).ToString("yyyy-MM-dd"), start = "基督城", stops = new[] { "特卡波" }, stay = "特卡波", stayText = (string?)null, airport = (string?)null, airportPlace = (string?)null, unknown = Array.Empty<string>() },
            new { date = start.AddDays(2).ToString("yyyy-MM-dd"), start = (string?)null, stops = new[] { "皇后镇" }, stay = "皇后镇", stayText = (string?)null, airport = (string?)null, airportPlace = (string?)null, unknown = Array.Empty<string>() },
        }
    });

    [Fact]
    public async Task Recognize_once_draw_from_the_result_and_mark_changes()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var company = _factory.CreateClient();
        var companyUser = await TestAuth.RegisterAsync(company, $"rco_{suffix}", "路线公司", "company", $"路线公司{suffix}");
        var dispatcher = _factory.CreateClient();
        var dispatcherUser = await TestAuth.RegisterAsync(dispatcher, $"rdi_{suffix}", "路线调度", "driver");
        await TestAuth.PromoteDispatcherAsync(_factory.Services, dispatcherUser.Id, companyUser.CompanyId!.Value);
        var assigned = _factory.CreateClient();
        var assignedUser = await TestAuth.RegisterAsync(assigned, $"rdr_{suffix}", "路线司导", "driver");
        var pool = _factory.CreateClient();
        await TestAuth.RegisterAsync(pool, $"rpo_{suffix}", "抢单司导", "driver");

        var start = new DateOnly(2039, 3, 1).AddDays(Random.Shared.Next(0, 300));
        var order = await (await dispatcher.PostAsJsonAsync("/api/orders", new OrderWriteDto
        {
            StartDate = start,
            GuestCount = 2,
            CompanyId = companyUser.CompanyId
        })).Content.ReadFromJsonAsync<OrderReadDto>();
        string[] stays = ["基督城", "特卡波", "皇后镇"];
        for (var i = 0; i < stays.Length; i++)
        {
            (await dispatcher.PostAsJsonAsync($"/api/orders/{order!.Id}/days", new ItineraryDayWriteDto
            {
                ServiceDate = start.AddDays(i),
                Description = i == 1 ? "基督城 → 特卡波" : null,
                EndLocation = stays[i],
                DriverId = i == 0 ? assignedUser.DriverId : null
            })).EnsureSuccessStatusCode();
        }

        var url = $"/api/orders/{order!.Id}/route";

        // 调度自留时，和这张单无关的司导看不到。
        Assert.Equal(HttpStatusCode.NotFound, (await pool.GetAsync(url)).StatusCode);

        // 还没识别：调度员能识别；公司账户能看不能识别。
        var missing = await dispatcher.GetFromJsonAsync<OrderRouteDto>(url);
        Assert.Equal(RouteStatuses.Missing, missing!.Status);
        Assert.True(missing.CanRecognize);
        Assert.Empty(missing.Days);
        Assert.False((await company.GetFromJsonAsync<OrderRouteDto>(url))!.CanRecognize);
        Assert.Equal(HttpStatusCode.Forbidden, (await company.PostAsync($"{url}/recognize", null)).StatusCode);

        // AI 没配置：明说失败，不画。
        _factory.Model.Enabled = false;
        try
        {
            var off = await dispatcher.PostAsync($"{url}/recognize", null);
            Assert.Equal(HttpStatusCode.BadRequest, off.StatusCode);
            Assert.Contains("还没有配置 AI", await Detail(off));
        }
        finally
        {
            _factory.Model.Enabled = true;
        }

        // 派到的司导识别一次；AI 收到的是订单详情和地点名单。
        _factory.Model.Reply = Reply(start);
        var calls = _factory.Model.Calls;
        var recognized = await (await assigned.PostAsync($"{url}/recognize", null)).Content.ReadFromJsonAsync<OrderRouteDto>();
        Assert.Equal(calls + 1, _factory.Model.Calls);
        Assert.Contains("基督城 → 特卡波", Assert.IsType<DraftPart.Text>(Assert.Single(_factory.Model.LastParts)).Value);
        Assert.Equal(RouteStatuses.Current, recognized!.Status);
        Assert.Equal([1, 2, 3], recognized.Days.Select(day => day.Number));
        Assert.Equal(0, recognized.BreakCount);
        Assert.Equal("特卡波 → 皇后镇", string.Join(" → ", recognized.Days[2].Stops.Select(stop => stop.Name)));

        // 「更新地图」每点一次识别一次（识别错了可以重来）。
        (await dispatcher.PostAsync($"{url}/recognize", null)).EnsureSuccessStatusCode();
        Assert.Equal(calls + 2, _factory.Model.Calls);

        // 改了订单：不自动重新识别，还是上次的图，标明改过。
        var read = await dispatcher.GetFromJsonAsync<OrderReadDto>($"/api/orders/{order.Id}");
        var third = read!.Days.Single(day => day.ServiceDate == start.AddDays(2));
        (await dispatcher.PutAsJsonAsync($"/api/orders/{order.Id}/days/{third.Id}", new ItineraryDayWriteDto
        {
            ServiceDate = third.ServiceDate,
            EndLocation = "瓦纳卡"
        })).EnsureSuccessStatusCode();
        var stale = await dispatcher.GetFromJsonAsync<OrderRouteDto>(url);
        Assert.Equal(RouteStatuses.Stale, stale!.Status);
        Assert.Equal("皇后镇", stale.Days[2].Stops[^1].Name);

        // 放出后，抢单池只看还没派的第 2、3 天，不能识别。
        (await dispatcher.PutAsJsonAsync($"/api/orders/{order.Id}/share-level", new ShareLevelWriteDto { ShareLevel = 2 })).EnsureSuccessStatusCode();
        var open = await pool.GetFromJsonAsync<OrderRouteDto>(url);
        Assert.Equal([2, 3], open!.Days.Select(day => day.Number));
        Assert.Equal(["基督城", "特卡波"], open.Days[0].Stops.Select(stop => stop.Name));
        Assert.False(open.CanRecognize);
        Assert.Equal(HttpStatusCode.Forbidden, (await pool.PostAsync($"{url}/recognize", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await dispatcher.GetAsync($"/api/orders/{Guid.NewGuid()}/route")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync(url)).StatusCode);
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static RouteDraftDto DraftRoute(string? stay, string? start = null, params string[] stops) =>
        new() { Stay = stay, Start = start, Stops = [.. stops] };

    private static async Task<Guid> ImportAsync(HttpClient client, OrderImportDto order)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(order, Web)), "order");
        var response = await client.PostAsync("/api/recognition/import", form);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<CreatedOrderDto>(Web))!.OrderId;
    }

    [Fact]
    public async Task Ai_order_draft_recognizes_the_route_and_import_saves_it()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var dispatcher = _factory.CreateClient();
        await TestAuth.RegisterAsync(dispatcher, $"rimp_{suffix}", "公司", "company", $"路线建单{suffix}");

        // AI 建单：每天顺便识别路线；同一天被拆成两项的不要路线。
        _factory.Model.Reply = """
            {
              "yearStated": true, "warnings": [],
              "days": [
                { "serviceDate": "2041-03-01", "include": true, "description": "基督城接机", "endLocation": "基督城", "activities": [],
                  "route": { "start": null, "stops": [], "stay": "基督城", "stayText": null, "airport": "pickup", "airportPlace": "基督城", "unknown": [] } },
                { "serviceDate": "2041-03-02", "include": true, "description": "基督城 → 特卡波", "endLocation": "特卡波", "activities": [],
                  "route": { "start": "基督城", "stops": ["特卡波"], "stay": "特卡波", "stayText": null, "airport": "bus", "airportPlace": "奥克兰", "unknown": [] } },
                { "serviceDate": "2041-03-03", "include": true, "description": "上午", "activities": [],
                  "route": { "start": null, "stops": [], "stay": null, "stayText": null, "airport": null, "airportPlace": null, "unknown": [] } },
                { "serviceDate": "2041-03-03", "include": true, "description": "下午", "activities": [] }
              ]
            }
            """;
        using (var form = new MultipartFormDataContent { { new StringContent("三天行程"), "text" } })
        {
            var response = await dispatcher.PostAsync("/api/recognition/order-draft", form);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            var draft = (await response.Content.ReadFromJsonAsync<OrderDraftDto>(Web))!;
            Assert.Contains("路线的地点名单", _factory.Model.LastSystem);
            Assert.Contains("Te Anau", _factory.Model.LastSystem);
            Assert.Equal("pickup", draft.Days[0].Route!.Airport);
            Assert.Equal(["特卡波"], draft.Days[1].Route!.Stops);
            Assert.Null(draft.Days[2].Route);
        }

        // 每天都带着路线导入：路线图直接照它画，不再调 AI。
        var calls = _factory.Model.Calls;
        var full = await ImportAsync(dispatcher, new OrderImportDto
        {
            GuestCount = 2,
            Days =
            [
                new OrderImportDayDto { ServiceDate = new DateOnly(2041, 3, 1), Description = "基督城接机", EndLocation = "基督城",
                    Route = new RouteDraftDto { Stay = "基督城", Airport = "pickup", AirportPlace = "基督城" } },
                new OrderImportDayDto { ServiceDate = new DateOnly(2041, 3, 2), Description = "基督城 → 特卡波", EndLocation = "特卡波",
                    Route = DraftRoute("特卡波", "基督城", "特卡波") },
            ]
        });
        var route = await dispatcher.GetFromJsonAsync<OrderRouteDto>($"/api/orders/{full}/route");
        Assert.Equal(RouteStatuses.Current, route!.Status);
        Assert.Equal(["基督城", "特卡波"], route.Days[1].Stops.Select(stop => stop.Name));
        Assert.Equal(calls, _factory.Model.Calls);

        // 核对时改过的那天不带路线：整张单不存，等人点「更新地图」。
        var edited = await ImportAsync(dispatcher, new OrderImportDto
        {
            GuestCount = 2,
            Days =
            [
                new OrderImportDayDto { ServiceDate = new DateOnly(2041, 4, 1), EndLocation = "基督城", Route = DraftRoute("基督城") },
                new OrderImportDayDto { ServiceDate = new DateOnly(2041, 4, 2), EndLocation = "瓦纳卡" },
            ]
        });
        Assert.Equal(RouteStatuses.Missing, (await dispatcher.GetFromJsonAsync<OrderRouteDto>($"/api/orders/{edited}/route"))!.Status);
    }

    [Fact]
    public async Task Itinerary_fill_saves_the_route_only_when_every_day_comes_from_the_detail()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var dispatcher = _factory.CreateClient();
        await TestAuth.RegisterAsync(dispatcher, $"rfil_{suffix}", "公司", "company", $"路线填单{suffix}");

        async Task<Guid> RoughAsync(DateOnly start, string? firstStay)
        {
            var order = await (await dispatcher.PostAsJsonAsync("/api/orders", new OrderWriteDto { StartDate = start, GuestCount = 2 }))
                .Content.ReadFromJsonAsync<OrderReadDto>();
            for (var i = 0; i < 2; i++)
            {
                (await dispatcher.PostAsJsonAsync($"/api/orders/{order!.Id}/days", new ItineraryDayWriteDto
                {
                    ServiceDate = start.AddDays(i),
                    EndLocation = i == 0 ? firstStay : null
                })).EnsureSuccessStatusCode();
            }

            return order!.Id;
        }

        async Task FillAsync(Guid orderId, OrderFillDto request)
        {
            using var form = new MultipartFormDataContent { { JsonContent.Create(request), "order" } };
            var response = await dispatcher.PostAsync($"/api/orders/{orderId}/itinerary-fill", form);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        var start = new DateOnly(2042, 5, 1).AddDays(Random.Shared.Next(0, 200));
        OrderFillDto Detail(string? firstStay) => new()
        {
            Days =
            [
                new OrderImportDayDto { ServiceDate = start, Description = "皇后镇接机", EndLocation = firstStay, Route = DraftRoute("皇后镇") },
                new OrderImportDayDto { ServiceDate = start.AddDays(1), Description = "格林诺奇一日游", EndLocation = "皇后镇", Route = DraftRoute("皇后镇") },
            ]
        };

        var clean = await RoughAsync(start, null);
        await FillAsync(clean, Detail("皇后镇"));
        Assert.Equal(RouteStatuses.Current, (await dispatcher.GetFromJsonAsync<OrderRouteDto>($"/api/orders/{clean}/route"))!.Status);

        // 细单第 1 天没写住宿，保留了粗单的「基督城」：AI 识别的路线对不上这张单，不存，原来的路线也删掉。
        var kept = await RoughAsync(start, "基督城");
        await FillAsync(kept, Detail("皇后镇"));
        Assert.Equal(RouteStatuses.Current, (await dispatcher.GetFromJsonAsync<OrderRouteDto>($"/api/orders/{kept}/route"))!.Status);
        await FillAsync(kept, Detail(null));
        Assert.Equal(RouteStatuses.Missing, (await dispatcher.GetFromJsonAsync<OrderRouteDto>($"/api/orders/{kept}/route"))!.Status);
    }

    [Fact]
    public async Task Wrong_ai_reply_is_an_error_and_nothing_is_saved()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var dispatcher = _factory.CreateClient();
        await TestAuth.RegisterAsync(dispatcher, $"rbad_{suffix}", "调度", "driver");
        var start = new DateOnly(2040, 1, 1).AddDays(Random.Shared.Next(0, 300));
        var order = await (await dispatcher.PostAsJsonAsync("/api/orders", new OrderWriteDto { StartDate = start, GuestCount = 2 }))
            .Content.ReadFromJsonAsync<OrderReadDto>();
        (await dispatcher.PostAsJsonAsync($"/api/orders/{order!.Id}/days", new ItineraryDayWriteDto { ServiceDate = start, EndLocation = "基督城" }))
            .EnsureSuccessStatusCode();

        _factory.Model.Reply = """{"days":[]}""";
        var bad = await dispatcher.PostAsync($"/api/orders/{order.Id}/route/recognize", null);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("AI 少识别了几天", await Detail(bad));
        Assert.Equal(RouteStatuses.Missing, (await dispatcher.GetFromJsonAsync<OrderRouteDto>($"/api/orders/{order.Id}/route"))!.Status);
    }

    [Fact]
    public async Task Only_company_accounts_locate_destinations_inside_new_zealand()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var company = _factory.CreateClient();
        await TestAuth.RegisterAsync(company, $"lco_{suffix}", "定位公司", "company", $"定位公司{suffix}");
        var driver = _factory.CreateClient();
        await TestAuth.RegisterAsync(driver, $"ldr_{suffix}", "定位司导", "driver");

        var created = await (await company.PostAsJsonAsync("/api/library/destinations", new DestinationWriteDto { NameZh = $"格林诺奇{suffix}" }))
            .Content.ReadFromJsonAsync<DestinationDto>();
        Assert.Null(created!.Latitude);
        Assert.False(created.LocationFixed);

        var url = $"/api/library/destinations/{created.Id}/location";
        Assert.Equal(HttpStatusCode.Forbidden,
            (await driver.PutAsJsonAsync(url, new DestinationLocationWriteDto { Latitude = -44.85, Longitude = 168.38 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await company.PutAsJsonAsync(url, new DestinationLocationWriteDto { Latitude = 51.5, Longitude = -0.1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await company.PutAsJsonAsync(url, new DestinationLocationWriteDto { Latitude = -44.85 })).StatusCode);

        var located = await (await company.PutAsJsonAsync(url, new DestinationLocationWriteDto { Latitude = -44.8512345, Longitude = 168.3812345 }))
            .Content.ReadFromJsonAsync<DestinationDto>();
        Assert.Equal(-44.85123, located!.Latitude);
        Assert.Equal(168.38123, located.Longitude);

        var cleared = await (await company.PutAsJsonAsync(url, new DestinationLocationWriteDto())).Content.ReadFromJsonAsync<DestinationDto>();
        Assert.Null(cleared!.Latitude);

        // 常用地点的坐标写在代码里，不能改。
        var preset = (await company.GetFromJsonAsync<List<DestinationDto>>("/api/library/destinations?q=皇后镇"))!.Single(item => item.Mark == "皇");
        Assert.True(preset.LocationFixed);
        Assert.Equal(-45.0312, preset.Latitude!.Value, 4);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await company.PutAsJsonAsync($"/api/library/destinations/{preset.Id}/location",
                new DestinationLocationWriteDto { Latitude = -45, Longitude = 168 })).StatusCode);
    }
}
