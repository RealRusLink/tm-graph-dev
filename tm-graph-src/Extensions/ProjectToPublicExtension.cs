using tm_graph_src.Controllers;

namespace tm_graph_src.Extensions;

public static class ProjectToPublicExtension
{
    public static IQueryable<PublicRecord> ProjectToPublic(this IQueryable<Record> self) =>
        self.Select(r => new PublicRecord(r.Id, r.Name, r.ParentId, r.Description));

    public static IQueryable<PublicConnection> ProjectToPublic(this IQueryable<Connection> self) =>
        self.Select(c => new PublicConnection(c.Id, c.FromId, c.ToId));
}