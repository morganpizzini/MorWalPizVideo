using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MorWalPizVideo.ServerAPI.Security;

public sealed class ReservationAdmissionRateLimitFilter : IAsyncActionFilter, IDisposable
{
    private readonly PartitionedRateLimiter<HttpContext> accountLimiter =
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(10),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                }));

    private readonly PartitionedRateLimiter<HttpContext> ipLimiter =
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(10),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                }));

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        using var accountLease = await accountLimiter.AcquireAsync(context.HttpContext);
        if (!accountLease.IsAcquired)
        {
            context.Result = TooManyRequests();
            return;
        }

        using var ipLease = await ipLimiter.AcquireAsync(context.HttpContext);
        if (!ipLease.IsAcquired)
        {
            context.Result = TooManyRequests();
            return;
        }

        await next();
    }

    private static ObjectResult TooManyRequests() =>
        new(new { code = "reservation_rate_limited" })
        {
            StatusCode = StatusCodes.Status429TooManyRequests
        };

    public void Dispose()
    {
        accountLimiter.Dispose();
        ipLimiter.Dispose();
    }
}
