namespace ASPCoreFirstApp.ViewModels;

/// <summary>Projection (I.5 n°5): the view never sees the Movie entity.</summary>
public class MovieListItemVm
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string GenreName { get; set; } = "";
    public bool IsAvailable { get; set; }
}
