using Microsoft.EntityFrameworkCore;

namespace tm_graph_src;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Record> Records => Set<Record>();
    public DbSet<Connection> Connections => Set<Connection>();

    public DbSet<VerificationAttempt> VerificationAttempts => Set<VerificationAttempt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
