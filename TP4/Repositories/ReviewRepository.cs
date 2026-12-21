using ASPCoreFirstApp.Models;
using MongoDB.Driver;

namespace ASPCoreFirstApp.Repositories;

/// <summary>
/// Q3: does not inherit IGenericRepository&lt;T&gt;. MongoDB has no DbContext, DbSet,
/// change tracking or SaveChanges (each write is immediate), its ids are ObjectId strings,
/// and Update/Remove of a tracked entity have no meaning here.
/// </summary>
public interface IReviewRepository
{
    Task<List<MovieReview>> GetByMovieIdAsync(int movieId);
    Task AddAsync(MovieReview review);
}

public class ReviewRepository : IReviewRepository
{
    private readonly IMongoCollection<MovieReview> _reviews;

    public ReviewRepository(IMongoDatabase database) =>
        _reviews = database.GetCollection<MovieReview>("Reviews");

    public Task<List<MovieReview>> GetByMovieIdAsync(int movieId) =>
        _reviews.Find(r => r.MovieId == movieId).SortByDescending(r => r.CreatedAt).ToListAsync();

    public Task AddAsync(MovieReview review) => _reviews.InsertOneAsync(review);
}
