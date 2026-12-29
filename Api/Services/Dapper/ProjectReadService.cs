using Dapper;
using Jabez.Api.Common;
using Jabez.Api.Models.Dtos;
using Jabez.Api.Services;
using System.Data;

namespace Jabez.Api.Services.Dapper;

public sealed class ProjectReadService(IDbConnection db) : IProjectReadService
{
    private const string SelectSql = """
        SELECT p.Id, p.Code, p.Name, p.Status, p.StartDate, p.EndDate,
               p.DepartmentId, d.Name AS DepartmentName,
               ISNULL((SELECT SUM(s.DepositAmount)
                       FROM ProjectPaymentSchedules s
                       WHERE s.ProjectId = p.Id), 0) AS ReceivedAmount,
               p.ContractAmount, p.BusinessAmount, p.RemainingAmount,
               p.GoogleDriveUrl, p.CreatedAt, p.AccountingCloseDate
        FROM Projects p
        LEFT JOIN Departments d ON p.DepartmentId = d.Id
        """;

    /// <summary>
    /// 專案代號自然排序：英文前綴升冪 → 前綴後第一段連續數字（數值）升冪 → Code。
    /// J11203-T → 前綴 J、數字 11203；P2024-001 → P / 2024；C005 → C / 5；無數字者數值為 0。
    /// 以 Code + '0' / rest + 'x' 當哨兵，確保 PATINDEX 一律有命中，不會產生 LEFT 負長度錯誤；
    /// TRY_CAST 防超長數字串溢位。
    /// </summary>
    private const string NaturalCodeOrder =
        "LEFT(p.Code, PATINDEX('%[0-9]%', p.Code + '0') - 1), " +
        "TRY_CAST(LEFT(SUBSTRING(p.Code, PATINDEX('%[0-9]%', p.Code + '0'), 450), " +
        "PATINDEX('%[^0-9]%', SUBSTRING(p.Code, PATINDEX('%[0-9]%', p.Code + '0'), 450) + 'x') - 1) AS bigint), " +
        "p.Code";

    /// <summary>
    /// 依 scope 組合 WHERE 片段與 Dapper 參數（單一真相 ProjectAccessScope.ProjectFilterSql）：
    /// SeeAll → 不加條件；否則 =（p.DepartmentId IN @AllowedDeptIds）OR（本人被圈選為它部門協助同仁）；兩者皆無 → 1 = 0
    /// </summary>
    private static (string clause, DynamicParameters param) BuildScopeFilter(ProjectAccessScope scope)
    {
        var p = new DynamicParameters();
        return (scope.ProjectFilterSql("p", p), p);
    }

    public async Task<IEnumerable<ProjectDto>> GetAllAsync(ProjectAccessScope scope)
    {
        var (scopeClause, param) = BuildScopeFilter(scope);
        var where = string.IsNullOrEmpty(scopeClause) ? "" : " WHERE " + scopeClause;
        var sql = SelectSql + where + " ORDER BY " + NaturalCodeOrder;
        var rows = await db.QueryAsync<dynamic>(sql, param);
        return rows.Select(r => (ProjectDto)ToDto(r, null));
    }

    /// <summary>
    /// 輕量 lookup：只投影 Id / Code / Name / Status / DepartmentId / DepartmentName。
    /// 本端點任何登入者都可呼叫（?all=true 還不過濾部門），故**不可**帶任何金額 / 雲端連結欄位。
    /// </summary>
    public async Task<IEnumerable<ProjectLookupDto>> GetActiveAsync(ProjectAccessScope scope, bool excludeAccountingClosed = false)
    {
        var (scopeClause, param) = BuildScopeFilter(scope);
        var where = string.IsNullOrEmpty(scopeClause)
            ? " WHERE p.Status = 'active'"
            : " WHERE p.Status = 'active' AND " + scopeClause;
        if (excludeAccountingClosed)
        {
            // 過了關帳時間即排除（與 ProjectAccountingClose.IsClosed 同一判準）
            where += " AND " + ProjectAccountingClose.OpenSqlClause;
            param.Add("AccountingNow", ProjectAccountingClose.NowMinute);
        }
        var sql = """
            SELECT p.Id, p.Code, p.Name, p.Status, p.DepartmentId, d.Name AS DepartmentName
            FROM Projects p
            LEFT JOIN Departments d ON p.DepartmentId = d.Id
            """ + where + " ORDER BY " + NaturalCodeOrder;
        return await db.QueryAsync<ProjectLookupDto>(sql, param);
    }

    public async Task<PagedResult<ProjectDto>> GetPagedAsync(ProjectAccessScope scope, int page, int pageSize, string? search = null, int? year = null, string? status = null, int? departmentId = null)
    {
        var hasSearch = !string.IsNullOrWhiteSpace(search);
        var hasStatus = !string.IsNullOrWhiteSpace(status);
        var conditions = new List<string>();
        if (hasSearch) conditions.Add("(p.Code LIKE @Search OR p.Name LIKE @Search)");
        if (year.HasValue) conditions.Add("YEAR(p.StartDate) = @Year");
        if (hasStatus) conditions.Add("p.Status = @Status");
        if (departmentId.HasValue) conditions.Add("p.DepartmentId = @DepartmentId");

        var (scopeClause, scopeParam) = BuildScopeFilter(scope);
        if (!string.IsNullOrEmpty(scopeClause)) conditions.Add(scopeClause);

        var where = conditions.Count > 0 ? " WHERE " + string.Join(" AND ", conditions) : "";
        var searchParam = hasSearch ? $"%{search!.Trim()}%" : null;

        var countSql = "SELECT COUNT(*) FROM Projects p" + where;
        var sql = SelectSql + where +
            " ORDER BY " + NaturalCodeOrder + " OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY";

        scopeParam.Add("Search", searchParam);
        scopeParam.Add("Year",   year);
        scopeParam.Add("Status", status);
        scopeParam.Add("DepartmentId", departmentId);
        scopeParam.Add("Skip",   (page - 1) * pageSize);
        scopeParam.Add("Take",   pageSize);

        int total = await db.ExecuteScalarAsync<int>(countSql, scopeParam);
        var rows = await db.QueryAsync<dynamic>(sql, scopeParam);
        int totalPages = (int)Math.Ceiling((double)total / pageSize);
        return new PagedResult<ProjectDto>(rows.Select(r => (ProjectDto)ToDto(r, null)), total, page, pageSize, Math.Max(1, totalPages));
    }

    public async Task<IEnumerable<int>> GetYearsAsync()
    {
        const string sql = "SELECT DISTINCT YEAR(StartDate) AS Y FROM Projects ORDER BY Y DESC";
        return await db.QueryAsync<int>(sql);
    }

    public async Task<ProjectDto?> GetByIdAsync(int id, ProjectAccessScope scope)
    {
        var (scopeClause, param) = BuildScopeFilter(scope);
        var scopeFragment = string.IsNullOrEmpty(scopeClause) ? "" : " AND " + scopeClause;
        var sql = SelectSql + " WHERE p.Id = @Id" + scopeFragment;
        param.Add("Id", id);
        var row = await db.QueryFirstOrDefaultAsync<dynamic>(sql, param);
        if (row is null) return null;

        var schedules  = await LoadSchedulesAsync(id);
        var assistants = await LoadAssistantsAsync(id);
        return ToDto(row, schedules, assistants);
    }

    /// <summary>它部門協助同仁（含已離職者，以便管理者看得到並移除）</summary>
    private async Task<IReadOnlyList<ProjectAssistantDto>> LoadAssistantsAsync(int projectId)
    {
        const string sql = """
            SELECT u.Id AS UserId, u.Name, d.Name AS DepartmentName, u.Status
            FROM ProjectAssistants pa
            INNER JOIN Users u ON u.Id = pa.UserId
            LEFT JOIN Departments d ON d.Id = u.DepartmentId
            WHERE pa.ProjectId = @ProjectId
            ORDER BY d.Name, u.Name
        """;
        var rows = await db.QueryAsync<ProjectAssistantDto>(sql, new { ProjectId = projectId });
        return rows.ToList();
    }

    private async Task<IReadOnlyList<ProjectPaymentScheduleDto>> LoadSchedulesAsync(int projectId)
    {
        const string sql = """
            SELECT Id, PeriodNo, BillingDate, BillingAmount,
                   InvoiceDate, InvoiceAmount, DepositDate, DepositAmount,
                   DeductionNote
            FROM ProjectPaymentSchedules
            WHERE ProjectId = @ProjectId
            ORDER BY PeriodNo
        """;
        var rows = await db.QueryAsync<ProjectPaymentScheduleDto>(sql, new { ProjectId = projectId });
        return rows.ToList();
    }

    private static ProjectDto ToDto(dynamic row, IReadOnlyList<ProjectPaymentScheduleDto>? schedules = null, IReadOnlyList<ProjectAssistantDto>? assistants = null) => new(
        (int)row.Id,
        (string)row.Code,
        (string)row.Name,
        (string)row.Status,
        (DateTime)row.StartDate,
        (DateTime?)row.EndDate,
        (int)row.DepartmentId,
        (string?)row.DepartmentName,
        (decimal?)row.ReceivedAmount,
        (decimal?)row.ContractAmount,
        (decimal?)row.BusinessAmount,
        (decimal?)row.RemainingAmount,
        (string?)row.GoogleDriveUrl,
        (DateTime)row.CreatedAt,
        schedules ?? [],
        (DateTime?)row.AccountingCloseDate,
        assistants ?? []);
}
