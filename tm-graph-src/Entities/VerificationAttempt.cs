using tm_graph.Types;

namespace tm_graph_src;

public class VerificationAttempt : IOwnable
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
