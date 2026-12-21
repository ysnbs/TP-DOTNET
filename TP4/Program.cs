using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;
using ASPCoreFirstApp.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

// ---------- Data: two EF Core contexts (SQLite) ----------
builder.Services.AddDbContext<CatalogDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddDbContext<RentalDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection2")));

// ---------- Identity: third, dedicated context (Q6) ----------
builder.Services.AddDbContext<AppIdentityDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("IdentityConnection")));

builder.Services.AddDefaultIdentity<ApplicationUser>(o => o.SignIn.RequireConfirmedAccount = false)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppIdentityDbContext>();

builder.Services.Configure<IdentityOptions>(o =>
{
    o.Password.RequiredLength = 8;
    o.Password.RequireDigit = true;
    o.Password.RequireUppercase = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireNonAlphanumeric = false;
    o.User.RequireUniqueEmail = true;
});

builder.Services.AddRazorPages();

// ---------- MongoDB (reviews, TP3) ----------
builder.Services.AddSingleton<IMongoClient>(_ =>
{
    var settings = MongoClientSettings.FromConnectionString(
        builder.Configuration["MongoDbSettings:ConnectionString"] ?? "mongodb://localhost:27017");
    settings.ServerSelectionTimeout = TimeSpan.FromSeconds(3); // fail fast when Mongo is down
    return new MongoClient(settings);
});
builder.Services.AddScoped<IMongoDatabase>(sp =>
    sp.GetRequiredService<IMongoClient>()
      .GetDatabase(builder.Configuration["MongoDbSettings:DatabaseName"] ?? "MovieReviewsDb"));

// ---------- Repositories ----------
// Q1: AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>)) cannot work with two
// contexts: GenericRepository<T>(DbContext) asks DI for the base DbContext, which is not registered.
// Each entity is therefore bound to the context that owns it.
builder.Services.AddScoped<IGenericRepository<Genre>, GenericRepository<Genre, CatalogDbContext>>();
builder.Services.AddScoped<IGenericRepository<Customer>, GenericRepository<Customer, RentalDbContext>>();
builder.Services.AddScoped<IGenericRepository<MembershipType>, GenericRepository<MembershipType, RentalDbContext>>();
builder.Services.AddScoped<IGenericRepository<Rental>, GenericRepository<Rental, RentalDbContext>>();
builder.Services.AddScoped<IMovieRepository, MovieRepository>();
builder.Services.AddScoped<IGenericRepository<Movie>>(sp => sp.GetRequiredService<IMovieRepository>());
builder.Services.AddScoped(typeof(IUnitOfWork<>), typeof(UnitOfWork<>));   // Q2
builder.Services.AddScoped<IReviewRepository, ReviewRepository>();          // Q3

// ---------- Services ----------
builder.Services.AddScoped<IMovieService, MovieService>();
builder.Services.AddScoped<IGenreService, GenreService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IRentalService, RentalService>();
builder.Services.AddScoped<IReviewService, ReviewService>();

var app = builder.Build();

// Apply migrations at startup (creates app.db, rental.db and identity.db on first run), then seed roles + admin.
using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    await sp.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<RentalDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<AppIdentityDbContext>().Database.MigrateAsync();
    await IdentitySeeder.SeedAsync(sp, app.Configuration, app.Logger);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Visible body for 404/403 responses without one (e.g. Rental/Details of another customer, Q11).
app.UseStatusCodePages();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// Order matters (Q7): authentication builds HttpContext.User from the cookie,
// then authorization evaluates [Authorize] against that User.
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();

app.Run();
