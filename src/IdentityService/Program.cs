using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shared.Utility;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
string Required(string key) =>
    string.IsNullOrEmpty(cfg[key]) ? throw new InvalidOperationException($"{key} is missing") : cfg[key]!;

var jwtKey = Required("Jwt:Key");
var labKey = Required("Auth:LabKey");
var clientSecret = Required("Auth:ClientSecret");

// LAB ONLY user store. Each user gets fixed scopes, role and account.
var users = new Dictionary<string, (string Scope, string Role, string Account)>
{
    ["OrdersOnlyWriter"] = ("orders.access", "Writer", "acct-1001"),
    ["FullAccessReader"] = ("orders.access inventory.access", "Reader", "acct-1001"),
    ["FullAccessWriter"] = ("orders.access inventory.access", "Writer", "acct-1001")
};

var app = builder.Build();
app.UseCorrelationId();
app.MapGet("/health", () => Results.Ok("healthy"));

app.MapPost("/connect/token", async (HttpContext http, CancellationToken ct) =>
{
    if (!http.Request.HasFormContentType) return Error("invalid_request", 400);
    var form = await http.Request.ReadFormAsync(ct);

    switch (form["grant_type"].ToString())
    {
        case "password":
            var name = form["username"].ToString();
            if (!users.TryGetValue(name, out var u) || !Same(labKey, form["password"].ToString()))
                return Error("invalid_grant", 400);
            return Issue(u.Scope, new() { ["sub"] = name, ["role"] = u.Role, ["account_id"] = u.Account });

        case "client_credentials":
            // The gateway stamps this header, so this grant works only on the private network.
            if (http.Request.Headers.ContainsKey("X-Via-Gateway")) return Error("unauthorized_client", 400);
            var id = form["client_id"].ToString();
            if (id != "microservice-a-client" || !Same(clientSecret, form["client_secret"].ToString()))
                return Error("invalid_client", 401);
            var requested = form["scope"].ToString();
            if (requested is not ("" or "inventory.internal")) return Error("invalid_scope", 400);
            return Issue("inventory.internal", new() { ["sub"] = id, ["client_id"] = id });

        default:
            return Error("unsupported_grant_type", 400);
    }
});

app.Run();

IResult Issue(string scope, Dictionary<string, object> claims)
{
    claims["scope"] = scope;
    var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = cfg["Jwt:Issuer"],
        Audience = cfg["Jwt:Audience"],
        Expires = DateTime.UtcNow.AddHours(1),
        Claims = claims,
        SigningCredentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), SecurityAlgorithms.HmacSha256)
    });
    return Results.Json(new { access_token = token, token_type = "Bearer", expires_in = 3600, scope });
}

static IResult Error(string code, int status) => Results.Json(new { error = code }, statusCode: status);

static bool Same(string expected, string given) =>
    CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given));
