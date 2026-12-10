using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jabez.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChangeProjectAccountingCloseDateToDateTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateTime>(
                name: "AccountingCloseDate",
                table: "Projects",
                type: "datetime2(0)",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "date",
                oldNullable: true);

            // 舊規則「關帳日當天仍可用」→ 既有值補成當天 23:59，行為不變（不補會變成當天 00:00 就關帳）
            migrationBuilder.Sql("""
                UPDATE Projects
                SET AccountingCloseDate = DATEADD(MINUTE, 1439, CAST(AccountingCloseDate AS datetime2(0)))
                WHERE AccountingCloseDate IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateTime>(
                name: "AccountingCloseDate",
                table: "Projects",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2(0)",
                oldNullable: true);
        }
    }
}
