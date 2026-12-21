using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ASPCoreFirstApp.Controllers;

[Authorize(Roles = Roles.Admin)]
public class UserManagementController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;

    public UserManagementController(UserManager<ApplicationUser> userManager) => _userManager = userManager;

    public IActionResult Index()
    {
        var users = _userManager.Users
            .OrderBy(u => u.Email)
            .Select(u => new UserListItemVm { Email = u.Email ?? "", City = u.City, CustomerId = u.CustomerId })
            .ToList();
        return View(users);
    }
}

public class UserListItemVm
{
    public string Email { get; set; } = "";
    public string? City { get; set; }
    public int? CustomerId { get; set; }
}
