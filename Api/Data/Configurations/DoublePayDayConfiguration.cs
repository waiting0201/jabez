using Jabez.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jabez.Api.Data.Configurations;

public class DoublePayDayConfiguration : IEntityTypeConfiguration<DoublePayDay>
{
    public void Configure(EntityTypeBuilder<DoublePayDay> builder)
    {
        builder.HasKey(d => d.Id);

        builder.Property(d => d.Date)
               .HasColumnType("date")
               .IsRequired();

        builder.HasIndex(d => d.Date)
               .IsUnique();

        builder.Property(d => d.Name)
               .HasMaxLength(50)
               .IsRequired();

        builder.Property(d => d.ElectionType)
               .HasMaxLength(20);

        // AppliesToAll：刻意不設 HasDefaultValue(true) —— bool 的 CLR 預設是 false，EF 會把 false 當「未設定」
        // 改用 DB 預設值，於是指定名單的列永遠存成 true。既有資料的回填寫在 migration 的 AddColumn defaultValue。
    }
}
