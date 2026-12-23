using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Shared.Utility;

public record ServiceToken(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);

// Singleton: one cached token per app instance, refreshed by one caller at a time.
public class ServiceTokenCache(IHttpClientFactory factory, IConfiguration cfg)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public async Task<string> GetAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is not null && DateTimeOffset.UtcNow < _expires) return _token;

            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = cfg["ServiceAuth:ClientId"]
                    ?? throw new InvalidOperationException("ServiceAuth:ClientId is missing"),
                ["client_secret"] = cfg["ServiceAuth:ClientSecret"]
                    ?? throw new InvalidOperationException("ServiceAuth:ClientSecret is missing"),
                ["scope"] = "inventory.internal"
            });
            var url = cfg["ServiceAuth:TokenUrl"] ?? "http://identity-service/connect/token";
            var res = await factory.CreateClient("identity").PostAsync(url, form, ct);
            res.EnsureSuccessStatusCode();
            var body = await res.Content.ReadFromJsonAsync<ServiceToken>(ct)
                ?? throw new HttpRequestException("Empty token response");
            _expires = DateTimeOffset.UtcNow.AddSeconds(body.ExpiresIn - 60);
            return _token = body.AccessToken;
        }
        finally { _gate.Release(); }
    }
}

public class ClientCredentialsHandler(ServiceTokenCache cache, IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var ctx = accessor.HttpContext
            ?? throw new InvalidOperationException("No HTTP request in progress");
        // Taken from the validated token, never from a header the caller typed.
        var account = ctx.User.FindFirst("account_id")?.Value
            ?? throw new InvalidOperationException("Token has no account_id claim");

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await cache.GetAsync(ct));
        request.Headers.Remove("X-Account-Id");
        request.Headers.Add("X-Account-Id", account);
        request.Headers.Remove(CorrelationIdMiddleware.Header);
        request.Headers.Add(CorrelationIdMiddleware.Header, ctx.TraceIdentifier);
        return await base.SendAsync(request, ct);
    }
}

public static class ServiceAuthExtensions
{
    public static IServiceCollection AddServiceAuth(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddHttpClient("identity", c => c.Timeout = TimeSpan.FromSeconds(60));
        services.AddSingleton<ServiceTokenCache>();
        services.AddTransient<ClientCredentialsHandler>();
        return services;
    }
}
