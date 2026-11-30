using System.Threading.RateLimiting;

namespace guitarConversionNamespace.Services;

public static class RateLimits
{
    public const string Uploads = "uploads";
    public const string Conversions = "conversions";

    public static RateLimitPartition<string> PerClient(HttpContext http, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });
}
