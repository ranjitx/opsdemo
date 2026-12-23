using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Shared.Utility;

public record OpaResult([property: JsonPropertyName("result")] bool Result);

public class OpaClient(HttpClient http)
{
    public async Task<bool> IsAllowedAsync(object input, CancellationToken ct)
    {
        var res = await http.PostAsJsonAsync("v1/data/httpapi/authz/allow", new { input }, ct);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<OpaResult>(ct))?.Result ?? false;
    }
}

public static class OpaExtensions
{
    public static IServiceCollection AddOpaClient(this IServiceCollection services, IConfiguration cfg)
    {
        services.AddHttpClient<OpaClient>(c =>
        {
            c.BaseAddress = new Uri(cfg["Opa:Url"] ?? "http://opa-service");
            c.Timeout = TimeSpan.FromSeconds(30);   // covers a scale-from-zero cold start
        });
        return services;
    }

    // Place after UseAuthentication and UseAuthorization. Fails closed.
    public static IApplicationBuilder UseOpaAuthorization(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            if (!ctx.Request.Path.StartsWithSegments("/api")) { await next(); return; }
            var scope = ctx.User.FindFirst("scope")?.Value ?? "";
            var input = new
            {
                method = ctx.Request.Method,
                path = ctx.Request.Path.Value,
                scope,
                client_id = ctx.User.FindFirst("client_id")?.Value ?? "",
                account_id = ctx.Request.Headers["X-Account-Id"].ToString(),
                user = new
                {
                    sub = ctx.User.FindFirst("sub")?.Value,
                    roles = ctx.User.FindAll("role").Select(c => c.Value).ToArray(),
                    scope
                }
            };
            try
            {
                var opa = ctx.RequestServices.GetRequiredService<OpaClient>();
                if (!await opa.IsAllowedAsync(input, ctx.RequestAborted))
                {
                    await ctx.Fail("Forbidden by policy", 403).ExecuteAsync(ctx);
                    return;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                ctx.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("OPA").LogError(ex, "OPA call failed");
                await ctx.Fail("Authorization service unavailable", 503).ExecuteAsync(ctx);
                return;
            }
            await next();
        });
}
