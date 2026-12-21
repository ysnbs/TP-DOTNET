using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;
using ASPCoreFirstApp.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Services;

public interface IMovieService
{
    // I.4
    Task<List<Movie>> GetByGenreNameAsync(string genreName);                       // 1
    Task<List<Movie>> GetAllSortedAsync();                                         // 2
    Task<List<Movie>> GetByGenreIdAsync(Guid genreId);                             // 3
    Task<PagedResult<Movie>> GetAvailableByGenrePagedAsync(Guid genreId, int page, int pageSize); // 4
    string GetAvailableByGenrePagedSql(Guid genreId, int page, int pageSize);
    Task<(List<Movie> Items, string ExecutedSql)> GetAvailableByGenrePagedEarlyToListAsync(Guid genreId, int page, int pageSize);

    // I.5
    Task<List<MovieListItemVm>> GetMovieListAsync();                               // 5
    Task<List<GenreCountVm>> GetMovieCountByGenreAsync();                          // 6
    Task<List<MovieListItemVm>> SearchAsync(string? keyword, Guid? genreId, bool onlyAvailable); // 7
    Task<bool> CanDeleteGenreAsync(Guid genreId);                                  // 8

    // CRUD used by MovieController
    Task<PagedResult<Movie>> GetCatalogPageAsync(string? sortOrder, int page, int pageSize);
    Task<Movie?> GetDetailsAsync(int id);
    Task<Movie?> GetForEditAsync(int id);
    Task CreateAsync(Movie movie);
    Task UpdateAsync(Movie movie);
    Task DeleteAsync(int id);
}

public class MovieService : IMovieService
{
    private readonly IMovieRepository _movies;
    private readonly IGenericRepository<Genre> _genres;
    private readonly IUnitOfWork<CatalogDbContext> _uow;

    public MovieService(IMovieRepository movies, IGenericRepository<Genre> genres, IUnitOfWork<CatalogDbContext> uow)
    {
        _movies = movies;
        _genres = genres;
        _uow = uow;
    }

    // 1. Movies of a genre chosen by the user (by name, case-insensitive).
    public Task<List<Movie>> GetByGenreNameAsync(string genreName)
    {
        var name = genreName.Trim().ToLower();
        return _movies.Query().AsNoTracking()
            .Include(m => m.Genre)
            .Where(m => m.Genre != null && m.Genre.Name.ToLower() == name)
            .OrderBy(m => m.Name)
            .ToListAsync();
    }

    // 2. All movies by name, then by genre.
    public Task<List<Movie>> GetAllSortedAsync() =>
        _movies.Query().AsNoTracking()
            .Include(m => m.Genre)
            .OrderBy(m => m.Name)
            .ThenBy(m => m.Genre!.Name)
            .ToListAsync();

    // 3. Movies by GenreId (specific repository).
    public Task<List<Movie>> GetByGenreIdAsync(Guid genreId) => _movies.GetByGenreAsync(genreId);

    // 4. Available movies of a genre, sorted and paginated. The query stays an IQueryable
    //    until the end, so Where/OrderBy/Skip/Take are all translated to SQL.
    private IQueryable<Movie> AvailableByGenrePagedQuery(Guid genreId, int page, int pageSize) =>
        _movies.Query().AsNoTracking()
            .Include(m => m.Genre)
            .Where(m => m.IsAvailable && m.GenreId == genreId)
            .OrderBy(m => m.Name)
            .Skip((Math.Max(page, 1) - 1) * pageSize)
            .Take(pageSize);

    public async Task<PagedResult<Movie>> GetAvailableByGenrePagedAsync(Guid genreId, int page, int pageSize)
    {
        var total = await _movies.Query().CountAsync(m => m.IsAvailable && m.GenreId == genreId);
        var items = await AvailableByGenrePagedQuery(genreId, page, pageSize).ToListAsync();
        return new PagedResult<Movie> { Items = items, Page = page, PageSize = pageSize, TotalItems = total };
    }

    public string GetAvailableByGenrePagedSql(Guid genreId, int page, int pageSize) =>
        AvailableByGenrePagedQuery(genreId, page, pageSize).ToQueryString();

    // Deliberately wrong: ToList() is called too early. Only "SELECT ... FROM Movies JOIN Genres"
    // reaches the database; filtering, sorting and paging then run in memory (LINQ to Objects).
    public async Task<(List<Movie> Items, string ExecutedSql)> GetAvailableByGenrePagedEarlyToListAsync(Guid genreId, int page, int pageSize)
    {
        var executed = _movies.Query().AsNoTracking().Include(m => m.Genre);
        var sql = executed.ToQueryString();

        var items = executed.ToList()                       // immediate execution: the whole table
            .Where(m => m.IsAvailable && m.GenreId == genreId)
            .OrderBy(m => m.Name)
            .Skip((Math.Max(page, 1) - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return await Task.FromResult((items, sql));
    }

    // 5. Projection: Select into a view model.
    public Task<List<MovieListItemVm>> GetMovieListAsync() =>
        _movies.Query().AsNoTracking()
            .OrderBy(m => m.Name)
            .Select(m => new MovieListItemVm
            {
                Id = m.Id,
                Name = m.Name,
                GenreName = m.Genre != null ? m.Genre.Name : "Non classé",
                IsAvailable = m.IsAvailable
            })
            .ToListAsync();

    // 6. Number of movies per genre, including genres with no movie (left join + GroupBy).
    public Task<List<GenreCountVm>> GetMovieCountByGenreAsync() =>
        _genres.Query().AsNoTracking()
            .SelectMany(
                g => _movies.Query().Where(m => m.GenreId == g.Id).DefaultIfEmpty(),
                (g, m) => new { g.Id, g.Name, MovieId = m == null ? (int?)null : m.Id })
            .GroupBy(x => new { x.Id, x.Name })
            .Select(grp => new GenreCountVm
            {
                GenreName = grp.Key.Name,
                Count = grp.Count(x => x.MovieId != null)
            })
            .OrderByDescending(v => v.Count)
            .ThenBy(v => v.GenreName)
            .ToListAsync();

    // 7. Optional filters composed dynamically on an IQueryable.
    public Task<List<MovieListItemVm>> SearchAsync(string? keyword, Guid? genreId, bool onlyAvailable)
    {
        IQueryable<Movie> query = _movies.Query().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLower();
            query = query.Where(m => m.Name.ToLower().Contains(kw));
        }
        if (genreId.HasValue)
            query = query.Where(m => m.GenreId == genreId.Value);
        if (onlyAvailable)
            query = query.Where(m => m.IsAvailable);

        return query
            .OrderBy(m => m.Name)
            .Select(m => new MovieListItemVm
            {
                Id = m.Id,
                Name = m.Name,
                GenreName = m.Genre != null ? m.Genre.Name : "Non classé",
                IsAvailable = m.IsAvailable
            })
            .ToListAsync();
    }

    // 8. A genre can be deleted only if it exists and contains no movie.
    public async Task<bool> CanDeleteGenreAsync(Guid genreId)
    {
        var genre = _genres.Query().Where(g => g.Id == genreId);
        if (!await genre.AnyAsync())
            return false;
        return await genre.AllAsync(g => !g.Movies!.Any());
    }

    public async Task<PagedResult<Movie>> GetCatalogPageAsync(string? sortOrder, int page, int pageSize)
    {
        var query = _movies.Query().AsNoTracking().Include(m => m.Genre).AsQueryable();
        query = sortOrder switch
        {
            "name_desc" => query.OrderByDescending(m => m.Name),
            "id_asc" => query.OrderBy(m => m.Id),
            "id_desc" => query.OrderByDescending(m => m.Id),
            "genre_asc" => query.OrderBy(m => m.Genre!.Name).ThenBy(m => m.Name),
            "genre_desc" => query.OrderByDescending(m => m.Genre!.Name).ThenBy(m => m.Name),
            _ => query.OrderBy(m => m.Name).ThenBy(m => m.Genre!.Name)
        };

        var total = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(total / (double)pageSize);
        page = Math.Clamp(page, 1, Math.Max(totalPages, 1));

        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedResult<Movie> { Items = items, Page = page, PageSize = pageSize, TotalItems = total };
    }

    public Task<Movie?> GetDetailsAsync(int id) => _movies.GetWithGenreAsync(id);

    public Task<Movie?> GetForEditAsync(int id) => _movies.GetByIdAsync(id);

    public async Task CreateAsync(Movie movie)
    {
        movie.IsAvailable = true;
        await _movies.AddAsync(movie);
        await _uow.SaveChangesAsync();
    }

    // Only the edited fields are copied: the form does not post IsAvailable, and a blind
    // Update(movie) would make a rented movie available again.
    public async Task UpdateAsync(Movie movie)
    {
        var existing = await _movies.GetByIdAsync(movie.Id)
                       ?? throw new KeyNotFoundException($"Movie {movie.Id} not found.");
        existing.Name = movie.Name;
        existing.GenreId = movie.GenreId;
        await _uow.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var movie = await _movies.GetByIdAsync(id);
        if (movie == null) return;
        _movies.Remove(movie);
        await _uow.SaveChangesAsync();
    }
}
