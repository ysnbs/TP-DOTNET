using ASPCoreFirstApp.Services;
using ASPCoreFirstApp.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace ASPCoreFirstApp.Controllers;

/// <summary>Shows the I.5 queries and the SQL of query n°4 (with and without an early ToList).</summary>
public class StatisticsController : Controller
{
    private static readonly Guid SciFi = Guid.Parse("3f2b8c4e-5a1d-4e7b-9c60-1d2e3f4a5b6c");

    private readonly IMovieService _movieService;
    private readonly IRentalService _rentalService;

    public StatisticsController(IMovieService movieService, IRentalService rentalService)
    {
        _movieService = movieService;
        _rentalService = rentalService;
    }

    public async Task<IActionResult> Index(Guid? genreId, int page = 3, int pageSize = 2)
    {
        var g = genreId ?? SciFi;
        var (_, earlySql) = await _movieService.GetAvailableByGenrePagedEarlyToListAsync(g, page, pageSize);

        var vm = new StatisticsVm
        {
            MoviesPerGenre = await _movieService.GetMovieCountByGenreAsync(),
            MostRented = await _rentalService.GetMostRentedMoviesAsync(5),
            NeverRented = await _rentalService.GetNeverRentedMoviesAsync(),
            AverageRentalsPerCustomer = await _rentalService.GetAverageRentalsPerCustomerAsync(),
            PagedQuerySql = _movieService.GetAvailableByGenrePagedSql(g, page, pageSize),
            EarlyToListSql = earlySql
        };
        return View(vm);
    }
}
