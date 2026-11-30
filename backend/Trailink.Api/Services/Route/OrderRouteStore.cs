using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Trailink.Api.Data;
using Trailink.Api.DTOs;
using Trailink.Api.Models;

namespace Trailink.Api.Services.Route;

/// <summary>
/// 存取订单的路线识别结果（<c>order_routes</c>）。路线来自两处：
/// <list type="bullet">
/// <item>AI 建单 / 填入行程明细时顺便识别的（<see cref="SaveDraftAsync"/>）；</item>
/// <item>有人点「更新地图」时单独识别的（<see cref="OrderRouteRecognizer"/>）。</item>
/// </list>
/// 存的时候记下订单内容的哈希，之后订单改过就看得出来。
/// </summary>
public class OrderRouteStore(TrailinkDbContext db, ILogger<OrderRouteStore> logger)
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>草稿里识别的路线存进去时记的模型名（建单当时的模型在草稿里，导入时不再传）。</summary>
    public const string DraftModel = "ai-order-draft";

    /// <summary>
    /// 交给 AI 的订单内容：每天的行程说明、住宿、活动（活动库里关联的目的地名一起给）。
    /// <paramref name="order"/> 要带上行程日和活动。
    /// </summary>
    public async Task<List<RouteSourceDay>> SourceAsync(Order order, CancellationToken cancellationToken)
    {
        var activityIds = order.Days.SelectMany(day => day.Activities).Select(activity => activity.LibraryActivityId).OfType<Guid>().Distinct().ToList();
        var links = (await db.LibraryActivityDestinations
                .AsNoTracking()
                .Where(link => activityIds.Contains(link.ActivityId))
                .Select(link => new { link.ActivityId, link.Destination.NameZh, link.Destination.NameEn })
                .ToListAsync(cancellationToken))
            .ToLookup(link => link.ActivityId, link => ActivityLibrary.DisplayName(link.NameZh, link.NameEn));

        return order.Days.OrderBy(day => day.ServiceDate).Select(day => new RouteSourceDay(
            day.ServiceDate,
            day.Description,
            day.EndLocation,
            day.Activities
                .OrderBy(activity => activity.SortOrder)
                .ThenBy(activity => activity.Id)
                .Select(activity => new RouteSourceActivity(
                    activity.Content,
                    activity.BookingTime ?? activity.CheckinTime,
                    activity.LibraryActivityId is Guid id ? links[id].Where(name => name.Length > 0).OrderBy(name => name).ToList() : []))
                .ToList())).ToList();
    }

    public Task<OrderRouteRecognition?> FindAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.OrderRouteRecognitions.AsNoTracking().FirstOrDefaultAsync(item => item.OrderId == orderId, cancellationToken);

    /// <summary>存下（覆盖）一张单的识别结果。两个人同时第一次存时，后存的那次用先存下的。</summary>
    public async Task<OrderRouteRecognition> SaveAsync(
        Guid orderId,
        string hash,
        RecognizedRoute route,
        string model,
        int inputTokens,
        int outputTokens,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var saved = await db.OrderRouteRecognitions.FirstOrDefaultAsync(item => item.OrderId == orderId, cancellationToken);
        var isNew = saved is null;
        saved ??= db.OrderRouteRecognitions.Add(new OrderRouteRecognition { OrderId = orderId }).Entity;
        saved.SourceHash = hash;
        saved.Result = JsonSerializer.Serialize(route, JsonOptions);
        saved.Model = model.Length > 60 ? model[..60] : model;
        saved.InputTokens = inputTokens;
        saved.OutputTokens = outputTokens;
        saved.RecognizedAt = DateTimeOffset.UtcNow;
        saved.RecognizedByUserId = userId;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return saved;
        }
        catch (DbUpdateException) when (isNew)
        {
            db.Entry(saved).State = EntityState.Detached;
            return await db.OrderRouteRecognitions.AsNoTracking().FirstAsync(item => item.OrderId == orderId, cancellationToken);
        }
    }

    /// <summary>
    /// 建单 / 填入行程明细之后存路线：<paramref name="saveDraft"/> 为 true 时存草稿里的路线，存不了（有一天没带路线）
    /// 或不该存时，删掉这张单原来的识别结果（日期、内容都变了，旧图对不上），路线图显示「还没识别」。
    /// 订单已经存好了，这一步出错只记日志、不让建单失败（不然重试会建出两张单），路线图同样显示「还没识别」。
    /// </summary>
    public async Task AfterOrderWrittenAsync(
        Guid orderId,
        IReadOnlyList<(DateOnly Date, RouteDraftDto? Route)> days,
        bool saveDraft,
        Guid userId,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!saveDraft || !await SaveDraftAsync(orderId, days, userId, cancellationToken))
            {
                await db.OrderRouteRecognitions.Where(item => item.OrderId == orderId).ExecuteDeleteAsync(cancellationToken);
            }
        }
        catch (Exception error) when (error is DbUpdateException or InvalidOperationException or JsonException)
        {
            logger.LogError(error, "订单 {OrderId} 建好了，但路线没存下；路线图要有人点「识别路线」", orderId);
        }
    }

    /// <summary>
    /// 存下 AI 建单 / 填入行程明细时顺便识别的路线。订单现在的每一天都要有路线才存（核对时改过的天不带路线），
    /// 否则不存，这张单的路线图等人点「更新地图」再识别。存了返回 true。
    /// </summary>
    public async Task<bool> SaveDraftAsync(
        Guid orderId,
        IReadOnlyList<(DateOnly Date, RouteDraftDto? Route)> days,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (days.Count == 0 || days.Any(day => day.Route is null))
        {
            return false;
        }

        var order = await db.Orders
            .AsNoTracking()
            .AsSplitQuery()
            .Include(item => item.Days).ThenInclude(day => day.Activities)
            .FirstAsync(item => item.Id == orderId, cancellationToken);
        var dates = order.Days.Select(day => day.ServiceDate).ToHashSet();
        if (!dates.SetEquals(days.Select(day => day.Date)) || days.Select(day => day.Date).Distinct().Count() != days.Count)
        {
            return false;
        }

        var route = new RecognizedRoute
        {
            Days = days.OrderBy(day => day.Date).Select(day => RecognizedRouteDay.From(day.Date, day.Route!)).ToList()
        };
        var (_, hash) = OrderRouteRecognizer.Source(await SourceAsync(order, cancellationToken));
        await SaveAsync(orderId, hash, route, DraftModel, 0, 0, userId, cancellationToken);
        return true;
    }
}
