using System.Data;
using Dapper;
using Jabez.Api.Common;
using Jabez.Api.Models.Dtos;

namespace Jabez.Api.Services.Dapper;

public sealed class AttendanceReminderReadService(IDbConnection db)
    : IAttendanceReminderReadService
{
    // 只推給「需要打卡的人」＝ 持有 attendances:write。
    // 約聘 / 顧問等未開通打卡權限的角色本來就不打卡，不該收到上下班提醒
    // （判準同 AttendanceReadService.ListClockingEmployeesAsync 的缺勤母體與登入自動補卡）。
    // 申請 / 簽核通知走另一條路，不受此過濾影響。
    private const string ClockPermissionFilter = """
          AND  EXISTS (SELECT 1
                       FROM   UserRoles ur
                       JOIN   RolePermissions rp ON rp.RoleId = ur.RoleId
                       JOIN   Permissions p      ON p.Id = rp.PermissionId
                       WHERE  ur.UserId = u.Id AND p.Code = @ClockPermission)
        """;

    // 「設有有效的自訂上下班時段」—— 與 ClockProfile.For 的判準一致（兩者皆可解析且下班晚於上班），
    // 讓新制整批上班提醒的排除名單與個人化名單剛好互補，不會有人兩邊都拿不到。
    private const string HasCustomHours = """
        (TRY_CAST(u.CustomWorkStartTime AS time) IS NOT NULL
         AND TRY_CAST(u.CustomWorkEndTime AS time) > TRY_CAST(u.CustomWorkStartTime AS time))
        """;

    public async Task<IReadOnlyList<AttendanceReminderRecipientDto>> GetRecipientsAsync(
        DateTime targetTime, string type, bool shiftWorkersOnly = false, CancellationToken ct = default,
        bool excludeCustomHours = false)
    {
        // 白名單保護：只接受固定字串，避免 SQL injection
        var clockColumn = type switch
        {
            "clockIn"  => "ClockInTime",
            "clockOut" => "ClockOutTime",
            _ => throw new ArgumentException("type 必須為 clockIn 或 clockOut", nameof(type))
        };

        // 六日只提醒排班制員工（賣店 / 營業所照常營業）
        var shiftWorkerFilter = shiftWorkersOnly ? "AND u.IsShiftWorker = 1" : "";
        // 新制：自訂上下班時段者改走個人化上班提醒
        var customHoursFilter = excludeCustomHours ? $"AND NOT {HasCustomHours}" : "";

        // 請假覆蓋判斷：用「請假是否覆蓋目標時刻」而非「請假日期是否含今日」，
        // 否則小時制請假（例如下午 13:00-17:00 病假）在上午打卡提醒時會被誤排除。
        // ResignDate 與已打卡判斷仍按日期切（一日一筆 AttendanceRecord、一個 ResignDate 邊界）。
        var sql = $"""
            SELECT u.Id AS UserId, u.LineUserId, u.Name AS UserName
            FROM   Users u
            WHERE  u.LineUserId IS NOT NULL
              AND  u.LineUserId <> ''
              AND  u.IsSuperAdmin = 0
              AND  u.Status = 'active'
              {shiftWorkerFilter}
              {customHoursFilter}
              {ClockPermissionFilter}
              -- ResignDate >= 今天 → 仍在職（離職當日 = 最後上班日，與 PayrollReadService 相同慣例）
              AND  (u.ResignDate IS NULL OR CAST(u.ResignDate AS DATE) >= CAST(@TargetTime AS DATE))
              -- 今日已打該類型卡 → 排除
              AND  NOT EXISTS (
                    SELECT 1 FROM AttendanceRecords a
                    WHERE  a.UserId = u.Id
                      AND  CAST(a.RecordDate AS DATE) = CAST(@TargetTime AS DATE)
                      AND  a.{clockColumn} IS NOT NULL
                   )
              -- 請假涵蓋目標時刻 → 排除
              AND  NOT EXISTS (
                    SELECT 1 FROM LeaveRequests lr
                    WHERE  lr.EmployeeId = u.Id
                      AND  lr.ApprovalStatus = 'approved'
                      AND  lr.StartDate <= @TargetTime
                      AND  lr.EndDate   >= @TargetTime
                      -- 該日已核准銷假 → 恢復推播提醒
                      AND  NOT EXISTS (
                            SELECT 1 FROM LeaveRevocationDates rvd
                            JOIN LeaveRevocations rv ON rv.Id = rvd.LeaveRevocationId
                            WHERE rv.LeaveRequestId = lr.Id
                              AND rv.ApprovalStatus = 'approved'
                              AND rvd.Date = CAST(@TargetTime AS DATE))
                   )
            """;

        var cmd = new CommandDefinition(
            sql,
            new { TargetTime = targetTime, ClockPermission = PermissionCodes.AttendancesWrite },
            cancellationToken: ct);
        var rows = await db.QueryAsync<AttendanceReminderRecipientDto>(cmd);
        return rows.ToList();
    }

    public async Task<IReadOnlyList<AttendanceReminderClockOutCandidateDto>> GetClockOutCandidatesAsync(
        DateTime today, CancellationToken ct = default)
    {
        // 與舊制收件人 SQL 的關鍵差別：**把 ClockInTime 的值撈出來**。
        // 新制的下班提醒時點是「實際上班打卡 ＋ 9 小時 − 2 分」，沒有這個值就算不出來。
        // 當日請假另以第二支查詢撈出，應下班時間的規則一律由 ClockDayRule 判斷、不下放到 SQL。
        var sql = $@"
            SELECT u.Id AS UserId, u.LineUserId, u.Name AS UserName, a.ClockInTime,
                   u.CustomWorkStartTime, u.CustomWorkEndTime
            FROM   Users u
            JOIN   AttendanceRecords a
                   ON a.UserId = u.Id AND CAST(a.RecordDate AS DATE) = @Today
            WHERE  u.LineUserId IS NOT NULL
              AND  u.LineUserId <> ''
              AND  u.IsSuperAdmin = 0
              AND  u.Status = 'active'
              AND  (u.ResignDate IS NULL OR CAST(u.ResignDate AS DATE) >= @Today)
              AND  a.ClockInTime  IS NOT NULL
              AND  a.ClockOutTime IS NULL
              {ClockPermissionFilter}";

        var cmd = new CommandDefinition(
            sql,
            new { Today = today.Date, ClockPermission = PermissionCodes.AttendancesWrite },
            cancellationToken: ct);
        var rows = (await db.QueryAsync<AttendanceReminderClockOutCandidateDto>(cmd)).ToList();
        if (rows.Count == 0) return rows;

        var leaveSql = $"""
            SELECT lr.EmployeeId, lr.Id, lr.LeaveType, lr.StartDate, lr.EndDate
            FROM   LeaveRequests lr
            WHERE  lr.ApprovalStatus = 'approved'
              AND  lr.StartDate < @Tomorrow
              AND  lr.EndDate   > @Today
              AND  {LeaveRevocationService.NotRevokedClause("lr", "CAST(@Today AS DATE)")}
            """;
        var leaves = (await db.QueryAsync<(Guid EmployeeId, int Id, string LeaveType, DateTime StartDate, DateTime EndDate)>(
                new CommandDefinition(leaveSql, new { Today = today.Date, Tomorrow = today.Date.AddDays(1) }, cancellationToken: ct)))
            .ToLookup(l => l.EmployeeId, l => new ActiveLeaveDto(l.Id, l.LeaveType, l.StartDate, l.EndDate));

        return [.. rows.Select(r => r with { Leaves = [.. leaves[r.UserId]] })];
    }

    public async Task<IReadOnlyList<AttendanceReminderCustomRecipientDto>> GetCustomClockInRecipientsAsync(
        DateTime today, CancellationToken ct = default)
    {
        // 條件同 GetRecipientsAsync（clockIn），差別在請假排除有兩條：
        //   (1) 請假覆蓋「各人的上班時刻」（今日日期 ＋ CustomWorkStartTime）—— 全天假、跨上班時刻的小時假
        //   (2) 當日有上午半天假（假最晚於新制上班時刻 09:00 開始、13:00 前結束，
        //       與打卡端 ClockDayRule 的「一上班就請的假」相近；中段小時假不算，照常收上班提醒）——
        //       補休的上午時段固定存 09:00–13:00，08:30 上班者在 08:30 時「還沒被假覆蓋」，
        //       只靠 (1) 會在人還在休假時推一則上班提醒。這些人改收 12:55 交接提醒，比照一般同仁新制。
        var sql = $"""
            SELECT u.Id AS UserId, u.LineUserId, u.Name AS UserName,
                   u.CustomWorkStartTime, u.CustomWorkEndTime
            FROM   Users u
            CROSS APPLY (SELECT DATEADD(minute,
                                DATEDIFF(minute, CAST('00:00' AS time), TRY_CAST(u.CustomWorkStartTime AS time)),
                                CAST(@Today AS datetime2)) AS StartAt) t
            WHERE  u.LineUserId IS NOT NULL
              AND  u.LineUserId <> ''
              AND  u.IsSuperAdmin = 0
              AND  u.Status = 'active'
              AND  {HasCustomHours}
              {ClockPermissionFilter}
              AND  (u.ResignDate IS NULL OR CAST(u.ResignDate AS DATE) >= @Today)
              AND  NOT EXISTS (
                    SELECT 1 FROM AttendanceRecords a
                    WHERE  a.UserId = u.Id
                      AND  CAST(a.RecordDate AS DATE) = @Today
                      AND  a.ClockInTime IS NOT NULL
                   )
              AND  NOT EXISTS (
                    SELECT 1 FROM LeaveRequests lr
                    WHERE  lr.EmployeeId = u.Id
                      AND  lr.ApprovalStatus = 'approved'
                      AND  (   (lr.StartDate <= t.StartAt AND lr.EndDate >= t.StartAt)
                            OR (lr.StartDate <= @MorningStart
                                AND lr.EndDate > @Today AND lr.EndDate <= @Boundary))
                      AND  NOT EXISTS (
                            SELECT 1 FROM LeaveRevocationDates rvd
                            JOIN LeaveRevocations rv ON rv.Id = rvd.LeaveRevocationId
                            WHERE rv.LeaveRequestId = lr.Id
                              AND rv.ApprovalStatus = 'approved'
                              AND rvd.Date = @Today)
                   )
            """;

        var cmd = new CommandDefinition(
            sql,
            new
            {
                Today        = today.Date,
                MorningStart = today.Date.Add(WorkdayHours.Flexible.Start.ToTimeSpan()),
                Boundary     = today.Date.Add(WorkdayHours.Flexible.HalfDayPmStart.ToTimeSpan()),
                ClockPermission = PermissionCodes.AttendancesWrite,
            },
            cancellationToken: ct);
        var rows = await db.QueryAsync<AttendanceReminderCustomRecipientDto>(cmd);
        return rows.ToList();
    }

    public async Task<IReadOnlyList<Guid>> GetAlreadyPushedUserIdsAsync(
        DateTime today, string reminderType, CancellationToken ct = default)
    {
        const string sql = @"
            SELECT DISTINCT UserId
            FROM   AttendanceReminderLogs
            WHERE  UserId IS NOT NULL
              AND  Status IN ('success', 'failure')
              AND  ReminderType = @Type
              -- 刻意不用 CAST(TickedAtTaipei AS DATE) = @Today：CAST 會讓既有索引
              -- IX_AttendanceReminderLogs_TickedAtTaipei_Status_Type 無法 seek。
              -- 這支查詢在提醒時段是每分鐘一次，紀錄表又只增不減，寫成半開區間才不會隨時間變慢。
              AND  TickedAtTaipei >= @Today
              AND  TickedAtTaipei <  @Tomorrow";

        var cmd = new CommandDefinition(
            sql,
            new { Today = today.Date, Tomorrow = today.Date.AddDays(1), Type = reminderType },
            cancellationToken: ct);
        var rows = await db.QueryAsync<Guid>(cmd);
        return rows.ToList();
    }

    public async Task<IReadOnlyList<AttendanceReminderRecipientDto>> GetHalfDayLeaveRecipientsAsync(
        DateTime today, string segment, DateTime boundary, CancellationToken ct = default)
    {
        // am ＝ 假在分界前結束（下午才上班）；pm ＝ 假從分界起算（下午開始休）
        var segmentClause = segment == "am"
            ? "lr.EndDate > @Today AND lr.EndDate <= @Boundary"
            : "lr.StartDate >= @Boundary AND lr.StartDate < DATEADD(day, 1, @Today)";

        var sql = $@"
            SELECT u.Id AS UserId, u.LineUserId, u.Name AS UserName
            FROM   Users u
            WHERE  u.LineUserId IS NOT NULL
              AND  u.LineUserId <> ''
              AND  u.IsSuperAdmin = 0
              AND  u.Status = 'active'
              AND  (u.ResignDate IS NULL OR CAST(u.ResignDate AS DATE) >= @Today)
              {ClockPermissionFilter}
              AND  EXISTS (
                    SELECT 1 FROM LeaveRequests lr
                    WHERE  lr.EmployeeId = u.Id
                      AND  lr.ApprovalStatus = 'approved'
                      AND  CAST(lr.StartDate AS DATE) <= @Today
                      AND  {segmentClause}
                      AND  NOT EXISTS (
                            SELECT 1 FROM LeaveRevocationDates rvd
                            JOIN LeaveRevocations rv ON rv.Id = rvd.LeaveRevocationId
                            WHERE rv.LeaveRequestId = lr.Id
                              AND rv.ApprovalStatus = 'approved'
                              AND rvd.Date = @Today)
                   )";

        var cmd = new CommandDefinition(
            sql,
            new { Today = today.Date, Boundary = boundary, ClockPermission = PermissionCodes.AttendancesWrite },
            cancellationToken: ct);
        var rows = await db.QueryAsync<AttendanceReminderRecipientDto>(cmd);
        return rows.ToList();
    }
}
