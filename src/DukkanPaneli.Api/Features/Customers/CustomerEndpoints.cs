using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Infrastructure;

namespace DukkanPaneli.Api.Features.Customers;

/// <summary>Veresiye defteri uç noktaları. Yetki kuralları (bakiye görme, tahsilat, veresiye) serviste.</summary>
public static class CustomerEndpoints
{
    public static void MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var all = app.MapGroup("/api/customers").RequireAuthorization();
        var owner = app.MapGroup("/api/customers").RequireAuthorization(AuthSetup.OwnerPolicy);

        all.MapGet("/", async (string? q, bool? archived, HttpContext ctx, CustomerService svc) =>
            Results.Ok(await svc.ListAsync(Actor.From(ctx.User), q, archived ?? false)));

        all.MapPost("/", async (CustomerRequest r, HttpContext ctx, CustomerService svc) =>
            (await svc.CreateAsync(Actor.From(ctx.User), r)).ToHttp());

        owner.MapPut("/{id:int}", async (int id, CustomerRequest r, HttpContext ctx, CustomerService svc) =>
            (await svc.UpdateAsync(Actor.From(ctx.User), id, r)).ToHttp());

        owner.MapDelete("/{id:int}", async (int id, HttpContext ctx, CustomerService svc) =>
            (await svc.DeleteAsync(Actor.From(ctx.User), id)).ToHttp());

        all.MapGet("/{id:int}/statement", async (int id, DateOnly? from, DateOnly? to, HttpContext ctx, CustomerService svc) =>
        {
            var r = await svc.StatementAsync(Actor.From(ctx.User), id, from, to);
            return r.Succeeded ? Results.Ok(r.Value) : HttpResults.Fail(r.Error!, r.Status);
        });

        all.MapPost("/{id:int}/payments", async (int id, PaymentEntryRequest r, HttpContext ctx, CustomerService svc) =>
            (await svc.AddPaymentAsync(Actor.From(ctx.User), id, r)).ToHttp());

        owner.MapDelete("/{id:int}/payments/{entryId:int}", async (int id, int entryId, HttpContext ctx, CustomerService svc) =>
            (await svc.DeletePaymentAsync(Actor.From(ctx.User), id, entryId)).ToHttp());

        owner.MapPost("/{id:int}/adjustments", async (int id, AdjustmentRequest r, HttpContext ctx, CustomerService svc) =>
            (await svc.AddAdjustmentAsync(Actor.From(ctx.User), id, r)).ToHttp());
    }
}
