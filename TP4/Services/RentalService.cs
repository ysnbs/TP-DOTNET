using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;
using ASPCoreFirstApp.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Services;

public record RentResult(bool Success, string? ErrorMessage);

public interface IRentalService
{
    Task<List<RentalHistoryItemVm>> GetRentalHistoryAsync(int customerId);       // I.6 / Q4
    Task<List<RentalHistoryItemVm>> GetLastRentalsAsync(int customerId, int n);   // 9
    Task<List<MostRentedMovieVm>> GetMostRentedMoviesAsync(int top);              // 10
    Task<List<MovieListItemVm>> GetNeverRentedMoviesAsync();                      // 11
    Task<double> GetAverageRentalsPerCustomerAsync();                             // 12
    Task<RentResult> RentAsync(int movieId, int customerId);
}

/// <summary>
/// Spans two contexts: Rental/Customer live in RentalDbContext (rental.db),
/// Movie in CatalogDbContext (app.db). No SQL join is possible between them.
/// </summary>
public class RentalService : IRentalService
{
    private readonly IGenericRepository<Rental> _rentals;
    private readonly IGenericRepository<Customer> _customers;
    private readonly IMovieRepository _movies;
    private readonly IUnitOfWork<RentalDbContext> _rentalUow;
    private readonly IUnitOfWork<CatalogDbContext> _catalogUow;

    public RentalService(
        IGenericRepository<Rental> rentals,
        IGenericRepository<Customer> customers,
        IMovieRepository movies,
        IUnitOfWork<RentalDbContext> rentalUow,
        IUnitOfWork<CatalogDbContext> catalogUow)
    {
        _rentals = rentals;
        _customers = customers;
        _movies = movies;
        _rentalUow = rentalUow;
        _catalogUow = catalogUow;
    }

    // Q4: two queries, never one per rental (no N+1).
    //   1) rentals of the customer (rental.db)
    //   2) ONE catalog query: WHERE Id IN (...) (app.db), then an in-memory join via a dictionary.
    public async Task<List<RentalHistoryItemVm>> GetRentalHistoryAsync(int customerId)
    {
        var rentals = await _rentals.Query().AsNoTracking()
            .Where(r => r.CustomerId == customerId)
            .OrderByDescending(r => r.RentedAt)
            .Select(r => new { r.Id, r.MovieId, r.RentedAt })
            .ToListAsync();

        var titles = await GetTitlesAsync(rentals.Select(r => r.MovieId));

        return rentals
            .Select(r => new RentalHistoryItemVm
            {
                RentalId = r.Id,
                MovieId = r.MovieId,
                MovieTitle = titles.GetValueOrDefault(r.MovieId, "(film supprimé)"),
                RentedAt = r.RentedAt
            })
            .ToList();
    }

    // 9. The n most recent rentals of a customer.
    public async Task<List<RentalHistoryItemVm>> GetLastRentalsAsync(int customerId, int n)
    {
        var rentals = await _rentals.Query().AsNoTracking()
            .Where(r => r.CustomerId == customerId)
            .OrderByDescending(r => r.RentedAt)
            .Take(n)
            .ToListAsync();

        var titles = await GetTitlesAsync(rentals.Select(r => r.MovieId));
        return rentals.Select(r => new RentalHistoryItemVm
        {
            RentalId = r.Id,
            MovieId = r.MovieId,
            MovieTitle = titles.GetValueOrDefault(r.MovieId, "(film supprimé)"),
            RentedAt = r.RentedAt
        }).ToList();
    }

    // 10. Most rented movies: GroupBy + Count + Take in rental.db, titles in one catalog query.
    public async Task<List<MostRentedMovieVm>> GetMostRentedMoviesAsync(int top)
    {
        var counts = await _rentals.Query().AsNoTracking()
            .GroupBy(r => r.MovieId)
            .Select(g => new { MovieId = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.MovieId)
            .Take(top)
            .ToListAsync();

        var titles = await GetTitlesAsync(counts.Select(c => c.MovieId));
        return counts.Select(c => new MostRentedMovieVm
        {
            MovieId = c.MovieId,
            Title = titles.GetValueOrDefault(c.MovieId, "(film supprimé)"),
            RentalCount = c.Count
        }).ToList();
    }

    // 11. Movies never rented: the rented ids come from rental.db, then NOT IN (...) in app.db.
    public async Task<List<MovieListItemVm>> GetNeverRentedMoviesAsync()
    {
        var rentedIds = await _rentals.Query().AsNoTracking()
            .Select(r => r.MovieId)
            .Distinct()
            .ToListAsync();

        return await _movies.Query().AsNoTracking()
            .Where(m => !rentedIds.Contains(m.Id))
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

    // 12. Average number of rentals per customer (customers without rentals count as 0).
    public async Task<double> GetAverageRentalsPerCustomerAsync()
    {
        var customers = _customers.Query().AsNoTracking();
        if (!await customers.AnyAsync())
            return 0;
        return await customers.Select(c => c.Rentals.Count()).AverageAsync();
    }

    public async Task<RentResult> RentAsync(int movieId, int customerId)
    {
        var movie = await _movies.GetByIdAsync(movieId);
        if (movie == null)
            return new RentResult(false, "Film introuvable.");
        if (!movie.IsAvailable)
            return new RentResult(false, "Ce film est déjà loué.");
        if (await _customers.GetByIdAsync(customerId) == null)
            return new RentResult(false, "Client introuvable.");

        // Catalog first: the movie becomes unavailable before the rental exists.
        movie.IsAvailable = false;
        await _catalogUow.SaveChangesAsync();

        try
        {
            await _rentals.AddAsync(new Rental { MovieId = movieId, CustomerId = customerId, RentedAt = DateTime.UtcNow });
            await _rentalUow.SaveChangesAsync();
            return new RentResult(true, null);
        }
        catch (DbUpdateException)
        {
            // Compensation: the two databases cannot share a transaction.
            movie.IsAvailable = true;
            await _catalogUow.SaveChangesAsync();
            return new RentResult(false, "Échec de la location, le film a été remis à disposition.");
        }
    }

    private async Task<Dictionary<int, string>> GetTitlesAsync(IEnumerable<int> movieIds)
    {
        var ids = movieIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, string>();

        return await _movies.Query().AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.Name);
    }
}
