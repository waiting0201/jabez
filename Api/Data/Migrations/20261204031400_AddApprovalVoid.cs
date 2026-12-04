using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jabez.Api.Data.Migrations
{
    /// <summary>
    /// 申請單作廢（2026-12）：
    /// ① ApprovalVoidLogs —— 多型作廢紀錄（作廢人 / 時間 / 原因 / 作廢前狀態），申請單狀態本身改為 voided；
    /// ② 權限碼 approval-tasks:void —— raw SQL 且冪等（Program.cs 啟動自動 MigrateAsync，拋例外會讓 Function App 起不來）。
    ///    Id 取 max(數字 Id)+1（比照 AddDisasterDayOff），之後一律以 Code 解析；Module 沿用 approval-tasks:write 那筆，
    ///    確保在角色管理頁落在「簽核作業」同一張卡片。
    ///    **刻意不回填任何角色**：作廢是例外處理權，上線後由 Superadmin 在角色管理頁勾給需要的人（Superadmin 本身恆可）。
    /// </summary>
    public partial class AddApprovalVoid : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ApprovalVoidLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApplicationType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ApplicationId = table.Column<int>(type: "int", nullable: false),
                    PreviousStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    VoidedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VoidedByName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VoidedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalVoidLogs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalVoidLogs_ApplicationType_ApplicationId",
                table: "ApprovalVoidLogs",
                columns: new[] { "ApplicationType", "ApplicationId" });

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM Permissions WHERE Code = 'approval-tasks:void')
                BEGIN
                    DECLARE @NewId nvarchar(450) =
                        CAST(ISNULL((SELECT MAX(TRY_CAST(Id AS int)) FROM Permissions), 0) + 1 AS nvarchar(450));

                    INSERT INTO Permissions (Id, Code, Name, Module, Description)
                    SELECT @NewId, 'approval-tasks:void', N'作廢申請單',
                           ISNULL((SELECT TOP 1 Module FROM Permissions WHERE Code = 'approval-tasks:write'), N'簽核作業'),
                           N'財務類（未撥款）與請假 / 加班 / 改班（逾時未簽）申請單作廢，並可查看作廢區';
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM RolePermissions
                WHERE PermissionId IN (SELECT Id FROM Permissions WHERE Code = 'approval-tasks:void');

                DELETE FROM Permissions WHERE Code = 'approval-tasks:void';
                """);

            migrationBuilder.DropTable(
                name: "ApprovalVoidLogs");
        }
    }
}
