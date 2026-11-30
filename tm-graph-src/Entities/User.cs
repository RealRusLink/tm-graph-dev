namespace tm_graph_src;

public class User
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Username { get; set; } = null!;
    public string? Email { get; set; }
    public string Hash { get; set; } = null!;

    public bool IsOwner(object? o) => o is IOwnable ownable && ownable.UserId == Id;
}

public interface IOwnable
{
    public string UserId { get; set; }
}