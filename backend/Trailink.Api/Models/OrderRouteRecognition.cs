namespace Trailink.Api.Models;

/// <summary>
/// 一张订单的路线识别结果（AI 读订单详情识别出每天的出发地、途经地、住宿城镇、接送机机场）。
/// 路线图照这个结果画；订单详情改过以后 <see cref="SourceHash"/> 对不上，路线图标出「订单改过」，有人点「更新地图」才重新识别。
/// 每张单只留最新一次。
/// </summary>
public class OrderRouteRecognition
{
    public Guid OrderId { get; set; }

    /// <summary>交给 AI 的订单内容的 SHA-256（十六进制），用来判断订单改过没有。</summary>
    public string SourceHash { get; set; } = string.Empty;

    /// <summary>识别结果 JSON（<see cref="Services.Route.RecognizedRoute"/>）。</summary>
    public string Result { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public DateTimeOffset RecognizedAt { get; set; }
    public Guid? RecognizedByUserId { get; set; }

    public Order Order { get; set; } = null!;
}
