using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Repositories;

/// <summary>
/// Q2: one commit point per context. Repositories only stage changes; a service decides
/// when a business operation is complete and calls SaveChangesAsync once.
/// </summary>
public interface IUnitOfWork<TContext> where TContext : DbContext
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public class UnitOfWork<TContext> : IUnitOfWork<TContext> where TContext : DbContext
{
    private readonly TContext _context;
    public UnitOfWork(TContext context) => _context = context;
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => _context.SaveChangesAsync(ct);
}
