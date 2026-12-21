using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Services;
using ASPCoreFirstApp.ViewModels;
using ASPCoreFirstApp.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ASPCoreFirstApp.Controllers;

public class MovieController : Controller
{
    private const int PageSize = 3;

    private readonly IMovieService _movieService;
    private readonly IGenreService _genreService;
    private readonly IReviewService _reviewService;
    private readonly ILogger<MovieController> _logger;

    public MovieController(IMovieService movieService, IGenreService genreService, IReviewService reviewService,
        ILogger<MovieController> logger)
    {
        _movieService = movieService;
        _genreService = genreService;
        _reviewService = reviewService;
        _logger = logger;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index(string? sortOrder, int page = 1)
    {
        ViewBag.CurrentSort = sortOrder;
        ViewBag.NameSortParm = string.IsNullOrEmpty(sortOrder) ? "name_desc" : "";
        ViewBag.IdSortParm = sortOrder == "id_asc" ? "id_desc" : "id_asc";
        ViewBag.GenreSortParm = sortOrder == "genre_asc" ? "genre_desc" : "genre_asc";

        var result = await _movieService.GetCatalogPageAsync(sortOrder, page, PageSize);
        ViewBag.CurrentPage = result.Page;
        ViewBag.TotalPages = result.TotalPages;
        return View(result.Items);
    }

    [AllowAnonymous]
    public async Task<IActionResult> Search(string? keyword, Guid? genreId, bool onlyAvailable = false)
    {
        ViewBag.Keyword = keyword;
        ViewBag.OnlyAvailable = onlyAvailable;
        ViewBag.Genres = new SelectList(await _genreService.GetAllAsync(), "Id", "Name", genreId);
        return View(await _movieService.SearchAsync(keyword, genreId, onlyAvailable));
    }

    [AllowAnonymous]
    public async Task<IActionResult> Details(int id)
    {
        var movie = await _movieService.GetDetailsAsync(id);
        if (movie == null) return NotFound();

        var vm = new MovieDetailsViewModel { Movie = movie };
        try
        {
            vm.Reviews = await _reviewService.GetByMovieIdAsync(id);
            vm.AverageRating = vm.Reviews.Count == 0 ? 0 : Math.Round(vm.Reviews.Average(r => r.Rating), 1);
        }
        catch (Exception ex) when (ex is TimeoutException or MongoDB.Driver.MongoException)
        {
            _logger.LogWarning(ex, "MongoDB unavailable, reviews not shown for movie {MovieId}", id);
            vm.ReviewsUnavailable = true;
        }
        return View(vm);
    }

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create()
    {
        await LoadGenresAsync();
        return View();
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Movie movie)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Errors = Errors();
            await LoadGenresAsync(movie.GenreId);
            return View(movie);
        }
        await _movieService.CreateAsync(movie);
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var movie = await _movieService.GetForEditAsync(id);
        if (movie == null) return NotFound();
        await LoadGenresAsync(movie.GenreId);
        return View(movie);
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Movie movie)
    {
        if (id != movie.Id) return BadRequest();
        if (!ModelState.IsValid)
        {
            ViewBag.Errors = Errors();
            await LoadGenresAsync(movie.GenreId);
            return View(movie);
        }
        try
        {
            await _movieService.UpdateAsync(movie);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var movie = await _movieService.GetDetailsAsync(id);
        if (movie == null) return NotFound();
        return View(movie);
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await _movieService.DeleteAsync(id);
        return RedirectToAction(nameof(Index));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddReview(int movieId, string author, int rating, string? comment, string? tags,
        bool isSpoiler, string? language)
    {
        var review = new MovieReview
        {
            MovieId = movieId,
            Author = string.IsNullOrWhiteSpace(author) ? "Anonyme" : author,
            Rating = rating,
            Comment = comment,
            Tags = string.IsNullOrWhiteSpace(tags)
                ? new List<string>()
                : tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            IsSpoiler = isSpoiler ? true : null,
            Language = string.IsNullOrWhiteSpace(language) ? null : language
        };
        try
        {
            await _reviewService.AddReviewAsync(review);
        }
        catch (Exception ex) when (ex is TimeoutException or MongoDB.Driver.MongoException)
        {
            _logger.LogWarning(ex, "MongoDB unavailable, review not saved");
            TempData["Error"] = "Le service d'avis est indisponible, réessayez plus tard.";
        }
        return RedirectToAction(nameof(Details), new { id = movieId });
    }

    private async Task LoadGenresAsync(Guid? selected = null) =>
        ViewBag.Genres = new SelectList(await _genreService.GetAllAsync(), "Id", "Name", selected);

    private List<string> Errors() =>
        ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
}
