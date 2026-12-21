using ASPCoreFirstApp.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Data;

/// <summary>Q6: Identity has its own context and database (identity.db).</summary>
public class AppIdentityDbContext : IdentityDbContext<ApplicationUser>
{
    public AppIdentityDbContext(DbContextOptions<AppIdentityDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<ApplicationUser>().Property(u => u.City).HasMaxLength(100);
        builder.Entity<ApplicationUser>().HasIndex(u => u.CustomerId);
    }
}
