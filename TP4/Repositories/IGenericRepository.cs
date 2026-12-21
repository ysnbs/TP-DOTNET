using System.Linq.Expressions;

namespace ASPCoreFirstApp.Repositories;

/// <summary>
/// Generic data access over one EF Core entity set. It never calls SaveChanges:
/// committing is the job of <see cref="IUnitOfWork{TContext}"/>, driven by the services (Q2).
/// </summary>
public interface IGenericRepository<T> where T : class
{
    Task<List<T>> GetAllAsync();
    Task<T?> GetByIdAsync(params object[] keyValues);
    Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate);
    Task AddAsync(T entity);
    void Update(T entity);
    void Remove(T entity);

    /// <summary>Deferred query used by services to compose business LINQ (I.5).</summary>
    IQueryable<T> Query();
}
