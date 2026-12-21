using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ASPCoreFirstApp.Controllers;

[Authorize]
public class RentalController : Controller
{
    private readonly IRentalService _rentalService;
    private readonly UserManager<ApplicationUser> _userManager;

    public RentalController(IRentalService rentalService, UserManager<ApplicationUser> userManager)
    {
        _rentalService = rentalService;
        _userManager = userManager;
    }

    // POST /Rental/Louer/{movieId}
    [HttpPost("Rental/Louer/{movieId:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Louer(int movieId)
    {
        var userId = _userManager.GetUserId(User)!;
        var result = await _rentalService.RentForUserAsync(userId, movieId);
        if (!result.Success)
        {
            TempData["Error"] = result.ErrorMessage;
            return RedirectToAction("Details", "Movie", new { id = movieId });
        }
        TempData["Success"] = "Location enregistrée.";
        return RedirectToAction(nameof(MesLocations));
    }

    // Only the rentals of the connected user.
    public async Task<IActionResult> MesLocations()
    {
        var userId = _userManager.GetUserId(User)!;
        return View(await _rentalService.GetForUserAsync(userId));
    }

    // Q11: ownership is checked in the service; another customer's rental gives 404.
    public async Task<IActionResult> Details(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var rental = await _rentalService.GetDetailsForUserAsync(id, userId);
        return rental == null ? NotFound() : View(rental);
    }
}
