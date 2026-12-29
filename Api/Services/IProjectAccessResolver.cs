using System.Security.Claims;
using Dapper;

namespace Jabez.Api.Services;

/// <summary>
/// 使用者可見資料的部門範圍。規則見 CLAUDE.md「部門可見性規則」章節。
/// 雖名稱含「Project」字眼，實際語意已是通用部門 scope，套用於 Project.DepartmentId 與 User.DepartmentId 兩類過濾欄位。
/// </summary>
/// <param name="SeeAll">true → 不過濾；false → 僅 <see cref="AllowedDepartmentIds"/> 中的部門可見</param>
/// <param name="AllowedDepartmentIds">當 SeeAll=false 時，可見的部門 Id 清單（空清單 → 不可見任何資料）</param>
/// <param name="UserId">
/// 呼叫者本人（2026-12-29）：**只在專案類過濾生效** —— 被圈選為專案「它部門協助同仁」（ProjectAssistants）者，
/// 在部門範圍之外額外看得到該專案。員工 / 申請人類過濾（User.DepartmentId）一律忽略此欄。
/// </param>
public sealed record ProjectAccessScope(
    bool SeeAll,
    IReadOnlyList<int> AllowedDepartmentIds,
    Guid? UserId = null)
{
    /// <summary>
    /// 專案可見性 WHERE 片段單一真相（ProjectReadService / ProjectWaterLevelReadService 共用）：
    /// SeeAll → 空字串（不加條件）；否則 =（部門範圍）OR（本人被圈選為協助同仁）；兩者皆無 → 1 = 0。
    /// 參數名 AllowedDeptIds / ScopeUserId 寫入 <paramref name="param"/>。
    /// </summary>
    public string ProjectFilterSql(string projectAlias, DynamicParameters param)
    {
        if (SeeAll) return "";

        var parts = new List<string>(2);
        if (AllowedDepartmentIds.Count > 0)
        {
            parts.Add($"{projectAlias}.DepartmentId IN @AllowedDeptIds");
            param.Add("AllowedDeptIds", AllowedDepartmentIds);
        }
        if (UserId is Guid uid)
        {
            parts.Add($"EXISTS (SELECT 1 FROM ProjectAssistants pas WHERE pas.ProjectId = {projectAlias}.Id AND pas.UserId = @ScopeUserId)");
            param.Add("ScopeUserId", uid);
        }
        return parts.Count == 0 ? "1 = 0" : "(" + string.Join(" OR ", parts) + ")";
    }
}

public interface IProjectAccessResolver
{
    /// <summary>依使用者 JWT claims 與 Department 旗標（CanSeeAll / CanViewSiblings / CanViewDescendants）解析可見部門範圍。</summary>
    Task<ProjectAccessScope> ResolveAsync(ClaimsPrincipal user);
}
