using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Repositories;

/// <summary>
/// Q1: the context is an explicit type parameter. With a plain DbContext constructor
/// parameter, DI cannot resolve it: only CatalogDbContext and RentalDbContext are registered,
/// and nothing says which of the two owns T.
/// </summary>
public class GenericRepository<T, TContext> : IGenericRepository<T>
    where T : class
    where TContext : DbContext
{
    protected readonly TContext Context;
    protected readonly DbSet<T> Set;

    public GenericRepository(TContext context)
    {
        Context = context;
        Set = context.Set<T>();
    }

    public Task<List<T>> GetAllAsync() => Set.ToListAsync();
    public async Task<T?> GetByIdAsync(params object[] keyValues) => await Set.FindAsync(keyValues);
    public Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate) => Set.Where(predicate).ToListAsync();
    public async Task AddAsync(T entity) => await Set.AddAsync(entity);
    public void Update(T entity) => Set.Update(entity);
    public void Remove(T entity) => Set.Remove(entity);
    public IQueryable<T> Query() => Set;
}
