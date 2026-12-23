using Microsoft.EntityFrameworkCore;

public class Order
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Product { get; set; } = "";
    public string AccountId { get; set; } = "";
    public int Quantity { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public class OrdersDb(DbContextOptions<OrdersDb> options) : DbContext(options)
{
    public DbSet<Order> Items => Set<Order>();
}
