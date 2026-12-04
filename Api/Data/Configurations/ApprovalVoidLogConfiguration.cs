using Jabez.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jabez.Api.Data.Configurations;

public class ApprovalVoidLogConfiguration : IEntityTypeConfiguration<ApprovalVoidLog>
{
    public void Configure(EntityTypeBuilder<ApprovalVoidLog> builder)
    {
        builder.ToTable("ApprovalVoidLogs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ApplicationType).IsRequired().HasMaxLength(30);
        builder.Property(x => x.PreviousStatus).IsRequired().HasMaxLength(20);
        builder.Property(x => x.VoidedByName).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);

        // VoidedById 刻意無 FK（見 entity 註解）
        builder.HasIndex(x => new { x.ApplicationType, x.ApplicationId });
    }
}
