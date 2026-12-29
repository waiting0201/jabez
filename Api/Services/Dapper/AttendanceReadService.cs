using Dapper;
using Jabez.Api.Common;
using Jabez.Api.Models.Dtos;
using Jabez.Api.Services;
using System.Data;
using System.Text;

namespace Jabez.Api.Services.Dapper;

public sealed class AttendanceReadService(IDbConnection db) : IAttendanceReadService
{
    /// <summary>
    /// 列表 SQL：以 INNER JOIN Users 確保部門 scope 過濾穩定（離職員工 / 已刪除使用者不會出現）。
    /// 部門 scope 透過 BuildDeptScopeFilter 加入 WHERE 鏈。
    ///
    /// 刻意不 JOIN LeaveRequests：請假改由 ListApprovedLeavesInRangeAsync 撈出、
    /// 經 AttendanceLeaveMerger 逐日展開後在 C# 端合併（同日多張假單在 SQL 端 JOIN 會產生重複列）。
    /// </summary>
    private const string ListSql = """
        SELECT a.Id, a.UserId, u.Name AS UserName, a.RecordDate,
               a.ClockInTime, a.ClockInLatitude, a.ClockInLongitude,
               a.ClockOutTime, a.ClockOutLatitude, a.ClockOutLongitude,
               a.IsClockInAuto, a.IsClockOutAuto,
               a.OvertimeStartTime, a.OvertimeStartLatitude, a.OvertimeStartLongitude,
               a.OvertimeEndTime, a.OvertimeEndLatitude, a.OvertimeEndLongitude,
               a.OvertimeRequestId, a.CreatedAt, a.IsBusinessTrip, a.BusinessTripLocation, a.Remark,
               a.IsManuallyAdjusted, a.LastAdjustedAt, adj.Name AS AdjustedByName,
               a.IsLate, a.IsEarlyLeave, a.LateReason, a.ClockOutReason,
               otr.RequestKind AS OvertimeRequestKind,
               otr.ApprovalStatus AS OtStatus, otr.EstimatedHours AS OtEstimatedHours, otr.SettledHours AS OtSettledHours,
               otr.ExtraRecognition AS OtRecognition, otr.RecognizedHours AS OtRecognizedHours,
               otr.RecognitionSupervisor AS OtRecognitionSupervisor, otr.RecognitionReason AS OtRecognitionReason,
               otr.RecognitionHandledByName AS OtRecognitionHandledByName, otr.RecognitionHandledAt AS OtRecognitionHandledAt,
               dayOt.ApprovalStatus AS DayOtStatus
        FROM AttendanceRecords a
        INNER JOIN Users u ON a.UserId = u.Id
        LEFT JOIN Users adj ON a.LastAdjustedById = adj.Id
        LEFT JOIN OvertimeRequests otr ON a.OvertimeRequestId = otr.Id
        -- 當日加班單狀態（2026-11，「有加班打卡但無已核准加班單＝不計時數」提示用）：
        -- 未綁定時比照 OvertimeSettlementService.FindForRecordAsync 以同人同日找；已核准優先
        OUTER APPLY (
            SELECT TOP 1 o.ApprovalStatus
            FROM OvertimeRequests o
            WHERE o.EmployeeId = a.UserId
              AND o.OvertimeDate >= a.RecordDate AND o.OvertimeDate < DATEADD(day, 1, a.RecordDate)
              AND o.ApprovalStatus IN ('approved', 'pending', 'returned')
            ORDER BY CASE o.ApprovalStatus WHEN 'approved' THEN 0 ELSE 1 END
        ) dayOt
        """;

    /// <summary>
    /// 依 scope 產生「員工部門」過濾片段（前綴 " AND "）。
    /// SeeAll → 空字串；AllowedIds 為空 → " AND 1=0"；否則 " AND u.DepartmentId IN @AllowedDeptIds"
    /// </summary>
    private static string BuildDeptScopeFilter(ProjectAccessScope scope, DynamicParameters parameters)
    {
        if (scope.SeeAll) return "";
        if (scope.AllowedDepartmentIds.Count == 0) return " AND 1=0";
        parameters.Add("AllowedDeptIds", scope.AllowedDepartmentIds);
        return " AND u.DepartmentId IN @AllowedDeptIds";
    }

    public async Task<IReadOnlyList<AttendanceRecordDto>> ListInRangeAsync(
        ProjectAccessScope scope, Guid? employeeId, DateOnly dateFrom, DateOnly dateTo)
    {
        var where = new StringBuilder();
        var parameters = new DynamicParameters();

        where.Append(BuildDeptScopeFilter(scope, parameters));

        if (employeeId.HasValue)
        {
            where.Append(" AND a.UserId = @EmployeeId");
            parameters.Add("EmployeeId", employeeId.Value);
        }

        // a.RecordDate 為 DATE 型別，inclusive 兩端皆可
        where.Append(" AND a.RecordDate >= @DateFrom AND a.RecordDate <= @DateTo");
        parameters.Add("DateFrom", dateFrom.ToDateTime(TimeOnly.MinValue));
        parameters.Add("DateTo",   dateTo.ToDateTime(TimeOnly.MinValue));

        var sql = ListSql + " WHERE 1=1" + where;
        var rows = await db.QueryAsync<dynamic>(sql, parameters);
        return [.. rows.Select(MapListRow)];
    }

    public async Task<IReadOnlyList<AttendanceLeaveSourceRow>> ListApprovedLeavesInRangeAsync(
        ProjectAccessScope scope, Guid? employeeId, DateOnly dateFrom, DateOnly dateTo)
    {
        var where = new StringBuilder();
        var parameters = new DynamicParameters();

        where.Append(BuildDeptScopeFilter(scope, parameters));

        if (employeeId.HasValue)
        {
            where.Append(" AND lr.EmployeeId = @EmployeeId");
            parameters.Add("EmployeeId", employeeId.Value);
        }

        parameters.Add("DateFrom", dateFrom.ToDateTime(TimeOnly.MinValue));
        parameters.Add("DateTo",   dateTo.ToDateTime(TimeOnly.MinValue));

        // 刻意不在此排除銷假：銷假是逐日的，整張單層級過濾會把「部分銷假」的其餘日子一併誤刪。
        // 全數銷完的單其 ApprovalStatus 已被 LeaveRevocationService.ApplyAsync 改為 'cancelled'，
        // 故 approved 過濾天然排除；逐日排除由 ListApprovedRevokedDatesAsync 負責。
        var sql = """
            SELECT lr.Id, lr.EmployeeId AS UserId, u.Name AS UserName,
                   lr.LeaveType, lr.StartDate, lr.EndDate,
                   u.IsShiftWorker
            FROM   LeaveRequests lr
            INNER JOIN Users u ON lr.EmployeeId = u.Id
            WHERE  lr.ApprovalStatus = 'approved'
              AND  CAST(lr.StartDate AS DATE) <= @DateTo
              AND  CAST(lr.EndDate   AS DATE) >= @DateFrom
            """ + where;

        var rows = await db.QueryAsync<AttendanceLeaveSourceRow>(sql, parameters);
        return [.. rows];
    }

    public async Task<IReadOnlyList<LeaveRevokedDateRow>> ListApprovedRevokedDatesAsync(
        IReadOnlyCollection<int> leaveRequestIds)
    {
        // Dapper 展開空清單會產生 "IN ()" 語法錯誤 → 提前短路
        if (leaveRequestIds.Count == 0) return [];

        const string sql = """
            SELECT rv.LeaveRequestId, rvd.Date
            FROM   LeaveRevocationDates rvd
            JOIN   LeaveRevocations rv ON rv.Id = rvd.LeaveRevocationId
            WHERE  rv.ApprovalStatus = 'approved'
              AND  rv.LeaveRequestId IN @LeaveIds
            """;

        var rows = await db.QueryAsync<LeaveRevokedDateRow>(sql, new { LeaveIds = leaveRequestIds });
        return [.. rows];
    }

    public async Task<IReadOnlyList<AttendanceEmployeeRow>> ListClockingEmployeesAsync(
        ProjectAccessScope scope, Guid? employeeId, DateOnly dateFrom, DateOnly dateTo)
    {
        var where = new StringBuilder();
        var parameters = new DynamicParameters();

        where.Append(BuildDeptScopeFilter(scope, parameters));

        if (employeeId.HasValue)
        {
            where.Append(" AND u.Id = @EmployeeId");
            parameters.Add("EmployeeId", employeeId.Value);
        }

        parameters.Add("DateFrom", dateFrom.ToDateTime(TimeOnly.MinValue));
        parameters.Add("DateTo",   dateTo.ToDateTime(TimeOnly.MinValue));
        parameters.Add("ClockPermission", PermissionCodes.AttendancesWrite);

        // 以「持有 attendances:write」而非只看 Status 判定應出勤母體：
        // 未開通打卡權限的角色（顧問 / 外部人員）本來就不打卡，不該被算成缺勤。
        // 離職當日仍為最後上班日 → ResignDate >= @DateFrom 才納入（慣例同 AttendanceReminderReadService）。
        var sql = """
            SELECT u.Id AS UserId, u.Name AS UserName, u.IsShiftWorker, u.HireDate, u.ResignDate
            FROM   Users u
            WHERE  u.IsSuperAdmin = 0
              AND  u.Status = 'active'
              AND  (u.ResignDate IS NULL OR CAST(u.ResignDate AS DATE) >= @DateFrom)
              AND  (u.HireDate   IS NULL OR CAST(u.HireDate   AS DATE) <= @DateTo)
              AND  EXISTS (SELECT 1
                           FROM   UserRoles ur
                           JOIN   RolePermissions rp ON rp.RoleId = ur.RoleId
                           JOIN   Permissions p      ON p.Id = rp.PermissionId
                           WHERE  ur.UserId = u.Id AND p.Code = @ClockPermission)
            """ + where;

        var rows = await db.QueryAsync<AttendanceEmployeeRow>(sql, parameters);
        return [.. rows];
    }

    public async Task<TodayAttendanceDto?> GetTodayAsync(Guid userId)
    {
        const string sql = """
            SELECT Id, RecordDate,
                   ClockInTime,  ClockInLatitude,  ClockInLongitude,
                   ClockOutTime, ClockOutLatitude, ClockOutLongitude,
                   OvertimeStartTime, OvertimeStartLatitude, OvertimeStartLongitude,
                   OvertimeEndTime,   OvertimeEndLatitude,   OvertimeEndLongitude,
                   OvertimeRequestId, IsBusinessTrip, BusinessTripLocation
            FROM AttendanceRecords
            WHERE UserId = @UserId AND RecordDate = @Today
            """;
        var taipeiNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById("Asia/Taipei"));
        var row = await db.QueryFirstOrDefaultAsync<dynamic>(sql, new { UserId = userId, Today = taipeiNow.Date });
        return row is null ? null : MapTodayRow(row);
    }

    public async Task<IReadOnlyList<ProjectAllocationDto>> GetProjectAllocationsAsync(int attendanceRecordId)
    {
        const string sql = """
            SELECT al.ProjectId, p.Code AS ProjectCode, p.Name AS ProjectName, al.Percentage
            FROM AttendanceProjectAllocations al
            INNER JOIN Projects p ON p.Id = al.ProjectId
            WHERE al.AttendanceRecordId = @AttendanceRecordId
            ORDER BY al.SortOrder, al.Id
            """;
        var rows = await db.QueryAsync<ProjectAllocationDto>(sql, new { AttendanceRecordId = attendanceRecordId });
        return [.. rows];
    }

    public async Task<TodayAttendanceDto?> GetOpenOvertimeOnAsync(Guid userId, DateTime day)
    {
        const string sql = """
            SELECT Id, RecordDate,
                   ClockInTime,  ClockInLatitude,  ClockInLongitude,
                   ClockOutTime, ClockOutLatitude, ClockOutLongitude,
                   OvertimeStartTime, OvertimeStartLatitude, OvertimeStartLongitude,
                   OvertimeEndTime,   OvertimeEndLatitude,   OvertimeEndLongitude,
                   OvertimeRequestId, IsBusinessTrip, BusinessTripLocation
            FROM AttendanceRecords
            WHERE UserId = @UserId AND RecordDate = @Day
              AND OvertimeStartTime IS NOT NULL AND OvertimeEndTime IS NULL
            """;
        var row = await db.QueryFirstOrDefaultAsync<dynamic>(sql, new { UserId = userId, Day = day.Date });
        return row is null ? null : MapTodayRow(row);
    }

    public async Task<ActiveLeaveDto?> GetActiveLeaveAtAsync(Guid userId, DateTime when)
    {
        // 該日已核准銷假 → 放行打卡（共用 LeaveRevocationService.NotRevokedClause，避免規則分岔）
        var sql = $"""
            SELECT TOP 1 lr.Id, lr.LeaveType, lr.StartDate, lr.EndDate
            FROM   LeaveRequests lr
            WHERE  lr.EmployeeId = @UserId
              AND  lr.ApprovalStatus = 'approved'
              AND  lr.StartDate <= @When
              AND  @When < lr.EndDate
              AND  {LeaveRevocationService.NotRevokedClause("lr", "CAST(@When AS DATE)")}
            ORDER BY lr.StartDate ASC
            """;
        var row = await db.QueryFirstOrDefaultAsync<dynamic>(sql, new { UserId = userId, When = when });
        return row is null ? null : MapActiveLeaveRow(row);
    }

    public async Task<IReadOnlyList<ActiveLeaveDto>> GetLeavesOnDateAsync(Guid userId, DateOnly date)
    {
        // 該日已核准銷假 → 該日不再算請假（休假日免下班卡的判定同步排除）
        var sql = $"""
            SELECT lr.Id, lr.LeaveType, lr.StartDate, lr.EndDate
            FROM   LeaveRequests lr
            WHERE  lr.EmployeeId = @UserId
              AND  lr.ApprovalStatus = 'approved'
              AND  lr.StartDate <  @NextDay
              AND  lr.EndDate   >  @DayStart
              AND  {LeaveRevocationService.NotRevokedClause("lr", "CAST(@DayStart AS DATE)")}
            ORDER BY lr.StartDate ASC
            """;
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var nextDay  = dayStart.AddDays(1);
        var rows = await db.QueryAsync<dynamic>(sql, new { UserId = userId, DayStart = dayStart, NextDay = nextDay });
        return rows.Select(MapActiveLeaveRow).ToList();
    }

    /// <summary>打卡列 → DTO。請假欄位一律留 null，由 AttendanceLeaveMerger 事後以 with { } 補上。</summary>
    private static AttendanceRecordDto MapListRow(dynamic row) =>
        new(
            (int?)row.Id,
            (Guid)row.UserId,
            (string?)row.UserName ?? "—",
            (DateTime)row.RecordDate,
            (DateTime?)row.ClockInTime,
            (double?)row.ClockInLatitude,
            (double?)row.ClockInLongitude,
            (DateTime?)row.ClockOutTime,
            (double?)row.ClockOutLatitude,
            (double?)row.ClockOutLongitude,
            (bool)row.IsClockOutAuto,
            (DateTime?)row.OvertimeStartTime,
            (double?)row.OvertimeStartLatitude,
            (double?)row.OvertimeStartLongitude,
            (DateTime?)row.OvertimeEndTime,
            (double?)row.OvertimeEndLatitude,
            (double?)row.OvertimeEndLongitude,
            (int?)row.OvertimeRequestId,
            (DateTime?)row.CreatedAt,
            null,   // LeaveType
            null,   // LeaveStartDate
            null,   // LeaveEndDate
            // 具名參數跳過 LeaveHours / Leaves（由 AttendanceLeaveMerger 事後以 with { } 補上）
            IsBusinessTrip: (bool)row.IsBusinessTrip,
            BusinessTripLocation: (string?)row.BusinessTripLocation,
            Remark:         (string?)row.Remark,
            IsClockInAuto:  (bool)row.IsClockInAuto,
            IsManuallyAdjusted: (bool)row.IsManuallyAdjusted,
            AdjustedByName:     (string?)row.AdjustedByName,
            AdjustedAt:         (DateTime?)row.LastAdjustedAt,
            IsLate:             (bool)row.IsLate,
            IsEarlyLeave:       (bool)row.IsEarlyLeave,
            LateReason:         (string?)row.LateReason,
            ClockOutReason:     (string?)row.ClockOutReason,
            OvertimeRequestKind: (string?)row.OvertimeRequestKind,
            OvertimeExcess:      MapOvertimeExcess(row),
            // 參數先轉成具體型別再呼叫：對 dynamic 引數的呼叫結果仍是 dynamic，執行期取不到 tuple 的欄位名稱
            OvertimeHours:          MapOvertimeHours((DateTime?)row.OvertimeStartTime, (DateTime?)row.OvertimeEndTime,
                                                     (string?)row.OtStatus, (decimal?)row.OtSettledHours).Hours,
            IsOvertimeHoursSettled: MapOvertimeHours((DateTime?)row.OvertimeStartTime, (DateTime?)row.OvertimeEndTime,
                                                     (string?)row.OtStatus, (decimal?)row.OtSettledHours).Settled,
            OvertimeRequestStatus:  MapOvertimeRequestStatus((string?)row.OtStatus, (string?)row.DayOtStatus));
            // RowKind / ExpectedStart / ExpectedEnd 由 AttendanceLeaveMerger 事後以 with { } 補上

    /// <summary>
    /// 「加班時數」欄（2026-11）：已核准且已結算的加班單取 SettledHours（給付基準，與加班報表一致）；
    /// 其餘（舊制單 / 無連結加班單 / 尚未核准）取打卡起訖時數，捨入規則共用 <see cref="OvertimeSettlement.PunchedHours"/>。
    /// </summary>
    private static (decimal? Hours, bool Settled) MapOvertimeHours(
        DateTime? start, DateTime? end, string? otStatus, decimal? otSettledHours)
    {
        if (start is null || end is null) return (null, false);

        if (otStatus == "approved" && otSettledHours is { } settled)
            return (settled, true);
        return (OvertimeSettlement.PunchedHours(start, end), false);
    }

    /// <summary>
    /// 當日加班單狀態（2026-11）：綁定的加班單已核准、或同人同日有已核准單 → approved；
    /// 只有簽核中 / 退回修改中的單 → pending；都沒有 → null。
    /// 加班時數（加班費 / 補休 / 補休總表）只認已核准的加班單，故有加班起訖而非 approved 時前端提示「不計時數」。
    /// </summary>
    private static string? MapOvertimeRequestStatus(string? linkedStatus, string? dayStatus)
    {
        if (linkedStatus == "approved" || dayStatus == "approved") return "approved";
        if (linkedStatus is "pending" or "returned" || dayStatus is "pending" or "returned") return "pending";
        return null;
    }

    /// <summary>
    /// 加班超時的**候選**（2026-11）：新制已核准單、起訖齊全，且「未扣正常上班時段的打卡時數 &gt; 申請時數」或已有認定結果。
    /// 這裡拿不到日別，PunchedHours / RecognizableHours 先填粗估值，由 AttendanceHandler 以
    /// OvertimeSettlementService.EvaluateExcessAsync 精算後覆寫（不成立的候選會被拿掉）。
    /// </summary>
    private static AttendanceOvertimeExcessDto? MapOvertimeExcess(dynamic row)
    {
        if ((int?)row.OvertimeRequestId is not { } otId) return null;
        if ((string?)row.OtStatus != "approved" || (decimal?)row.OtSettledHours is null) return null;

        var start = (DateTime?)row.OvertimeStartTime;
        var end   = (DateTime?)row.OvertimeEndTime;
        if (start is null || end is null) return null;

        var approved = (decimal)row.OtEstimatedHours;
        var decision = (string?)row.OtRecognition;
        var rough    = OvertimeSettlement.PunchedHours(start, end);
        if (decision is null && rough <= approved) return null;

        return new AttendanceOvertimeExcessDto(
            otId, approved, rough, rough, decision,
            (decimal?)row.OtRecognizedHours,
            (string?)row.OtRecognitionSupervisor,
            (string?)row.OtRecognitionReason,
            (string?)row.OtRecognitionHandledByName,
            (DateTime?)row.OtRecognitionHandledAt);
    }

    private static TodayAttendanceDto MapTodayRow(dynamic row) =>
        new(
            (int)row.Id,
            (DateTime)row.RecordDate,
            (DateTime?)row.ClockInTime,
            (double?)row.ClockInLatitude,
            (double?)row.ClockInLongitude,
            (DateTime?)row.ClockOutTime,
            (double?)row.ClockOutLatitude,
            (double?)row.ClockOutLongitude,
            (DateTime?)row.OvertimeStartTime,
            (double?)row.OvertimeStartLatitude,
            (double?)row.OvertimeStartLongitude,
            (DateTime?)row.OvertimeEndTime,
            (double?)row.OvertimeEndLatitude,
            (double?)row.OvertimeEndLongitude,
            (int?)row.OvertimeRequestId,
            Array.Empty<ActiveLeaveDto>(),
            IsBusinessTrip: (bool)row.IsBusinessTrip,
            BusinessTripLocation: (string?)row.BusinessTripLocation);

    private static ActiveLeaveDto MapActiveLeaveRow(dynamic row) =>
        new(
            (int)row.Id,
            (string)row.LeaveType,
            (DateTime)row.StartDate,
            (DateTime)row.EndDate);
}
