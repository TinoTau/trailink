using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Trailink.Api.Data;
using Trailink.Api.DTOs;
using Trailink.Api.Models;
using Trailink.Api.Services.Recognition;
using Trailink.Api.Services.Weather;

namespace Trailink.Api.Services.Route;

/// <summary>
/// 订单路线图：照存下的 AI 识别结果画（<see cref="RouteBuilder"/>）。识别结果来自 AI 建单时顺便识别的，
/// 或有人点「更新地图」时按订单现在的内容重新识别的；订单改过不会自动重新识别，只标出来。
/// 谁能看：
/// <list type="bullet">
/// <item>整张单：这张单的调度员、建单人、所属公司的公司账户、调度台上有这张单的人、被派到其中任何一天的司导；</item>
/// <item>只看还没派的日期：这张单在他抢单池里的司导（和抢单页看到的一样）。</item>
/// </list>
/// 谁能叫 AI 识别：调度员（这张单的调度员、建单人、调度台上有这张单的人）和被派到的司导。
/// 其他人当作没有这张单。
/// </summary>
public class OrderRoutes(
    TrailinkDbContext db,
    OrderGrab grab,
    WeatherForecasts weather,
    OrderRouteRecognizer recognizer,
    OrderRouteStore store)
{
    /// <param name="Forbidden">这个人能看这张单，但不能叫 AI 识别。</param>
    public sealed record RecognizeResult(OrderRouteDto? Route, string? Error, bool Forbidden = false);

    /// <summary>读路线图：照上次的识别结果画，标明订单改过没有。看不到这张单返回 null。</summary>
    public async Task<OrderRouteDto?> GetAsync(Guid orderId, User user, CancellationToken cancellationToken)
    {
        var context = await LoadAsync(orderId, user, cancellationToken);
        return context is null ? null : Build(context);
    }

    /// <summary>
    /// 「更新地图」：叫 AI 按订单现在的内容重新识别并存下（每点一次识别一次）。
    /// 看不到这张单返回 null；没权限或识别失败返回原因，原来存的结果不动。
    /// </summary>
    public async Task<RecognizeResult?> RecognizeAsync(Guid orderId, User user, CancellationToken cancellationToken)
    {
        var context = await LoadAsync(orderId, user, cancellationToken);
        if (context is null)
        {
            return null;
        }

        if (!CanRecognize(context.Order, user))
        {
            return new RecognizeResult(null, "只有调度员和派到这张单的司导能识别路线。", Forbidden: true);
        }

        try
        {
            var result = await recognizer.RecognizeAsync(context.Source, context.Book, cancellationToken);
            var saved = await store.SaveAsync(
                context.Order.Id, context.Hash, result.Route, result.Model, result.InputTokens, result.OutputTokens, user.Id, cancellationToken);
            return new RecognizeResult(Build(context with { Saved = saved }), null);
        }
        catch (DraftModelException error)
        {
            return new RecognizeResult(null, error.Message);
        }
    }

    /// <param name="Visible">这个人能看的日期（整张单或抢单池里没派的）。</param>
    private sealed record RouteContext(
        Order Order,
        User User,
        HashSet<DateOnly> Visible,
        bool Whole,
        List<RouteSourceDay> Source,
        string Hash,
        RoutePlaceBook Book,
        OrderRouteRecognition? Saved);

    private async Task<RouteContext?> LoadAsync(Guid orderId, User user, CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .AsNoTracking()
            .AsSplitQuery()
            .Include(item => item.Days).ThenInclude(day => day.Activities)
            .FirstOrDefaultAsync(item => item.Id == orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var whole = SeesWholeOrder(order, user);
        var visible = whole ? order.Days.ToList() : await grab.PoolDaysAsync(user, order, cancellationToken);
        if (visible is null)
        {
            return null;
        }

        var source = await store.SourceAsync(order, cancellationToken);
        return new RouteContext(
            order,
            user,
            visible.Select(day => day.ServiceDate).ToHashSet(),
            whole,
            source,
            OrderRouteRecognizer.Source(source).Hash,
            RoutePlaceBook.Build(await db.Destinations.AsNoTracking().ToListAsync(cancellationToken)),
            await store.FindAsync(order.Id, cancellationToken));
    }

    /// <summary>照存下的识别结果画；地点坐标、天气、活动列表用现在的。</summary>
    private OrderRouteDto Build(RouteContext context)
    {
        var canRecognize = CanRecognize(context.Order, context.User);
        if (context.Saved is null)
        {
            return new OrderRouteDto
            {
                OrderId = context.Order.Id,
                Status = RouteStatuses.Missing,
                CanRecognize = canRecognize
            };
        }

        var recognized = JsonSerializer.Deserialize<RecognizedRoute>(context.Saved.Result, OrderRouteStore.JsonOptions)
            ?? throw new InvalidOperationException($"订单 {context.Order.Id} 的路线识别结果读不出来。");
        var activities = context.Source.ToDictionary(
            day => day.ServiceDate,
            day => (IReadOnlyList<RouteActivityInput>)day.Activities.Select(item => new RouteActivityInput(item.Content, item.Time)).ToList());
        var route = RouteBuilder.Build(context.Order.Id, recognized, activities, context.Book, weather.For);
        route.Status = context.Saved.SourceHash == context.Hash ? RouteStatuses.Current : RouteStatuses.Stale;
        route.CanRecognize = canRecognize;
        route.RecognizedAt = context.Saved.RecognizedAt;
        return context.Whole ? route : RouteBuilder.Only(route, context.Visible);
    }

    private static bool SeesWholeOrder(Order order, User user) =>
        CanRecognize(order, user) ||
        (user.Role == UserRoles.Company && user.CompanyId is Guid companyId && order.CompanyId == companyId);

    /// <summary>调度员（这张单的调度员、建单人、调度台上有这张单的人）和被派到其中任何一天的司导。</summary>
    private static bool CanRecognize(Order order, User user) =>
        OrderRules.DispatcherId(order) == user.Id ||
        order.CreatedByUserId == user.Id ||
        OrderRules.IsOnDesk(order, user) ||
        (user.DriverId is Guid driverId && order.Days.Any(day => day.DriverId == driverId));
}
