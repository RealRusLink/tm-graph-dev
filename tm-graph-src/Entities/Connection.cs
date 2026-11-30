namespace tm_graph_src;

public class Connection
{
    public string Id { get; set; } = Guid.NewGuid().ToString();

    public string FromId { get; set; } = null!;
    public Record From { get; set; } = null!;

    public string ToId { get; set; } = null!;
    public Record To { get; set; } = null!;
}
