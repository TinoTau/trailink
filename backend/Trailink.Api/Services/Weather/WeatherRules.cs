namespace Trailink.Api.Services.Weather;

/// <summary>
/// 一天该显示哪里的天气。日历格子只放得下一个天气，所以按当天最受天气影响的项目来选：
/// <list type="bullet">
/// <item>住在特卡波、瓦纳卡、奥马鲁、库克山，或住宿写的是特威泽尔、奥马拉马、费尔利，当天有库克山的项目：显示库克山机场的天气。</item>
/// <item>住在蒂阿瑙、皇后镇、米尔福德，或住宿写的是马纳普里，当天有峡湾项目：显示米尔福德峡湾的天气。</item>
/// <item>其他情况显示住宿地本身的天气。</item>
/// </list>
/// 住宿地：常用地点按全名或浮雕字；手动输入的文字里提到哪个城镇就算哪个（见 <see cref="WeatherPoints.Find"/>），
/// 城镇要是代码里的天气地点，或者活动库里定过位的目的地；都认不出就不显示天气。
/// 库克山、峡湾按名字列出附近的城镇，不按距离：弗朗茨约瑟夫、福克斯冰川离库克山机场也近，但在山的另一边，
/// 天气常常完全不同，那边的库克山观光飞行也从镇上起飞，显示镇上的天气。
/// </summary>
public static class WeatherRules
{
    private static readonly HashSet<string> MountCookStays = ["特", "瓦", ForecastPoints.Oamaru, ForecastPoints.MountCook];
    private static readonly HashSet<string> FiordStays = ["蒂", "皇", ForecastPoints.Milford];

    /// <summary>住宿文字里有这些名字，当天有库克山的项目时也看库克山机场。</summary>
    private static readonly string[] MountCookTowns = ["特威泽尔", "Twizel", "奥马拉马", "Omarama", "费尔利", "Fairlie"];

    /// <summary>住宿文字里有这些名字，当天有峡湾项目时也看米尔福德峡湾。</summary>
    private static readonly string[] FiordTowns = ["马纳普里", "Manapouri"];

    /// <param name="points">认城镇用的名单；不给就只认代码里的天气地点。</param>
    /// <returns>查询地点键（<see cref="ForecastPoints"/> 的键或目的地 Id）；不显示天气时为 null。</returns>
    public static string? PointFor(string? endLocation, IEnumerable<string> activities, WeatherPoints? points = null)
    {
        var stay = StayPoint(endLocation, points);
        var contents = activities.ToList();
        // 附近城镇按名字判断，城镇在活动库里没定位（认不出住宿地）也照样看库克山 / 峡湾。
        if (contents.Any(IsMountCookTrip) &&
            ((stay is not null && MountCookStays.Contains(stay)) || Mentions(endLocation, MountCookTowns)))
        {
            return ForecastPoints.MountCook;
        }

        if (contents.Any(IsFiordTrip) &&
            ((stay is not null && FiordStays.Contains(stay)) || Mentions(endLocation, FiordTowns)))
        {
            return ForecastPoints.Milford;
        }

        return stay;
    }

    /// <summary>这天有没有可能显示天气（认得住宿地，或住宿提到库克山、峡湾附近的城镇），没可能的不用再读活动。</summary>
    public static bool MayHaveWeather(string? endLocation, WeatherPoints? points = null) =>
        StayPoint(endLocation, points) is not null ||
        Mentions(endLocation, MountCookTowns) ||
        Mentions(endLocation, FiordTowns);

    /// <summary>
    /// 住宿地对应的查询地点：常用地点按全名或浮雕字；奥马鲁按手动输入的「奥」；
    /// 其他手动输入的文字按里面提到的城镇（中文名、英文名或别名）。
    /// </summary>
    public static string? StayPoint(string? endLocation, WeatherPoints? points = null)
    {
        if (Places.Find(endLocation) is { } place)
        {
            return place.Mark;
        }

        var text = endLocation?.Trim() ?? string.Empty;
        if (text == ForecastPoints.Oamaru)
        {
            return ForecastPoints.Oamaru;
        }

        return (points ?? WeatherPoints.BuiltInOnly).Find(text);
    }

    /// <summary>库克山项目：活动内容有「库克」，例如库克山直升机、库克山胡克谷徒步、库克山一日游。</summary>
    public static bool IsMountCookTrip(string content) => content.Contains("库克");

    /// <summary>峡湾项目：活动内容有「峡湾」。</summary>
    public static bool IsFiordTrip(string content) => content.Contains("峡湾");

    private static bool Mentions(string? text, IEnumerable<string> names) =>
        text is not null && names.Any(name => text.Contains(name, StringComparison.OrdinalIgnoreCase));
}
