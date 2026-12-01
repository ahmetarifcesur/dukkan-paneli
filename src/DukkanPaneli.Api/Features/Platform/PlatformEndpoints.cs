using System.Security.Claims;
using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Infrastructure;

namespace DukkanPaneli.Api.Features.Platform;

public static class PlatformEndpoints
{
    public static void MapPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        var platform = app.MapGroup("/api/platform").RequireAuthorization(AuthSetup.PlatformPolicy);

        platform.MapGet("/shops", async (PlatformService svc) => Results.Ok(await svc.ListAsync()));

        platform.MapPost("/shops/{id:int}/extend-trial", async (int id, ExtendTrialRequest r, HttpContext ctx, PlatformService svc) =>
            ToHttp(await svc.ExtendTrialAsync(ctx.User.FindFirstValue(ClaimTypes.Email)!, id, r)));

        platform.MapPost("/shops/{id:int}/subscription", async (int id, SubscriptionRequest r, HttpContext ctx, PlatformService svc) =>
            ToHttp(await svc.SetSubscriptionAsync(ctx.User.FindFirstValue(ClaimTypes.Email)!, id, r)));
    }

    private static IResult ToHttp(Result<bool> r) => r.Succeeded ? Results.Ok() : HttpResults.Fail(r.Error!, r.Status);
}
