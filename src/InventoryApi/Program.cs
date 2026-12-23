using Microsoft.EntityFrameworkCore;
using Shared.Utility;

var builder = WebApplication.CreateBuilder(args);
// No connection string yet: keep data in memory (lost on restart). The database is added last.
var conn = builder.Configuration.GetConnectionString("Db");
builder.Services.AddDbContext<InventoryDb>(o =>
{
    if (string.IsNullOrWhiteSpace(conn)) o.UseInMemoryDatabase("inventory");
    else o.UseSqlServer(conn, x => x.EnableRetryOnFailure());
});
builder.Services.AddSharedJwtAuth(builder.Configuration);
builder.Services.AddOpaClient(builder.Configuration);
builder.Services.AddSharedSwagger("InventoryApi");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<InventoryDb>().Database.EnsureCreatedAsync();

app.UseCorrelationId();
app.UseSwagger();
app.UseAuthentication();
app.UseAuthorization();
app.UseOpaAuthorization();

app.MapGet("/health", () => Results.Ok("healthy"));

var api = app.MapGroup("/api/inventory").RequireAuthorization();

api.MapGet("/", async (InventoryDb db, HttpContext c) =>
    c.Ok(await db.Items.AsNoTracking().OrderBy(x => x.Id).Take(100).ToListAsync()));

api.MapGet("/{id:int}", async (int id, InventoryDb db, HttpContext c) =>
    await db.Items.FindAsync(id) is { } item ? c.Ok(item) : c.Fail("Not found", 404));

api.MapPost("/", async (Product input, InventoryDb db, HttpContext c) =>
{
    if (string.IsNullOrWhiteSpace(input.Name) || input.Stock < 0 || input.Price < 0) return c.Fail("Invalid input", 400);
    input.Id = 0;
    db.Items.Add(input);
    await db.SaveChangesAsync();
    return c.Ok(input, 201);
});

api.MapPut("/{id:int}", async (int id, Product input, InventoryDb db, HttpContext c) =>
{
    if (string.IsNullOrWhiteSpace(input.Name) || input.Stock < 0 || input.Price < 0) return c.Fail("Invalid input", 400);
    var item = await db.Items.FindAsync(id);
    if (item is null) return c.Fail("Not found", 404);
    item.Name = input.Name;
    item.Stock = input.Stock;
    item.Price = input.Price;
    await db.SaveChangesAsync();
    return c.Ok(item);
});

api.MapDelete("/{id:int}", async (int id, InventoryDb db, HttpContext c) =>
{
    var item = await db.Items.FindAsync(id);
    if (item is null) return c.Fail("Not found", 404);
    db.Items.Remove(item);
    await db.SaveChangesAsync();
    return c.Ok(new { deleted = id });
});

// Internal only: OPA allows just microservice-a-client with inventory.internal and X-Account-Id.
api.MapPost("/reserve/{productId:int}", async (int productId, Reservation input, InventoryDb db,
    HttpContext c, ILogger<Program> log) =>
{
    if (input.Quantity < 1) return c.Fail("Invalid quantity", 400);
    var changed = 0;
    if (db.Database.IsRelational())
    {
        // One atomic UPDATE, so parallel orders cannot oversell.
        changed = await db.Items
            .Where(p => p.Id == productId && p.Stock >= input.Quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock - input.Quantity));
    }
    else
    {
        // In-memory provider (local testing only) has no ExecuteUpdate.
        var item = await db.Items.FirstOrDefaultAsync(p => p.Id == productId);
        if (item is not null && item.Stock >= input.Quantity)
        {
            item.Stock -= input.Quantity;
            await db.SaveChangesAsync();
            changed = 1;
        }
    }
    var product = await db.Items.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId);
    if (product is null) return c.Fail("Not found", 404);
    if (changed == 0) return c.Fail("Not enough stock", 409);
    log.LogInformation("Reserved {Qty} of {Product} for account {Account} cid={Cid}",
        input.Quantity, productId, c.Request.Headers["X-Account-Id"].ToString(), c.TraceIdentifier);
    return c.Ok(new { productId, name = product.Name, remaining = product.Stock });
}).ExcludeFromDescription();

app.Run();

record Reservation(int Quantity);
