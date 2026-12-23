using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Shared.Utility;

public static class CorrelationIdMiddleware
{
    public const string Header = "X-Correlation-ID";

    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            var id = ctx.Request.Headers[Header].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(id) || id.Length > 64) id = Guid.NewGuid().ToString("N");
            ctx.Request.Headers[Header] = id;   // YARP forwards this downstream
            ctx.TraceIdentifier = id;
            ctx.Response.OnStarting(() => { ctx.Response.Headers[Header] = id; return Task.CompletedTask; });
            var log = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Correlation");
            log.LogInformation("{Method} {Path} cid={Cid}", ctx.Request.Method, ctx.Request.Path, id);
            await next();
        });
}
