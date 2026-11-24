using Microsoft.EntityFrameworkCore;
using tm_graph.Types;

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

        modelBuilder.Entity<Connection>().HasIndex(e => new { e.FromId, e.ToId }).IsUnique();
        modelBuilder.Entity<Connection>().HasOne(c => c.To).WithMany().HasForeignKey(c => c.ToId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Connection>().HasOne(c => c.From).WithMany().HasForeignKey(c => c.FromId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Connection>().HasOne(c => c.Parent).WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Connection>().HasIndex(c => c.ParentId);
        
        modelBuilder.Entity<User>().HasIndex(u => u.Email).IsUnique();
        modelBuilder.Entity<User>().HasIndex(u => u.Username).IsUnique();

        modelBuilder.Entity<Record>().HasMany(r => r.Children).WithOne(r => r.Parent).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Record>().HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Session>().HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Session>().HasIndex(s => s.TokenHash).IsUnique();

        modelBuilder.Entity<VerificationAttempt>().HasOne(va => va.User).WithMany().HasForeignKey(va => va.UserId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<VerificationAttempt>().HasIndex(va => va.CodeHash);
        modelBuilder.Entity<VerificationAttempt>().HasIndex(va => va.TokenHash);
        modelBuilder.Entity<VerificationAttempt>().HasIndex(va => va.PendingEmail)
            .HasFilter($"\"{nameof(VerificationAttempt.Status)}\" = {(int)VerificationStatus.Pending}").IsUnique();

    }
};

public class User
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Username { get; set; } = null!;
    public string? Email { get; set; }
    public string Hash { get; set; } = null!;
}

public class Record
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


public class VerificationAttempt
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    
    public string UserId { get; set; } = null!;
    
    public User User { get; set; } = null!;
    
    public string PendingEmail { get; set; } = null!;
    
    public string CodeHash { get; set; }
    
    public string TokenHash { get; set; }
    
    public EmailVerificationReason Reason { get; set; }
    
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    public DateTime ExpiresAt { get; set; }

    public VerificationStatus Status { get; set; } = VerificationStatus.Pending;
}

public class Connection
{   
    
    public string Id { get; set; } = Guid.NewGuid().ToString();
    
    public string ParentId { get; set; } = null!;
    public Record Parent { get; set; } = null!;
    
    public string FromId { get; set; } = null!;
    public Record From { get; set; } = null!;
    
    public string ToId { get; set; } = null!;
    public Record To { get; set; } = null!;
    
}

public class Session
{   
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UserAgent { get; set; } = null!;
    public string TokenHash { get; set; } = null!;
    public string UserId { get; set; } = null!;
    public User User { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
}
