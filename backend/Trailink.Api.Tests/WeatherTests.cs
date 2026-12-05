using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Trailink.Api.DTOs;
using Trailink.Api.Services;
using Trailink.Api.Services.Weather;

namespace Trailink.Api.Tests;

public class WeatherTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public WeatherTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(0, 0, "晴")]
    [InlineData(1, 5, "少云")]
    [InlineData(2, 10, "多云")]
    [InlineData(3, 20, "阴")]
    [InlineData(45, 0, "雾")]
    [InlineData(61, 50, "降雨50%")]
    [InlineData(81, 70, "降雨70%")]
    [InlineData(53, null, "降雨")]
    [InlineData(73, 40, "降雪40%")]
    [InlineData(95, 80, "雷雨80%")]
    public void Describe_weather_code(int code, int? chance, string expected)
    {
        Assert.Equal(expected, WeatherText.Describe(code, chance));
    }

    [Fact]
    public void Places_match_by_name_or_mark_only()
    {
        Assert.Equal("特", Places.Find("特卡波")?.Mark);
        Assert.Equal("皇后镇", Places.Find(" 皇 ")?.Name);
        Assert.Null(Places.Find("库克山"));
        Assert.Null(Places.Find(null));
    }

    [Fact]
    public void Parse_reads_every_place_in_request_order()
    {
        var locations = ForecastPoints.All.Select((_, index) => new
        {
            daily = new
            {
                time = new[] { "2036-03-01", "2036-03-02" },
                weather_code = new int?[] { index == 2 ? 61 : 0, null },
                precipitation_probability_max = new int?[] { index == 2 ? 55 : 0, 10 }
            }
        });
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(locations));

        var days = OpenMeteoClient.Parse(json.RootElement);

        Assert.Equal(ForecastPoints.All.Count, days.Count);
        Assert.Equal("降雨55%", days[("特", new DateOnly(2036, 3, 1))]);
        Assert.Equal("晴", days[("基", new DateOnly(2036, 3, 1))]);
        Assert.False(days.ContainsKey(("基", new DateOnly(2036, 3, 2))));
    }

    private static List<WeatherText.Hour> Day(double rain = 0, double cloud = 0, double temperature = 10, double visibility = 20000, int hours = 24) =>
        Enumerable.Range(0, hours).Select(hour => new WeatherText.Hour(hour, rain / 24, cloud, temperature, visibility)).ToList();

    [Fact]
    public void Summarize_hourly_forecast()
    {
        Assert.Equal("晴", WeatherText.Summarize(Day(cloud: 10)));
        Assert.Equal("少云", WeatherText.Summarize(Day(cloud: 30)));
        Assert.Equal("多云", WeatherText.Summarize(Day(cloud: 60)));
        Assert.Equal("阴", WeatherText.Summarize(Day(cloud: 95)));
        Assert.Equal("雾", WeatherText.Summarize(Day(cloud: 95, visibility: 400)));
        Assert.Equal("降雨6mm", WeatherText.Summarize(Day(rain: 6.2, cloud: 95)));
        Assert.Equal("降雪3mm", WeatherText.Summarize(Day(rain: 2.5, temperature: -2)));
        Assert.Equal("少云", WeatherText.Summarize(Day(rain: 0.6, cloud: 30)));
        Assert.Null(WeatherText.Summarize(Day(cloud: 10, hours: 12)));
    }

    [Fact]
    public void MetService_parse_reads_time_by_point_tables_in_new_zealand_days()
    {
        // 新西兰 2036-03-01 0 点（夏令时 UTC+13）起 48 小时；第 3 个地点（特）第一天每小时 0.5 mm。
        var from = new DateTimeOffset(2036, 2, 29, 11, 0, 0, TimeSpan.Zero);
        var times = Enumerable.Range(0, 48).Select(hour => from.AddHours(hour).ToString("yyyy-MM-ddTHH:mm:ssZ")).ToList();
        var points = ForecastPoints.All.Count;
        object Variable(Func<int, int, double?> value) => new
        {
            dimensions = new[] { "time", "point" },
            data = times.SelectMany((_, time) => Enumerable.Range(0, points).Select(point => value(time, point))).ToList(),
            noData = times.SelectMany((_, time) => Enumerable.Range(0, points).Select(point => value(time, point) is null ? 1 : 0)).ToList()
        };
        var body = new Dictionary<string, object>
        {
            ["dimensions"] = new
            {
                point = new { data = ForecastPoints.All.Select(point => new { lon = point.Longitude, lat = point.Latitude }) },
                time = new { data = times }
            },
            ["variables"] = new Dictionary<string, object>
            {
                ["precipitation.rate"] = Variable((time, point) => point == 2 && time < 24 ? 0.5 : 0),
                ["cloud.cover"] = Variable((time, point) => point == 0 && time >= 24 ? null : 10),
                ["air.temperature.at-2m"] = Variable((_, _) => 288.15),
                ["air.visibility"] = Variable((_, _) => 20000)
            }
        };
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(body));

        var days = MetServiceClient.Parse(json.RootElement);

        Assert.Equal("降雨12mm", days[("特", new DateOnly(2036, 3, 1))]);
        Assert.Equal("晴", days[("特", new DateOnly(2036, 3, 2))]);
        Assert.Equal("晴", days[("基", new DateOnly(2036, 3, 1))]);
        Assert.False(days.ContainsKey(("基", new DateOnly(2036, 3, 2))));
        Assert.Equal(points * 2 - 1, days.Count);
    }

    [Fact]
    public void MetNorway_parse_spreads_six_hour_blocks_over_new_zealand_days()
    {
        // 新西兰 2036-03-01 15:00（UTC 02:00）起：今天剩下 9 个逐小时段，每小时 0.5 mm、带雷暴；
        // 之后每 6 小时一段，3 月 2 日整天每段 3 mm、0 °C（降雪），3 月 3 日只有 12 小时（预报末尾，不写）。
        var start = new DateTimeOffset(2036, 3, 1, 2, 0, 0, TimeSpan.Zero);
        (DateTimeOffset At, object Json) Entry(DateTimeOffset time, string period, string symbol, double rain, double temperature) => (time, new
        {
            time = time.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            data = new Dictionary<string, object>
            {
                ["instant"] = new { details = new { air_temperature = temperature, cloud_area_fraction = 90.0 } },
                [period] = new { summary = new { symbol_code = symbol }, details = new { precipitation_amount = rain } }
            }
        });
        var series = Enumerable.Range(0, 9).Select(hour => Entry(start.AddHours(hour), "next_1_hours", "rainandthunder", 0.5, 12))
            .Concat(Enumerable.Range(0, 6).Select(block => Entry(start.AddHours(9 + block * 6), "next_6_hours", "snow", 3, 0)))
            .Append(Entry(start.AddHours(9), "next_6_hours", "rain", 99, 12)) // 已被覆盖的时刻，跳过
            .OrderBy(entry => entry.At)
            .Select(entry => entry.Json)
            .ToList();
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(new { properties = new { timeseries = series } }));

        var days = MetNorwayClient.Parse(json.RootElement, new DateOnly(2036, 3, 1));

        Assert.Equal("雷雨5mm", days[new DateOnly(2036, 3, 1)]);
        Assert.Equal("降雪12mm", days[new DateOnly(2036, 3, 2)]);
        Assert.False(days.ContainsKey(new DateOnly(2036, 3, 3)));
    }

    [Fact]
    public void MetService_parse_refuses_a_partial_answer()
    {
        using var json = JsonDocument.Parse("""{"dimensions":{"point":{"data":[{"lon":1,"lat":2}]},"time":{"data":[]}},"variables":{}}""");
        Assert.Throws<InvalidDataException>(() => MetServiceClient.Parse(json.RootElement));
    }

    [Theory]
    [InlineData("特卡波", "库克山直升机", ForecastPoints.MountCook)]
    [InlineData("瓦", "库克山雪上飞机 + 冰川降落", ForecastPoints.MountCook)]
    [InlineData("奥马鲁", "库克山观光飞行", ForecastPoints.MountCook)]
    [InlineData("特卡波", "库克山胡克谷徒步", ForecastPoints.MountCook)]
    [InlineData("瓦纳卡", "库克", ForecastPoints.MountCook)]
    [InlineData("特卡波", "好牧羊人教堂", "特")]
    [InlineData("基督城", "库克山直升机", "基")]
    [InlineData("蒂阿瑙", "米尔福德峡湾游船", ForecastPoints.Milford)]
    [InlineData("皇", "神奇峡湾", ForecastPoints.Milford)]
    [InlineData("皇后镇", "天际缆车", "皇")]
    [InlineData("瓦纳卡", "米尔福德峡湾游船", "瓦")]
    [InlineData("奥", "", ForecastPoints.Oamaru)]
    [InlineData("库克山", "库克山直升机", ForecastPoints.MountCook)]
    [InlineData("Hermitage Hotel, Mt Cook Village", "", ForecastPoints.MountCook)]
    [InlineData("Tekapo Lodge", "", "特")]
    [InlineData("Tekapo Lodge", "库克山飞机", ForecastPoints.MountCook)]
    [InlineData("皇后镇希尔顿酒店", "米尔福德峡湾游船", ForecastPoints.Milford)]
    [InlineData("奥拉基", "", null)]
    [InlineData("湖景民宿", "库克山直升机", null)]
    public void Weather_point_follows_stay_and_activity(string stay, string activity, string? expected)
    {
        Assert.Equal(expected, WeatherRules.PointFor(stay, [activity]));
    }

    private static readonly Guid TwizelId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid FranzId = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid GoreId = Guid.Parse("00000000-0000-0000-0000-0000000000a3");

    /// <summary>补进去的城镇（特威泽尔、弗朗茨约瑟夫），加上几种不该进名单的目的地。</summary>
    private static WeatherPoints LoadedPoints()
    {
        var points = new WeatherPoints();
        points.Load(
        [
            new() { Id = TwizelId, NameZh = "特威泽尔", NameEn = "Twizel", Latitude = -44.2557m, Longitude = 170.0958m },
            new() { Id = FranzId, NameZh = "弗朗茨约瑟夫", NameEn = "Franz Josef", Latitude = -43.3878m, Longitude = 170.1837m },
            new() { Id = GoreId, NameZh = "戈尔", NameEn = "Gore", Latitude = -46.1014m, Longitude = 168.9423m },
            new() { Id = Guid.NewGuid(), NameZh = "特威泽尔", NameEn = "Twizel", Latitude = -44.26m, Longitude = 170.1m },
            new() { Id = Guid.NewGuid(), NameZh = "没定位的小镇", NameEn = "Nowhere" },
            new() { Id = Guid.NewGuid(), NameZh = "奥马鲁", Latitude = -45.1m, Longitude = 170.9m },
            new() { Id = Guid.NewGuid(), NameZh = "特卡波", Mark = "特", Latitude = -44m, Longitude = 170m },
        ]);
        return points;
    }

    [Theory]
    [InlineData("特威泽尔", "", "twizel")]
    [InlineData("MacKenzie Country Hotel, Twizel", "", "twizel")]
    [InlineData("特威泽尔湖景民宿", "库克山直升机", ForecastPoints.MountCook)]
    [InlineData("MacKenzie Country Hotel, Twizel", "库克山飞机", ForecastPoints.MountCook)]
    [InlineData("twizel", "胡克谷徒步", "twizel")]
    [InlineData("Franz Josef Glacier Hotel", "库克山观光飞行", "franz")]
    [InlineData("弗朗茨约瑟夫", "", "franz")]
    [InlineData("Nowhere Motel", "", null)]
    [InlineData("特卡波", "", "特")]
    [InlineData("Aoraki Court Motel, Twizel", "", "twizel")]
    [InlineData("Mt Cook View Motel, Twizel", "", "twizel")]
    [InlineData("Mt Cook View Motel, Twizel", "库克山飞机", ForecastPoints.MountCook)]
    [InlineData("123 Milford Rd, Te Anau", "", "蒂")]
    [InlineData("Gorge Road Lodge", "", null)]
    [InlineData("Gore Motor Inn", "", "gore")]
    [InlineData("戈尔汽车旅馆", "", "gore")]
    public void Custom_stay_uses_town_named_in_it(string stay, string activity, string? expected)
    {
        var key = expected switch
        {
            "twizel" => TwizelId.ToString(),
            "franz" => FranzId.ToString(),
            "gore" => GoreId.ToString(),
            _ => expected
        };
        Assert.Equal(key, WeatherRules.PointFor(stay, [activity], LoadedPoints()));
    }

    [Fact]
    public void Weather_points_add_located_destinations_only()
    {
        var points = LoadedPoints();
        // 特威泽尔、弗朗茨约瑟夫、戈尔；同名的第二个特威泽尔不再单独查。
        Assert.Equal(ForecastPoints.All.Count + 3, points.All.Count);
        Assert.Equal(0, points.Dropped);
        Assert.Equal(ForecastPoints.All.Select(point => point.Key), points.All.Take(ForecastPoints.All.Count).Select(point => point.Key));
        var twizel = points.All.Single(point => point.Key == TwizelId.ToString());
        Assert.Equal(("特威泽尔", -44.2557m, 170.0958m), (twizel.Name, twizel.Latitude, twizel.Longitude));

        // 名字最长的优先：同时提到特卡波和特威泽尔时按更长的名字。
        Assert.Equal(TwizelId.ToString(), points.Find("特卡波附近的特威泽尔民宿"));
        Assert.Null(WeatherPoints.BuiltInOnly.Find("特威泽尔"));

        var many = new WeatherPoints();
        many.Load(Enumerable.Range(0, WeatherPoints.MaxDestinations + 5).Select(index => new Trailink.Api.Models.Destination
        {
            Id = Guid.NewGuid(),
            NameZh = $"小镇{index:000}",
            Latitude = -44m,
            Longitude = 170m
        }));
        Assert.Equal(ForecastPoints.All.Count + WeatherPoints.MaxDestinations, many.All.Count);
        Assert.Equal(5, many.Dropped);
    }

    [Theory]
    [InlineData("特威泽尔民宿", "库克山飞机", ForecastPoints.MountCook)]
    [InlineData("MacKenzie Country Hotel, Twizel", "库克山直升机", ForecastPoints.MountCook)]
    [InlineData("马纳普里湖景", "神奇峡湾", ForecastPoints.Milford)]
    [InlineData("特威泽尔民宿", "", null)]
    public void Mount_cook_and_fiord_towns_work_before_they_are_located(string stay, string activity, string? expected)
    {
        Assert.Equal(expected, WeatherRules.PointFor(stay, [activity]));
        Assert.True(WeatherRules.MayHaveWeather(stay));
        Assert.False(WeatherRules.MayHaveWeather("湖景民宿"));
    }

    private sealed class FlakyHandler(Func<string, int, bool> fails) : HttpMessageHandler
    {
        private readonly Dictionary<string, int> _calls = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            _calls[url] = _calls.GetValueOrDefault(url) + 1;
            if (fails(url, _calls[url]))
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
            }

            var at = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:00:00Z");
            var body = "{\"properties\":{\"timeseries\":[{\"time\":\"" + at + "\",\"data\":{\"instant\":{\"details\":{\"cloud_area_fraction\":10,\"air_temperature\":15}},\"next_6_hours\":{\"summary\":{\"symbol_code\":\"clearsky_day\"},\"details\":{\"precipitation_amount\":0}}}}]}}";
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task Met_norway_skips_a_point_that_keeps_failing()
    {
        var points = ForecastPoints.All.Take(3).ToList();
        var settings = new WeatherOptions { BaseUrl = "http://met.test" };
        // 第二个地点（凯库拉）一直失败，第三个（特卡波）第一次失败、重试成功。
        var client = new MetNorwayClient(new HttpClient(new FlakyHandler((url, call) =>
            url.Contains("lat=-42.4008") || (url.Contains("lat=-44.0047") && call == 1))), settings);
        var days = await client.FetchAsync(points, CancellationToken.None);
        Assert.Contains(days.Keys, key => key.Point == "基");
        Assert.Contains(days.Keys, key => key.Point == "特");
        Assert.DoesNotContain(days.Keys, key => key.Point == "凯");
        Assert.Equal(["凯库拉"], client.LastSkipped);

        // 一半以上都失败：整批作废。
        var broken = new MetNorwayClient(new HttpClient(new FlakyHandler((url, _) => !url.Contains("lat=-43.5321"))), settings);
        await Assert.ThrowsAsync<HttpRequestException>(() => broken.FetchAsync(points, CancellationToken.None));
    }

    [Fact]
    public void Parse_refuses_a_partial_answer()
    {
        using var json = JsonDocument.Parse("""[{"daily":{"time":[],"weather_code":[],"precipitation_probability_max":[]}}]""");
        Assert.Throws<InvalidDataException>(() => OpenMeteoClient.Parse(json.RootElement));
    }

    [Fact]
    public void Next_refresh_is_at_seventeen_past_every_third_new_zealand_hour()
    {
        var now = new DateTimeOffset(2036, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var wait = WeatherRefresh.UntilNextSlot(now);
        var at = TimeZoneInfo.ConvertTime(now + wait, BusinessDate.Zone);

        Assert.InRange(wait, TimeSpan.Zero, TimeSpan.FromHours(3) + TimeSpan.FromMinutes(5));
        Assert.Equal(2, at.Hour % 3);
        Assert.InRange(at.Minute, 17, 22);
    }

    [Fact]
    public async Task Day_shows_weather_of_its_preset_place()
    {
        var date = new DateOnly(2036, 4, 2);
        var forecasts = _factory.Services.GetRequiredService<WeatherForecasts>();
        forecasts.Replace(new Dictionary<(string, DateOnly), string>
        {
            [("特", date)] = "降雨60%",
            [("特", date.AddDays(2))] = "晴",
            [(ForecastPoints.MountCook, date.AddDays(2))] = "降雪70%",
            [(ForecastPoints.Oamaru, date.AddDays(3))] = "多云",
        }, DateTimeOffset.UtcNow);

        var client = _factory.CreateClient();
        await TestAuth.SignInCompanyAsync(client);
        var order = await (await client.PostAsJsonAsync("/api/orders", new OrderWriteDto { StartDate = date, GuestCount = 1 }))
            .Content.ReadFromJsonAsync<OrderReadDto>();
        foreach (var (offset, place) in new[] { (0, "特卡波"), (1, "库克山"), (2, "特卡波"), (3, "奥马鲁") })
        {
            var created = await (await client.PostAsJsonAsync($"/api/orders/{order!.Id}/days", new ItineraryDayWriteDto
            {
                ServiceDate = date.AddDays(offset),
                EndLocation = place
            })).Content.ReadFromJsonAsync<ItineraryDayReadDto>();
            if (offset == 2)
            {
                (await client.PostAsJsonAsync($"/api/orders/{order.Id}/days/{created!.Id}/activities", new OrderActivityWriteDto
                {
                    Content = "库克山直升机"
                })).EnsureSuccessStatusCode();
            }
        }

        var read = await client.GetFromJsonAsync<OrderReadDto>($"/api/orders/{order!.Id}");
        Assert.Equal("降雨60%", read!.Days.Single(day => day.ServiceDate == date).Weather);
        Assert.Null(read.Days.Single(day => day.ServiceDate == date.AddDays(1)).Weather);
        Assert.Equal("降雪70%", read.Days.Single(day => day.ServiceDate == date.AddDays(2)).Weather);
        Assert.Equal("多云", read.Days.Single(day => day.ServiceDate == date.AddDays(3)).Weather);

        var listed = await client.GetFromJsonAsync<List<OrderReadDto>>("/api/orders");
        Assert.Equal("降雪70%", listed!.Single(item => item.Id == order.Id).Days.Single(day => day.ServiceDate == date.AddDays(2)).Weather);

        var places = await client.GetFromJsonAsync<List<PlaceDto>>("/api/places");
        var source = await client.GetFromJsonAsync<WeatherSourceDto>("/api/weather/source");
        Assert.Equal("MET Norway", source!.Name);
        Assert.Equal(Places.All.Select(place => place.Name), places!.Select(place => place.Name));
    }

    [Fact]
    public async Task Day_with_custom_stay_shows_weather_of_the_town_in_it()
    {
        var date = new DateOnly(2036, 5, 10);
        var twizel = Guid.NewGuid();
        var weatherPoints = _factory.Services.GetRequiredService<WeatherPoints>();
        weatherPoints.Load(
        [
            new() { Id = twizel, NameZh = "特威泽尔", NameEn = "Twizel", Latitude = -44.2557m, Longitude = 170.0958m }
        ]);
        try
        {
            await CheckCustomStayDaysAsync(date, twizel);
        }
        finally
        {
            weatherPoints.Load([]);
        }
    }

    private async Task CheckCustomStayDaysAsync(DateOnly date, Guid twizel)
    {
        _factory.Services.GetRequiredService<WeatherForecasts>().Replace(new Dictionary<(string, DateOnly), string>
        {
            [(twizel.ToString(), date)] = "晴",
            [(twizel.ToString(), date.AddDays(1))] = "降雨80%",
            [(ForecastPoints.MountCook, date.AddDays(1))] = "大风",
        }, DateTimeOffset.UtcNow);

        var client = _factory.CreateClient();
        await TestAuth.SignInCompanyAsync(client);
        var order = await (await client.PostAsJsonAsync("/api/orders", new OrderWriteDto { StartDate = date, GuestCount = 1 }))
            .Content.ReadFromJsonAsync<OrderReadDto>();
        foreach (var (offset, stay, activity) in new[]
                 {
                     (0, "MacKenzie Country Hotel, Twizel", null),
                     (1, "特威泽尔湖景民宿", "库克山飞机"),
                     (2, "湖景民宿", null),
                 })
        {
            var created = await (await client.PostAsJsonAsync($"/api/orders/{order!.Id}/days", new ItineraryDayWriteDto
            {
                ServiceDate = date.AddDays(offset),
                EndLocation = stay
            })).Content.ReadFromJsonAsync<ItineraryDayReadDto>();
            if (activity is not null)
            {
                (await client.PostAsJsonAsync($"/api/orders/{order.Id}/days/{created!.Id}/activities", new OrderActivityWriteDto
                {
                    Content = activity
                })).EnsureSuccessStatusCode();
            }
        }

        var read = await client.GetFromJsonAsync<OrderReadDto>($"/api/orders/{order!.Id}");
        Assert.Equal("晴", read!.Days.Single(day => day.ServiceDate == date).Weather);
        // 住特威泽尔、当天坐库克山飞机：看库克山机场，不看镇上。
        Assert.Equal("大风", read.Days.Single(day => day.ServiceDate == date.AddDays(1)).Weather);
        Assert.Null(read.Days.Single(day => day.ServiceDate == date.AddDays(2)).Weather);
    }
}
