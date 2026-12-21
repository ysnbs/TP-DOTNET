using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;

namespace ASPCoreFirstApp.Services;

public interface IReviewService
{
    Task<List<MovieReview>> GetByMovieIdAsync(int movieId);
    Task AddReviewAsync(MovieReview review);
}

public class ReviewService : IReviewService
{
    private readonly IReviewRepository _reviews;
    public ReviewService(IReviewRepository reviews) => _reviews = reviews;

    public Task<List<MovieReview>> GetByMovieIdAsync(int movieId) => _reviews.GetByMovieIdAsync(movieId);

    public Task AddReviewAsync(MovieReview review)
    {
        review.Rating = Math.Clamp(review.Rating, 1, 5);
        return _reviews.AddAsync(review);
    }
}
