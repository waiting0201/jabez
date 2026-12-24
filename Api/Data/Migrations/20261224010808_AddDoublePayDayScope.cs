using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jabez.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDoublePayDayScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AppliesToAll",
                table: "DoublePayDays",
                type: "bit",
                nullable: false,
                // 既有加倍工資日一律視為「全體員工」，已算好的薪資不變
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "DoublePayDayUsers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DoublePayDayId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoublePayDayUsers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DoublePayDayUsers_DoublePayDays_DoublePayDayId",
                        column: x => x.DoublePayDayId,
                        principalTable: "DoublePayDays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DoublePayDayUsers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_DoublePayDayUsers_DoublePayDayId_UserId",
                table: "DoublePayDayUsers",
                columns: new[] { "DoublePayDayId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoublePayDayUsers_UserId",
                table: "DoublePayDayUsers",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DoublePayDayUsers");

            migrationBuilder.DropColumn(
                name: "AppliesToAll",
                table: "DoublePayDays");
        }
    }
}
