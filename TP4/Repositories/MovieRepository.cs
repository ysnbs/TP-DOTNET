using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Repositories;

public interface IMovieRepository : IGenericRepository<Movie>
{
    Task<List<Movie>> GetByGenreAsync(Guid genreId);
    Task<List<Movie>> GetAvailableAsync();
    Task<Movie?> GetWithGenreAsync(int id);
}

public class MovieRepository : GenericRepository<Movie, CatalogDbContext>, IMovieRepository
{
    public MovieRepository(CatalogDbContext context) : base(context) { }

    public Task<List<Movie>> GetByGenreAsync(Guid genreId) =>
        Set.AsNoTracking().Include(m => m.Genre).Where(m => m.GenreId == genreId).ToListAsync();

    public Task<List<Movie>> GetAvailableAsync() =>
        Set.AsNoTracking().Include(m => m.Genre).Where(m => m.IsAvailable).ToListAsync();

    public Task<Movie?> GetWithGenreAsync(int id) =>
        Set.AsNoTracking().Include(m => m.Genre).FirstOrDefaultAsync(m => m.Id == id);
}
