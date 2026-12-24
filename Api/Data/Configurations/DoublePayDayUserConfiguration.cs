using Jabez.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jabez.Api.Data.Configurations;

public class DoublePayDayUserConfiguration : IEntityTypeConfiguration<DoublePayDayUser>
{
    public void Configure(EntityTypeBuilder<DoublePayDayUser> builder)
    {
        builder.HasKey(u => u.Id);

        builder.HasOne(u => u.DoublePayDay)
               .WithMany(d => d.Users)
               .HasForeignKey(u => u.DoublePayDayId)
               .OnDelete(DeleteBehavior.Cascade);

        // NO_ACTION：刪使用者時由 UserHandler.DeleteAsync 手動清洗
        builder.HasOne(u => u.User)
               .WithMany()
               .HasForeignKey(u => u.UserId)
               .OnDelete(DeleteBehavior.NoAction);

        // 同一加倍工資日同一人不可重複列入
        builder.HasIndex(u => new { u.DoublePayDayId, u.UserId }).IsUnique();

        builder.HasIndex(u => u.UserId);
    }
}
