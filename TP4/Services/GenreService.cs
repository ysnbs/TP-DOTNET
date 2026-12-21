using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Services;

public interface IGenreService
{
    Task<List<Genre>> GetAllAsync();
    Task<Genre?> GetByIdAsync(Guid id);
    Task CreateAsync(Genre genre);
    Task UpdateAsync(Genre genre);
    /// <returns>false when the genre still contains movies (see IMovieService.CanDeleteGenreAsync).</returns>
    Task<bool> DeleteAsync(Guid id);
}

public class GenreService : IGenreService
{
    private readonly IGenericRepository<Genre> _genres;
    private readonly IMovieService _movieService;
    private readonly IUnitOfWork<CatalogDbContext> _uow;

    public GenreService(IGenericRepository<Genre> genres, IMovieService movieService, IUnitOfWork<CatalogDbContext> uow)
    {
        _genres = genres;
        _movieService = movieService;
        _uow = uow;
    }

    public Task<List<Genre>> GetAllAsync() =>
        _genres.Query().AsNoTracking().OrderBy(g => g.Name).ToListAsync();

    public Task<Genre?> GetByIdAsync(Guid id) => _genres.GetByIdAsync(id);

    public async Task CreateAsync(Genre genre)
    {
        genre.Id = Guid.NewGuid();
        await _genres.AddAsync(genre);
        await _uow.SaveChangesAsync();
    }

    public async Task UpdateAsync(Genre genre)
    {
        _genres.Update(genre);
        await _uow.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        if (!await _movieService.CanDeleteGenreAsync(id))
            return false;

        var genre = await _genres.GetByIdAsync(id);
        if (genre == null) return false;
        _genres.Remove(genre);
        await _uow.SaveChangesAsync();
        return true;
    }
}
