using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jabez.Api.Data.Migrations
{
    /// <summary>
    /// 新增例外權限碼 users:salary-self-write（2026-12）：允許修改「自己的」薪資。
    /// 一般持 users:write 者改自己的薪資會被擋（防自行調薪），此碼只開給需自行輸入本人薪資的 HR。
    ///
    /// **刻意不回填任何角色**：由 Superadmin 到角色管理手動勾選，並請該員重新登入。
    /// 全為 raw SQL 且冪等（IF NOT EXISTS），Id 取 max(數字 Id)+1；一律以 Code 解析，不倚賴 Id。
    /// Module 沿用 users:read 那筆的值，確保與「員工管理」同卡片。
    /// </summary>
    public partial class AddUsersSalarySelfWritePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM Permissions WHERE Code = 'users:salary-self-write')
                BEGIN
                    DECLARE @NewId nvarchar(450) =
                        CAST(ISNULL((SELECT MAX(TRY_CAST(Id AS int)) FROM Permissions), 0) + 1 AS nvarchar(450));

                    INSERT INTO Permissions (Id, Code, Name, Module, Description)
                    SELECT @NewId, 'users:salary-self-write', N'修改本人薪資',
                           ISNULL((SELECT TOP 1 Module FROM Permissions WHERE Code = 'users:read'), N'員工管理'),
                           N'例外：可修改自己的薪資欄位與薪資調整歷史（需同時持有薪資欄位檢視）';
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM RolePermissions
                WHERE PermissionId IN (SELECT Id FROM Permissions WHERE Code = 'users:salary-self-write');

                DELETE FROM Permissions WHERE Code = 'users:salary-self-write';
                """);
        }
    }
}
