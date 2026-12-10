namespace tm_graph_src;

public class Session : IOwnable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UserAgent { get; set; } = null!;
    public string TokenHash { get; set; } = null!;
    public string UserId { get; set; } = null!;
    public User User { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
}
