namespace ASPCoreFirstApp.ViewModels;

public class RentalHistoryItemVm
{
    public int RentalId { get; set; }
    public int MovieId { get; set; }
    public string MovieTitle { get; set; } = "";
    public DateTime RentedAt { get; set; }
}

public class RentalDetailsVm
{
    public int RentalId { get; set; }
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public string? CustomerEmail { get; set; }
    public int MovieId { get; set; }
    public string MovieTitle { get; set; } = "";
    public DateTime RentedAt { get; set; }
}

public class MostRentedMovieVm
{
    public int MovieId { get; set; }
    public string Title { get; set; } = "";
    public int RentalCount { get; set; }
}

public class StatisticsVm
{
    public List<GenreCountVm> MoviesPerGenre { get; set; } = new();
    public List<MostRentedMovieVm> MostRented { get; set; } = new();
    public List<MovieListItemVm> NeverRented { get; set; } = new();
    public double AverageRentalsPerCustomer { get; set; }
    public string PagedQuerySql { get; set; } = "";
    public string EarlyToListSql { get; set; } = "";
}
