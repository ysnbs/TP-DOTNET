using ASPCoreFirstApp.Models;
using Microsoft.AspNetCore.Identity;

namespace ASPCoreFirstApp.Data;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";
}

/// <summary>
/// Creates the Admin and Customer roles and the admin account when they are missing.
/// The admin password is never in source code: it is read from configuration, filled by
/// User Secrets in development (dotnet user-secrets set "AdminUser:Password" "...")
/// or by the environment variable AdminUser__Password.
/// </summary>
public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Admin, Roles.Customer })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        var email = config["AdminUser:Email"];
        var password = config["AdminUser:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("AdminUser:Email or AdminUser:Password is not configured; no admin account seeded.");
            return;
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync(email);
        if (admin == null)
        {
            admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, City = "Tunis" };
            var result = await userManager.CreateAsync(admin, password);
            if (!result.Succeeded)
            {
                logger.LogError("Admin seeding failed: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
                return;
            }
        }
        if (!await userManager.IsInRoleAsync(admin, Roles.Admin))
            await userManager.AddToRoleAsync(admin, Roles.Admin);
    }
}
