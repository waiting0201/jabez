using Jabez.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jabez.Api.Data.Configurations;

public class ProjectAssistantConfiguration : IEntityTypeConfiguration<ProjectAssistant>
{
    public void Configure(EntityTypeBuilder<ProjectAssistant> builder)
    {
        builder.HasKey(a => a.Id);

        builder.HasOne(a => a.Project)
               .WithMany(p => p.Assistants)
               .HasForeignKey(a => a.ProjectId)
               .OnDelete(DeleteBehavior.Cascade);

        // NO_ACTION：刪使用者時由 UserHandler.DeleteAsync 手動清洗
        builder.HasOne(a => a.User)
               .WithMany()
               .HasForeignKey(a => a.UserId)
               .OnDelete(DeleteBehavior.NoAction);

        // 同一專案同一人不可重複圈選
        builder.HasIndex(a => new { a.ProjectId, a.UserId }).IsUnique();

        // 可見性 EXISTS 子查詢以 UserId 查
        builder.HasIndex(a => a.UserId);
    }
}
