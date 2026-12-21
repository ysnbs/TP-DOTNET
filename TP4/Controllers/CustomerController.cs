using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Services;
using ASPCoreFirstApp.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ASPCoreFirstApp.Controllers;

[Authorize(Roles = Roles.Admin)]
public class CustomerController : Controller
{
    private readonly ICustomerService _customerService;
    private readonly IRentalService _rentalService;

    public CustomerController(ICustomerService customerService, IRentalService rentalService)
    {
        _customerService = customerService;
        _rentalService = rentalService;
    }

    public async Task<IActionResult> Index() => View(await _customerService.GetListAsync());

    // I.6: rental history of a customer (two contexts, two queries).
    public async Task<IActionResult> Rentals(int id)
    {
        ViewBag.CustomerId = id;
        return View(await _rentalService.GetRentalHistoryAsync(id));
    }

    public async Task<IActionResult> Create()
    {
        ViewBag.Memberships = await _customerService.GetMembershipOptionsAsync();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Customer c)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            ViewBag.Memberships = await _customerService.GetMembershipOptionsAsync();
            return View(c);
        }
        await _customerService.CreateAsync(c);
        return RedirectToAction(nameof(Index));
    }
}
