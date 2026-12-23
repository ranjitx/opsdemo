using System.Net;
using Microsoft.EntityFrameworkCore;
using Shared.Utility;

var builder = WebApplication.CreateBuilder(args);
// No connection string yet: keep data in memory (lost on restart). The database is added last.
var conn = builder.Configuration.GetConnectionString("Db");
builder.Services.AddDbContext<OrdersDb>(o =>
{
    if (string.IsNullOrWhiteSpace(conn)) o.UseInMemoryDatabase("orders");
    else o.UseNpgsql(conn, x => x.EnableRetryOnFailure());
});
builder.Services.AddSharedJwtAuth(builder.Configuration);
builder.Services.AddOpaClient(builder.Configuration);
builder.Services.AddSharedSwagger("OrdersApi");
builder.Services.AddServiceAuth();
builder.Services.AddHttpClient("inventory", c =>
    {
        c.BaseAddress = new Uri(builder.Configuration["Inventory:Url"] ?? "http://microservice-b");
        c.Timeout = TimeSpan.FromSeconds(60);   // covers cold starts
    })
    .AddHttpMessageHandler<ClientCredentialsHandler>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<OrdersDb>().Database.EnsureCreatedAsync();

app.UseCorrelationId();
app.UseSwagger();
app.UseAuthentication();
app.UseAuthorization();
app.UseOpaAuthorization();

app.MapGet("/health", () => Results.Ok("healthy"));

var api = app.MapGroup("/api/orders").RequireAuthorization();

api.MapGet("/", async (OrdersDb db, HttpContext c) =>
    c.Ok(await db.Items.AsNoTracking().OrderBy(x => x.Id).Take(100).ToListAsync()));

api.MapGet("/{id:int}", async (int id, OrdersDb db, HttpContext c) =>
    await db.Items.FindAsync(id) is { } item ? c.Ok(item) : c.Fail("Not found", 404));

api.MapPost("/", async (CreateOrder input, OrdersDb db, IHttpClientFactory clients, HttpContext c,
    ILogger<Program> log) =>
{
    if (input.ProductId < 1 || input.Quantity < 1) return c.Fail("Invalid input", 400);
    var account = c.User.FindFirst("account_id")?.Value;
    if (account is null) return c.Fail("A user token with account_id is required", 403);

    ReserveResult? reserved;
    try
    {
        // Direct private call to Microservice B: no gateway, service token added by the handler.
        using var res = await clients.CreateClient("inventory").PostAsJsonAsync(
            $"api/inventory/reserve/{input.ProductId}", new { quantity = input.Quantity }, c.RequestAborted);
        if (res.StatusCode == HttpStatusCode.NotFound) return c.Fail("Product not found", 404);
        if (res.StatusCode == HttpStatusCode.Conflict) return c.Fail("Not enough stock", 409);
        if (!res.IsSuccessStatusCode)
        {
            log.LogError("Reserve failed with {Status}", (int)res.StatusCode);
            return c.Fail("Inventory call failed", 502);
        }
        reserved = (await res.Content.ReadFromJsonAsync<ApiResponse<ReserveResult>>(c.RequestAborted))?.Data;
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        log.LogError(ex, "Inventory or identity service unreachable");
        return c.Fail("Inventory unavailable", 502);
    }
    if (reserved is null) return c.Fail("Invalid inventory response", 502);

    // Lab simplification: if this save fails, the reserved stock is not returned.
    var order = new Order
    {
        ProductId = input.ProductId, Product = reserved.Name,
        Quantity = input.Quantity, AccountId = account
    };
    db.Items.Add(order);
    await db.SaveChangesAsync();
    return c.Ok(order, 201);
});

api.MapPut("/{id:int}", async (int id, UpdateOrder input, OrdersDb db, HttpContext c) =>
{
    if (input.Quantity < 1) return c.Fail("Invalid input", 400);
    var item = await db.Items.FindAsync(id);
    if (item is null) return c.Fail("Not found", 404);
    item.Quantity = input.Quantity;   // does not re-reserve stock
    await db.SaveChangesAsync();
    return c.Ok(item);
});

api.MapDelete("/{id:int}", async (int id, OrdersDb db, HttpContext c) =>
{
    var item = await db.Items.FindAsync(id);
    if (item is null) return c.Fail("Not found", 404);
    db.Items.Remove(item);
    await db.SaveChangesAsync();
    return c.Ok(new { deleted = id });
});

app.Run();

record CreateOrder(int ProductId, int Quantity);
record UpdateOrder(int Quantity);
record ReserveResult(int ProductId, string Name, int Remaining);
