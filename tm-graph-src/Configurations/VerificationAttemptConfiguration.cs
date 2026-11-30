using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using tm_graph.Types;

namespace tm_graph_src.Configurations;

public class VerificationAttemptConfiguration : IEntityTypeConfiguration<VerificationAttempt>
{
    public void Configure(EntityTypeBuilder<VerificationAttempt> builder)
    {
        builder.HasOne(va => va.User).WithMany().HasForeignKey(va => va.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(va => va.CodeHash);
        builder.HasIndex(va => va.TokenHash);
        builder.HasIndex(va => va.PendingEmail)
            .HasFilter($"\"{nameof(VerificationAttempt.Status)}\" = {(int)VerificationStatus.Pending}").IsUnique();
    }
}
