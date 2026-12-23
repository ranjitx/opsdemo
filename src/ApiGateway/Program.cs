using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Shared.Utility;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

builder.Services.AddSharedJwtAuth(cfg);
builder.Services.AddReverseProxy().LoadFromConfig(cfg.GetSection("ReverseProxy"));

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(cfg["Cors:Origin"]!.TrimEnd('/'))
    .AllowAnyHeader().AllowAnyMethod()
    .WithExposedHeaders(CorrelationIdMiddleware.Header, "Retry-After")));

var limit = cfg.GetValue("RateLimit:PermitLimit", 20);
var window = TimeSpan.FromSeconds(cfg.GetValue("RateLimit:WindowSeconds", 10));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (ctx, _) =>
    {
        ctx.HttpContext.Response.Headers.RetryAfter = ((int)window.TotalSeconds).ToString();
        return ValueTask.CompletedTask;
    };
    // Per signed-in user; anonymous callers are grouped by client IP.
    o.AddPolicy("per-user", http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.FindFirst("sub")?.Value
            ?? http.Request.Headers["X-Forwarded-For"].ToString().Split(',').Last().Trim(),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 }));
});

var app = builder.Build();

app.UseCorrelationId();
// Nothing from outside may reach the internal endpoint or choose an account.
app.Use(async (ctx, next) =>
{
    ctx.Request.Headers.Remove("X-Account-Id");
    var path = ctx.Request.Path;
    if (path.StartsWithSegments("/api/inventory/reserve"))
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next();
});
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.UseSwaggerUI(o =>
{
    o.SwaggerEndpoint("/swagger-docs/orders/swagger.json", "Orders API (PostgreSQL)");
    o.SwaggerEndpoint("/swagger-docs/inventory/swagger.json", "Inventory API (Azure SQL)");
});

app.MapGet("/health", () => Results.Ok("healthy"));

app.MapReverseProxy();
app.Run();
