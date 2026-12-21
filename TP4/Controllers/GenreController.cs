using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Services;
using ASPCoreFirstApp.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ASPCoreFirstApp.Controllers;

[Authorize(Roles = Roles.Admin)]
public class GenreController : Controller
{
    private readonly IGenreService _genreService;
    private readonly IMovieService _movieService;

    public GenreController(IGenreService genreService, IMovieService movieService)
    {
        _genreService = genreService;
        _movieService = movieService;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index()
    {
        ViewBag.Counts = (await _movieService.GetMovieCountByGenreAsync())
            .ToDictionary(c => c.GenreName, c => c.Count);
        return View(await _genreService.GetAllAsync());
    }

    [AllowAnonymous]
    public async Task<IActionResult> Movies(Guid id)
    {
        var genre = await _genreService.GetByIdAsync(id);
        if (genre == null) return NotFound();
        ViewBag.GenreName = genre.Name;
        return View(await _movieService.GetByGenreIdAsync(id));
    }

    public IActionResult Create() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Genre genre)
    {
        if (!ModelState.IsValid) return View(genre);
        await _genreService.CreateAsync(genre);
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var genre = await _genreService.GetByIdAsync(id);
        return genre == null ? NotFound() : View(genre);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, Genre genre)
    {
        if (id != genre.Id) return BadRequest();
        if (!ModelState.IsValid) return View(genre);
        await _genreService.UpdateAsync(genre);
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(Guid id)
    {
        var genre = await _genreService.GetByIdAsync(id);
        if (genre == null) return NotFound();
        ViewBag.CanDelete = await _movieService.CanDeleteGenreAsync(id);
        return View(genre);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(Guid id)
    {
        if (!await _genreService.DeleteAsync(id))
            TempData["Error"] = "Ce genre contient encore des films : suppression impossible.";
        return RedirectToAction(nameof(Index));
    }
}
