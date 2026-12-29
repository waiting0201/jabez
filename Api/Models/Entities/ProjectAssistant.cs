namespace Jabez.Api.Models.Entities;

/// <summary>
/// 專案的「它部門協助同仁」（2026-12-29）：被圈選者在部門可見性原規範之外，額外看得到此專案
/// （申請表單下拉 / 專案管理 / 專案水位表）。判定單一真相 <see cref="Services.ProjectAccessScope.ProjectFilterSql"/>。
/// </summary>
public class ProjectAssistant
{
    public int  Id        { get; set; }
    public int  ProjectId { get; set; }
    public Guid UserId    { get; set; }

    // Navigation
    public Project? Project { get; set; }
    public User?    User    { get; set; }
}
