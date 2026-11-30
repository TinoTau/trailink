using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Trailink.Api.DTOs;
using Trailink.Api.Models;
using Trailink.Api.Services.Recognition;

namespace Trailink.Api.Services.Route;

/// <summary>交给 AI 的一天：订单详情里的行程说明、住宿、活动（活动库里关联的目的地名一起给）。</summary>
public sealed record RouteSourceDay(
    DateOnly ServiceDate,
    string? Description,
    string? EndLocation,
    IReadOnlyList<RouteSourceActivity> Activities);

public sealed record RouteSourceActivity(string Content, DateTime? Time, IReadOnlyList<string> Destinations);

/// <summary>
/// 用 AI 读订单详情，识别每天的路线（出发地、途经地、住宿城镇、接送机机场）。
/// 地名只能用 <see cref="RoutePlaceBook"/> 的标准名称；AI 只照订单原样识别，不纠正、不补全，断开 / 要确认由 <see cref="RouteBuilder"/> 判断。
/// </summary>
public class OrderRouteRecognizer(IDraftModel model)
{
    private const string ToolName = "record_route";

    /// <summary>识别路线的规则，单独识别和 AI 建单（<see cref="OrderDraftRecognizer"/>）共用。</summary>
    public const string Rules = """
        - 地点只能用「地点名单」里的标准名称（name）。文字里的别名、英文名要换成标准名称。名单里没有的地点原样放进 unknown。
        - 照订单原样识别：不要纠正订单里的错误，不要补全没写的内容，不要按常识推测。例如第 6 天写「基督城 → 奥马鲁」而前一晚住在皇后镇，start 照样填基督城。
        - start：当天明确写了从哪里出发（如「A → B」「A 出发」）才填 A，否则填 null。接机、送机的机场不算 start。
        - stops：当天按先后经过的地点（行程说明和活动里提到的），不含 start 和接送机的机场；可以含当晚住宿城镇。没有就给空数组。
        - stay：当晚住宿所在的城镇。住宿文字里直接写了城镇名或地名才填；只有酒店名、看不出城镇时 stay 填 null，把住宿原文填进 stayText。没写住宿两者都填 null。不要凭酒店名猜城镇。
        - airport：当天有送机（坐飞机离开）填 dropoff，有接机填 pickup，都没有填 null。送机那天不需要住宿。
        - airportPlace：接送机的机场只会是基督城或皇后镇。订单写明了哪个机场或城市才填，否则填 null。
        """;

    private const string SystemPrompt = """
        你是新西兰包车行程的路线识别助手。读订单每天的行程说明、住宿、活动，识别每天的路线，用来在地图上画线。
        规则：
        """ + Rules + """
        - 每个日期都要返回一项，date 照给定的写。
        """;

    /// <summary>交给 AI 的地点名单（JSON）：标准名称和其他写法。</summary>
    public static string PlaceList(RoutePlaceBook book) => JsonSerializer.Serialize(
        book.Catalog().Select(item => new { name = item.Name, aliases = item.Aliases }),
        new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public bool Enabled => model.Enabled;

    /// <summary>交给 AI 的订单内容（JSON）和它的 SHA-256。订单内容没变，哈希就不变。</summary>
    public static (string Json, string Hash) Source(IReadOnlyList<RouteSourceDay> days)
    {
        var json = JsonSerializer.Serialize(days.OrderBy(day => day.ServiceDate).Select(day => new
        {
            date = day.ServiceDate.ToString("yyyy-MM-dd"),
            description = day.Description?.Trim(),
            stay = day.EndLocation?.Trim(),
            activities = day.Activities.Select(activity => new
            {
                content = activity.Content.Trim(),
                time = activity.Time?.ToString("HH:mm"),
                destinations = activity.Destinations
            })
        }), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        return (json, hash);
    }

    public sealed record Result(RecognizedRoute Route, string Model, int InputTokens, int OutputTokens);

    /// <exception cref="DraftModelException">AI 没配置、调用失败或返回的内容不对。</exception>
    public async Task<Result> RecognizeAsync(
        IReadOnlyList<RouteSourceDay> days,
        RoutePlaceBook book,
        CancellationToken cancellationToken)
    {
        if (!model.Enabled)
        {
            throw new DraftModelException("还没有配置 AI 识图的密钥，识别不了路线。");
        }

        if (days.Count == 0)
        {
            throw new DraftModelException("这张单还没有行程日，画不了路线。");
        }

        var (json, _) = Source(days);
        var places = PlaceList(book);
        var reply = await model.RunAsync(
            SystemPrompt,
            [new DraftPart.Text($"地点名单：\n{places}\n\n订单每天的内容：\n{json}")],
            ToolName,
            "记录每天识别出的路线。",
            Schema(),
            cancellationToken);
        return new Result(Parse(reply.Input, days), reply.Model, reply.InputTokens, reply.OutputTokens);
    }

    /// <summary>读 AI 返回的结果：每个日期一项，缺的日期、多出的日期都算识别失败。</summary>
    public static RecognizedRoute Parse(JsonElement input, IReadOnlyList<RouteSourceDay> days)
    {
        var expected = days.Select(day => day.ServiceDate).ToHashSet();
        var route = new RecognizedRoute();
        if (!input.TryGetProperty("days", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            throw new DraftModelException("AI 返回的路线格式不对，请重试。");
        }

        foreach (var item in items.EnumerateArray())
        {
            if (!DateOnly.TryParse(Text(item, "date"), out var date) || !expected.Contains(date) ||
                route.Days.Any(day => day.ServiceDate == date))
            {
                throw new DraftModelException("AI 返回的路线日期和订单对不上，请重试。");
            }

            route.Days.Add(RecognizedRouteDay.From(date, ParseDay(item)));
        }

        if (route.Days.Count != expected.Count)
        {
            throw new DraftModelException("AI 少识别了几天，请重试。");
        }

        route.Days.Sort((a, b) => a.ServiceDate.CompareTo(b.ServiceDate));
        return route;
    }

    /// <summary>读 AI 给的一天路线（单独识别和建单草稿共用同一套字段）。</summary>
    public static RouteDraftDto ParseDay(JsonElement item) => new()
    {
        Start = Text(item, "start"),
        Stops = List(item, "stops"),
        Stay = Text(item, "stay"),
        StayText = Text(item, "stayText"),
        Airport = Text(item, "airport"),
        AirportPlace = Text(item, "airportPlace"),
        Unknown = List(item, "unknown"),
    };

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;

    private static List<string> List(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
                .Where(entry => entry.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(entry.GetString()))
                .Select(entry => entry.GetString()!.Trim())
                .ToList()
            : [];

    /// <summary>一天路线的字段（不含日期），单独识别和 AI 建单共用。</summary>
    public static JsonObject DayProperties()
    {
        JsonObject Nullable(string description) => new() { ["type"] = new JsonArray("string", "null"), ["description"] = description };
        JsonObject Names(string description) => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = description };
        return new JsonObject
        {
            ["start"] = Nullable("当天写明的出发地（标准名称），没写为 null"),
            ["stops"] = Names("按先后经过的地点（标准名称），不含 start 和机场"),
            ["stay"] = Nullable("当晚住宿所在城镇（标准名称），看不出或没写为 null"),
            ["stayText"] = Nullable("写了住宿但看不出城镇时的住宿原文，否则 null"),
            ["airport"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["enum"] = new JsonArray(RouteAirport.Pickup, RouteAirport.Dropoff, null) },
            ["airportPlace"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["enum"] = new JsonArray("基督城", "皇后镇", null) },
            ["unknown"] = Names("提到了但地点名单里没有的地点，原样写"),
        };
    }

    public static JsonArray DayRequired() => new("start", "stops", "stay", "stayText", "airport", "airportPlace", "unknown");

    private static JsonObject Schema()
    {
        var properties = DayProperties();
        properties.Insert(0, "date", new JsonObject { ["type"] = "string", ["description"] = "yyyy-MM-dd，照给定的日期" });
        var required = DayRequired();
        required.Insert(0, "date");
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["days"] = new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = properties,
                        ["required"] = required,
                    },
                },
            },
            ["required"] = new JsonArray("days"),
        };
    }
}
