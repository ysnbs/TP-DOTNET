using Microsoft.AspNetCore.Identity;

namespace ASPCoreFirstApp.Models;

public class ApplicationUser : IdentityUser
{
    public string? City { get; set; }

    /// <summary>
    /// Id of the Customer in rental.db. Logical key only, no foreign-key constraint:
    /// the Customer lives in another SQLite database, and a constraint cannot span two databases.
    /// Null until the Customer exists (it may be created lazily at the first rental, Q8).
    /// </summary>
    public int? CustomerId { get; set; }
}
