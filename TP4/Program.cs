using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;
using ASPCoreFirstApp.Services;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

// ---------- Data: two EF Core contexts (SQLite) ----------
builder.Services.AddDbContext<CatalogDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddDbContext<RentalDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection2")));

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

// Apply migrations at startup (creates app.db and rental.db on first run).
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<RentalDbContext>().Database.MigrateAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
