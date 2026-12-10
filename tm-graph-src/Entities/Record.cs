namespace tm_graph_src;

public class Record : IOwnable
{
    public string Id { get; set; } = Guid.NewGuid().ToString();

    public string UserId { get; set; } = null!;
    public User User { get; set; } = null!;

    public string? ParentId { get; set; }
    public Record? Parent { get; set; }

    public ICollection<Record> Children { get; set; } = null!;


    public string Name { get; set; } = null!;
    public string? Description { get; set; }
}
