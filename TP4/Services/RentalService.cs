using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;
using ASPCoreFirstApp.ViewModels;
using Microsoft.AspNetCore.Identity;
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

    // II.5: the connected user
    Task<RentResult> RentForUserAsync(string userId, int movieId);
    Task<List<RentalHistoryItemVm>> GetForUserAsync(string userId);
    /// <summary>Q11: returns the rental only if it belongs to the user (null otherwise).</summary>
    Task<RentalDetailsVm?> GetDetailsForUserAsync(int rentalId, string userId);
    Task<RentalDetailsVm?> GetDetailsForCustomerAsync(int rentalId, int customerId);

    /// <summary>Q10: replays two simultaneous rentals of the same movie with two DbContexts.</summary>
    Task<List<string>> SimulateConcurrentRentalAsync(int movieId);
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
    private readonly ICustomerService _customerService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RentalService> _logger;

    public RentalService(
        IGenericRepository<Rental> rentals,
        IGenericRepository<Customer> customers,
        IMovieRepository movies,
        IUnitOfWork<RentalDbContext> rentalUow,
        IUnitOfWork<CatalogDbContext> catalogUow,
        ICustomerService customerService,
        UserManager<ApplicationUser> userManager,
        IServiceScopeFactory scopeFactory,
        ILogger<RentalService> logger)
    {
        _rentals = rentals;
        _customers = customers;
        _movies = movies;
        _rentalUow = rentalUow;
        _catalogUow = catalogUow;
        _customerService = customerService;
        _userManager = userManager;
        _scopeFactory = scopeFactory;
        _logger = logger;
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

    public const string AlreadyRentedMessage = "Ce film est déjà loué : il n'est plus disponible.";
    public const string ConcurrentRentalMessage = "Ce film vient d'être loué par un autre client.";

    public async Task<RentResult> RentAsync(int movieId, int customerId)
    {
        var movie = await _movies.GetByIdAsync(movieId);
        if (movie == null)
            return new RentResult(false, "Film introuvable.");
        if (!movie.IsAvailable)
            return new RentResult(false, AlreadyRentedMessage);
        if (await _customers.GetByIdAsync(customerId) == null)
            return new RentResult(false, "Client introuvable.");

        // 1) Catalog first. Thanks to [ConcurrencyCheck] the SQL is
        //    UPDATE Movies SET IsAvailable = 0 WHERE Id = @id AND IsAvailable = 1
        //    Only one of two simultaneous requests can update the row: it acts as a lock.
        movie.IsAvailable = false;
        try
        {
            await _catalogUow.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _logger.LogWarning("Concurrent rental detected for movie {MovieId}", movieId);
            return new RentResult(false, ConcurrentRentalMessage);
        }

        // 2) Then the rental. The two databases cannot share a transaction, so a failure
        //    here is compensated by making the movie available again.
        try
        {
            await _rentals.AddAsync(new Rental { MovieId = movieId, CustomerId = customerId, RentedAt = DateTime.UtcNow });
            await _rentalUow.SaveChangesAsync();
            return new RentResult(true, null);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Rental insert failed for movie {MovieId}; compensating", movieId);
            movie.IsAvailable = true;
            await _catalogUow.SaveChangesAsync();
            return new RentResult(false, "Échec de la location, le film a été remis à disposition.");
        }
    }

    public async Task<RentResult> RentForUserAsync(string userId, int movieId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return new RentResult(false, "Utilisateur introuvable.");

        var customerId = await EnsureCustomerAsync(user);
        return await RentAsync(movieId, customerId);
    }

    public async Task<List<RentalHistoryItemVm>> GetForUserAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user?.CustomerId is not int customerId)
            return new List<RentalHistoryItemVm>();
        return await GetRentalHistoryAsync(customerId);
    }

    public async Task<RentalDetailsVm?> GetDetailsForUserAsync(int rentalId, string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user?.CustomerId is not int customerId)
            return null;
        return await GetDetailsForCustomerAsync(rentalId, customerId);
    }

    // Q11 fix (IDOR): the ownership condition is part of the query itself, so a rental of
    // another customer is indistinguishable from a rental that does not exist (404).
    public async Task<RentalDetailsVm?> GetDetailsForCustomerAsync(int rentalId, int customerId)
    {
        var rental = await _rentals.Query().AsNoTracking()
            .Where(r => r.Id == rentalId && r.CustomerId == customerId)
            .Select(r => new RentalDetailsVm
            {
                RentalId = r.Id,
                CustomerId = r.CustomerId,
                CustomerName = r.Customer!.Name,
                CustomerEmail = r.Customer.Email,
                MovieId = r.MovieId,
                RentedAt = r.RentedAt
            })
            .FirstOrDefaultAsync();
        if (rental == null) return null;

        var titles = await GetTitlesAsync(new[] { rental.MovieId });
        rental.MovieTitle = titles.GetValueOrDefault(rental.MovieId, "(film supprimé)");
        return rental;
    }

    // Q8, lazy strategy: if the Customer could not be created at registration
    // (CustomerId still null), it is created here, at the first rental.
    private async Task<int> EnsureCustomerAsync(ApplicationUser user)
    {
        if (user.CustomerId is int existing)
            return existing;

        var id = await _customerService.CreateForUserAsync(user.Email ?? user.UserName ?? "Client", user.Email);
        user.CustomerId = id;
        await _userManager.UpdateAsync(user);
        _logger.LogInformation("Customer {CustomerId} created lazily for user {UserId}", id, user.Id);
        return id;
    }

    public async Task<List<string>> SimulateConcurrentRentalAsync(int movieId)
    {
        var log = new List<string>();
        using var scopeA = _scopeFactory.CreateScope();
        using var scopeB = _scopeFactory.CreateScope();
        // Two scopes = two DbContexts = two independent HTTP requests.
        var moviesA = scopeA.ServiceProvider.GetRequiredService<IMovieRepository>();
        var moviesB = scopeB.ServiceProvider.GetRequiredService<IMovieRepository>();
        var dbA = scopeA.ServiceProvider.GetRequiredService<IUnitOfWork<CatalogDbContext>>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<IUnitOfWork<CatalogDbContext>>();

        var movieA = await moviesA.GetByIdAsync(movieId);
        var movieB = await moviesB.GetByIdAsync(movieId);
        if (movieA == null || movieB == null || !movieA.IsAvailable)
        {
            log.Add("Le film doit exister et être disponible pour la démonstration.");
            return log;
        }
        log.Add($"t1  Client A lit le film {movieId} : IsAvailable = {movieA.IsAvailable}");
        log.Add($"t2  Client B lit le film {movieId} : IsAvailable = {movieB.IsAvailable}");

        movieA.IsAvailable = false;
        await dbA.SaveChangesAsync();
        log.Add("t3  Client A : UPDATE Movies SET IsAvailable = 0 WHERE Id = @id AND IsAvailable = 1 -> 1 ligne, location acceptée");

        movieB.IsAvailable = false;
        try
        {
            await dbB.SaveChangesAsync();
            log.Add("t4  Client B : UPDATE réussi -> le film serait loué deux fois !");
        }
        catch (DbUpdateConcurrencyException ex)
        {
            log.Add("t4  Client B : même UPDATE -> 0 ligne -> DbUpdateConcurrencyException");
            log.Add("    " + ex.Message.Split('.')[0] + ".");
            log.Add($"    Réponse au client B : « {ConcurrentRentalMessage} » (aucune location créée)");
        }

        // Undo the demo so the catalog is unchanged.
        movieA.IsAvailable = true;
        await dbA.SaveChangesAsync();
        log.Add("Fin de la démonstration : le film est remis à disposition.");
        return log;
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
