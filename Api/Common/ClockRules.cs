using Jabez.Api.Models.Dtos;

namespace Jabez.Api.Common;

/// <summary>下班打卡的三種情形，互斥且涵蓋全部（以應下班時間 T 為界）。</summary>
public enum ClockOutKind
{
    /// <summary>早退：`&lt; T`，必填原因（出差當日改為非必填）。</summary>
    Early,
    /// <summary>正常：`[T, T + 30 分]`，只需確認、不必填原因。</summary>
    Normal,
    /// <summary>逾時：`&gt; T + 30 分`，必填原因（出差當日改為非必填）。</summary>
    Overtime,
}

/// <summary>
/// 四週彈性工時的打卡規則（純函式、無 I/O，比照 <see cref="OvertimePayCalculator"/>）。
///
/// ⚠ **全部只在切換日之後生效**。切換日之前呼叫端不會走到這裡，舊制行為完全不變。
///
/// 規格 §2 / §5.1 的核心是「**實際打卡時刻**」與「**出勤起算時間**」是兩個值，混用會讓
/// 提醒時點與早退判定整組算錯：
/// <list type="bullet">
///   <item><b>實際打卡時刻</b>＝使用者按下按鈕的當下。用於下班提醒時點、應下班時間、早退／逾時判定。</item>
///   <item><b>出勤起算時間</b>＝衍生值，落在 08:30–09:30 內一律視為 09:00（早到不算加班）。用於工時／薪資換算。</item>
/// </list>
/// 系統**只保存實際打卡時刻一個值**，另一個以 <see cref="AttendanceStart"/> 推導，不新增第二個欄位。
/// </summary>
public static class ClockRules
{
    /// <summary>上班打卡鍵開放時刻（早於此不開放）。</summary>
    public static readonly TimeOnly ClockInOpenFrom = new(8, 30);

    /// <summary>
    /// 上班打卡的準時界線。**超過此刻仍可打卡**，只是記為遲到 ——
    /// 擋住不讓打卡會讓遲到的人整天沒有上班時間，反而更糟。
    /// </summary>
    public static readonly TimeOnly OnTimeUntil = new(9, 30);

    /// <summary>正常下班的容許帶（應下班時間 ～ ＋30 分，出勤 9～9.5 小時）。</summary>
    public const int NormalClockOutGraceMinutes = 30;

    /// <summary>
    /// 半天假 13:00 交接的容許帶（前後各 5 分鐘）。
    /// 下午請假者於此區間打**下班**卡、上午請假者於此區間打**上班**卡，皆視為準時。
    /// 同一個容許帶也用於「請假開始前 5 分鐘提前解鎖下班打卡鍵」（§5.1.4）。
    /// 2026-11-13：下班卡在假開始「後」同樣保留 5 分鐘（13:05 這一分鐘內仍可打），
    /// 前端 dashboard.ts 的 LEAVE_CLOCK_OUT_GRACE_MINUTES 須同步。
    /// </summary>
    public const int LeaveHandoverToleranceMinutes = 5;

    /// <summary>
    /// 出勤起算時間：落在「開放～準時界線」內一律視為當日上班時刻（早到不算加班），
    /// 超過則取實際打卡時刻。公司預設為 08:30–09:30 → 09:00；自訂時段者為 S−30 分～S+10 分 → S。
    /// </summary>
    public static DateTime AttendanceStart(DateTime actualClockIn, WorkdaySchedule schedule, ClockProfile? profile = null)
    {
        profile ??= ClockProfile.Company;
        var t = TimeOnly.FromDateTime(actualClockIn);
        return t >= profile.OpenFrom && t <= profile.OnTimeUntil
            ? actualClockIn.Date.Add((profile.FixedStart ?? schedule.Start).ToTimeSpan())
            : actualClockIn;
    }
}

/// <summary>
/// 某人某天的打卡判定（遲到界線／應下班時間／早退界線／下班三態）的**單一真相**，純函式。
/// 由「當日適用時段＋個人打卡參數＋當日已核准請假」建立，打卡端、首頁、下班提醒、登入自動補下班卡共用。
///
/// 請假對判定的影響（2026-12-16，原本凡是上午有假一律「應下班＝上班打卡＋4 小時」，且下午請假不影響早退）：
/// <list type="bullet">
///   <item><b>一上班就請的假</b>（半天上午假、09:00 起的小時假）→ 遲到界線為「該回來的時刻 ＋5 分」；
///     半天假的應下班＝上班打卡 ＋4 小時，小時假＝上班打卡 ＋「假結束到 18:00 剩下的工時」（跨午休則加回午休）。</item>
///   <item><b>請到下班的假</b>（半天下午假、蓋到應下班時間的小時假）→ 應下班＝假開始的時刻，
///     提前 5 分鐘內離開不算早退；小時假從午休中或午休結束時起，12:30 起離開即不算早退。</item>
///   <item>中段小時假（回來後還要上班）→ 不影響。</item>
/// </list>
/// 自訂上下班時段者的應下班一律為固定時刻 E，只有「請到下班的假」會讓它提前。
/// </summary>
public sealed class ClockDayRule
{
    private readonly record struct Block(TimeOnly Start, TimeOnly End, bool StartIsHalfDay, bool EndIsHalfDay);

    private readonly WorkdaySchedule _sch;
    private readonly ClockProfile    _profile;
    private readonly List<Block>     _blocks;
    private readonly Block?          _leading;

    private ClockDayRule(WorkdaySchedule schedule, ClockProfile profile, List<Block> blocks)
    {
        _sch     = schedule;
        _profile = profile;
        _blocks  = blocks;

        var dayStart = Max(schedule.Start, profile.FixedStart ?? schedule.Start);
        foreach (var b in blocks)
            if (b.Start <= dayStart && b.End > dayStart && b.End < (profile.FixedEnd ?? schedule.End))
                _leading = b;
    }

    /// <param name="day">判定的日期（跨日假單裁到當日）</param>
    /// <param name="leaves">當日已核准且未銷假的請假</param>
    public static ClockDayRule Create(
        DateTime day, IEnumerable<ActiveLeaveDto> leaves, WorkdaySchedule schedule, ClockProfile? profile = null)
    {
        profile ??= ClockProfile.Company;
        day = day.Date;
        return Build(leaves.Select(l => ToBlock(day, l, schedule, profile)), schedule, profile);
    }

    /// <summary>
    /// 由已逐日展開的請假（<see cref="LeaveDayExpander"/> 產出、需為同一天）建立，供登入自動補下班卡使用。
    /// 一律套公司時段（補卡本來就不套自訂上下班時段）。
    /// </summary>
    public static ClockDayRule Create(IEnumerable<LeaveDay> dayLeaves, WorkdaySchedule schedule) =>
        Build(dayLeaves.Select(d => new Block(d.Start, d.End,
                StartIsHalfDay: d.Segment == LeaveDaySegments.Pm,
                EndIsHalfDay:   d.Segment == LeaveDaySegments.Am)),
            schedule, ClockProfile.Company);

    private static ClockDayRule Build(IEnumerable<Block> blocks, WorkdaySchedule schedule, ClockProfile profile)
    {
        var merged = new List<Block>();
        foreach (var b in blocks.Where(b => b.End > b.Start).OrderBy(b => b.Start).ThenBy(b => b.End))
        {
            // 相連或中間只隔午休的兩段假視為同一段（例：09:00–12:30 ＋ 13:30–18:00）
            if (merged.Count > 0 && schedule.NetHours(merged[^1].End, b.Start) == 0m)
            {
                if (b.End > merged[^1].End)
                    merged[^1] = merged[^1] with { End = b.End, EndIsHalfDay = b.EndIsHalfDay };
            }
            else merged.Add(b);
        }
        return new ClockDayRule(schedule, profile, merged);
    }

    /// <summary>
    /// 假單 → 當日時段。半天制假別存的是代表時刻（上午 09:00–13:00、下午 13:00–17:00），
    /// 故以 13:00 為界換成「上班起」「到下班」，自訂時段者則涵蓋到個人的 S / E。
    /// </summary>
    private static Block ToBlock(DateTime day, ActiveLeaveDto l, WorkdaySchedule sch, ClockProfile profile)
    {
        if (LeaveDayExpander.GetTimeUnit(l.LeaveType) == LeaveTimeUnit.HalfDay)
        {
            var boundary = sch.HalfDayPmStart.Hour;
            bool am = l.StartDate.Date < day || l.StartDate.Hour < boundary;
            bool pm = l.EndDate.Date   > day || l.EndDate.Hour   > boundary;
            if (am || pm)
                return new Block(
                    am ? Min(sch.Start, profile.FixedStart ?? sch.Start) : sch.HalfDayPmStart,
                    pm ? Max(sch.End,   profile.FixedEnd   ?? sch.End)   : sch.HalfDayAmEnd,
                    !am, !pm);
        }
        return new Block(
            l.StartDate.Date < day ? TimeOnly.MinValue : TimeOnly.FromDateTime(l.StartDate),
            l.EndDate.Date   > day ? TimeOnly.MaxValue : TimeOnly.FromDateTime(l.EndDate),
            false, false);
    }

    /// <summary>一上班就請假、晚點才來（不受「08:30 才開放打卡」限制）。</summary>
    public bool ArrivesAfterLeave => _leading is not null;

    /// <summary>假結束後該回來上班的時刻：小時假結束在午休中 → 午休結束；半天上午假固定 13:00。</summary>
    private TimeOnly ResumeAt(Block leading) =>
        !leading.EndIsHalfDay && leading.End >= _sch.LunchStart && leading.End < _sch.LunchEnd
            ? _sch.LunchEnd
            : leading.End;

    /// <summary>
    /// 遲到界線（超過即為遲到）：公司 09:30、自訂時段 S＋10 分；一上班就請假者為「該回來的時刻 ＋5 分」
    /// （半天上午假 13:05），但不早於原本的界線。
    /// </summary>
    public TimeOnly LateThreshold =>
        _leading is { } b
            ? Max(_profile.OnTimeUntil, ResumeAt(b).AddMinutes(ClockRules.LeaveHandoverToleranceMinutes))
            : _profile.OnTimeUntil;

    public bool IsLate(DateTime clockIn) => TimeOnly.FromDateTime(clockIn) > LateThreshold;

    /// <summary>應下班時間。公司預設＝上班打卡 ＋9 小時（含午休），請假的影響見類別說明。</summary>
    public DateTime ExpectedClockOut(DateTime clockIn)
    {
        var baseOut = BaseClockOut(clockIn);
        return Trailing(clockIn, baseOut) is { } t
            ? Later(clockIn, Earlier(baseOut, At(clockIn, t.Start)))
            : baseOut;
    }

    /// <summary>早於此刻離開才算早退。一般等於應下班時間；請到下班者往前留 5 分鐘交接。</summary>
    public DateTime EarlyLeaveBefore(DateTime clockIn)
    {
        var baseOut = BaseClockOut(clockIn);
        if (Trailing(clockIn, baseOut) is not { } t) return baseOut;

        // 小時假從午休中 / 午休結束時起 → 午休本來就不上班，12:30 即可離開；半天下午假固定 13:00
        var leaveAt = !t.StartIsHalfDay && t.Start > _sch.LunchStart && t.Start <= _sch.LunchEnd
            ? _sch.LunchStart
            : t.Start;
        return Earlier(baseOut, At(clockIn, leaveAt).AddMinutes(-ClockRules.LeaveHandoverToleranceMinutes));
    }

    /// <summary>正常下班帶終點，晚於此即逾時。</summary>
    public DateTime NormalClockOutUntil(DateTime clockIn) =>
        ExpectedClockOut(clockIn).AddMinutes(_profile.GraceMinutes);

    /// <summary>下班打卡三態，互斥且涵蓋全部：早於早退界線＝早退；晚於正常帶＝逾時；其餘正常。</summary>
    public ClockOutKind ResolveClockOutKind(DateTime clockIn, DateTime clockOut) =>
        clockOut < EarlyLeaveBefore(clockIn)      ? ClockOutKind.Early
        : clockOut <= NormalClockOutUntil(clockIn) ? ClockOutKind.Normal
                                                   : ClockOutKind.Overtime;

    /// <summary>
    /// 假從 13:00 起請到下班：12:55 已有「準備休假、記得打下班卡」推播，個人化下班提醒不再重複推。
    /// </summary>
    public bool ClockOutRemindedAtHandover(DateTime clockIn) =>
        Trailing(clockIn, BaseClockOut(clockIn))?.Start == _sch.HalfDayPmStart;

    /// <summary>尚未考慮「請到下班的假」的應下班時間。</summary>
    private DateTime BaseClockOut(DateTime clockIn)
    {
        if (_profile.FixedEnd is { } fixedEnd) return At(clockIn, fixedEnd);

        // 假開始前就先打了上班卡（早上有先來）→ 與一般人相同，＋9 小時
        bool arrivedBeforeLeave = _leading is { EndIsHalfDay: false } h && TimeOnly.FromDateTime(clockIn) < h.Start;
        if (_leading is not { } b || arrivedBeforeLeave)
            return clockIn.AddHours((double)_sch.ClockDayHours);

        // 交接容許帶內（前 5 分鐘）以實際打卡起算，更早則以該回來的時刻起算
        var resume = ResumeAt(b);
        var from   = clockIn >= At(clockIn, resume).AddMinutes(-ClockRules.LeaveHandoverToleranceMinutes)
            ? clockIn
            : At(clockIn, resume);

        if (b.EndIsHalfDay) return from.AddHours((double)WorkdaySchedule.HalfDayHours);

        // 假結束到 18:00 剩下的淨工時，從打卡起算；中間跨過午休再加回午休
        var fromTime = TimeOnly.FromDateTime(from);
        if (fromTime >= _sch.LunchStart && fromTime < _sch.LunchEnd && resume < _sch.LunchStart)
            from = At(clockIn, _sch.LunchEnd);
        var until = from.AddHours((double)_sch.NetHours(resume, _sch.End));
        return from < At(clockIn, _sch.LunchStart) && until > At(clockIn, _sch.LunchStart)
            ? until.AddHours((double)_sch.LunchHours)
            : until;
    }

    /// <summary>請到下班的那段假：晚於上班打卡開始，且蓋到 18:00（自訂時段 E）或本人的應下班時間。</summary>
    private Block? Trailing(DateTime clockIn, DateTime baseOut)
    {
        var dayEnd = Earlier(At(clockIn, _profile.FixedEnd ?? _sch.End), baseOut);
        foreach (var b in _blocks)
            if (b != _leading && At(clockIn, b.Start) >= clockIn && At(clockIn, b.End) >= dayEnd)
                return b;
        return null;
    }

    private static DateTime At(DateTime day, TimeOnly t) => day.Date.Add(t.ToTimeSpan());
    private static DateTime Earlier(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Later(DateTime a, DateTime b)   => a > b ? a : b;
    private static TimeOnly Min(TimeOnly a, TimeOnly b) => a < b ? a : b;
    private static TimeOnly Max(TimeOnly a, TimeOnly b) => a > b ? a : b;
}

/// <summary>
/// 個人打卡參數（開放時刻 / 準時界線 / 應下班 / 正常下班容許帶）的**單一真相**。
///
/// 絕大多數同仁走 <see cref="Company"/>（08:30 開放、09:30 準時、上班＋9h、容許 30 分）。
/// 賣店等在員工資料勾選「自訂上下班時段」者（<c>User.CustomWorkStartTime / CustomWorkEndTime</c>），
/// 由上班 S / 下班 E 兩個時刻推導全部參數，對應客戶給的兩組實例：
/// <code>
///   09:00–17:00 → 開放 08:30、準時 ≤ 09:10、提醒 08:58 / 16:58、正常下班 17:00–17:30
///   08:30–17:00 → 開放 08:00、準時 ≤ 08:40、提醒 08:28 / 16:58、正常下班 17:00–17:30
/// </code>
/// ⚠ 僅新制切換後生效（呼叫端只在 Flexible 分支使用）。
/// </summary>
public sealed record ClockProfile(
    TimeOnly  OpenFrom,
    TimeOnly  OnTimeUntil,
    TimeOnly? FixedStart,
    TimeOnly? FixedEnd,
    int       GraceMinutes)
{
    /// <summary>自訂時段：上班前幾分鐘開放打卡。</summary>
    public const int CustomOpenBeforeMinutes = 30;
    /// <summary>
    /// 自訂時段：上班後幾分鐘內仍算準時（含），期間打卡不記遲到、不必填原因。
    /// （2026-11-10 客戶要求由 2 分放寬為 10 分：賣店原本幾乎沒有緩衝）
    /// </summary>
    public const int CustomOnTimeGraceMinutes = 10;
    /// <summary>
    /// 自訂時段：正常下班容許帶（分），期間打卡不算逾時、不必填原因。
    /// （2026-11-10 客戶要求由 5 分放寬為 30 分，與公司預設一致：17:07 下班被要求填逾時原因）
    /// </summary>
    public const int CustomClockOutGraceMinutes = 30;

    /// <summary>
    /// 自訂時段的合法範圍。上下班提醒只在 <c>AttendanceReminderCron</c>（現值 <c>0 */1 23,0-13 * * *</c>
    /// ＝台北 07:00–21:59）內執行，超出範圍的時段會永遠收不到提醒，故於員工資料存檔時擋下。
    /// 上班最晚 12:00：須早於 13:00 半天假交接，「上午請假」的判定才有意義。
    /// ⚠ 改 cron 時要回頭確認此範圍；前端 user-form.html 的 input min / max 須同步。
    /// （2026-11-02 由 07:30–09:30 / 16:30–18:30 放寬：賣店有同仁的排班超出原範圍而無法存檔）
    /// </summary>
    public static readonly TimeOnly CustomStartEarliest = new(7, 0);
    public static readonly TimeOnly CustomStartLatest   = new(12, 0);
    public static readonly TimeOnly CustomEndEarliest   = new(15, 0);
    public static readonly TimeOnly CustomEndLatest     = new(22, 0);

    /// <summary>公司預設（現行新制規則）。</summary>
    public static readonly ClockProfile Company = new(
        ClockRules.ClockInOpenFrom, ClockRules.OnTimeUntil, null, null, ClockRules.NormalClockOutGraceMinutes);

    /// <summary>是否為自訂時段。</summary>
    public bool IsCustom => FixedEnd is not null;

    /// <summary>
    /// 由員工資料的兩個 "HH:mm" 字串建立；任一缺漏或無法解析即退回 <see cref="Company"/>
    /// （安全側：寧可照公司時段提醒，也不要讓人完全收不到）。
    /// </summary>
    public static ClockProfile For(string? start, string? end)
    {
        if (!TryParseHHmm(start, out var s) || !TryParseHHmm(end, out var e) || e <= s)
            return Company;

        return new ClockProfile(
            s.AddMinutes(-CustomOpenBeforeMinutes),
            s.AddMinutes(CustomOnTimeGraceMinutes),
            s, e, CustomClockOutGraceMinutes);
    }

    /// <summary>嚴格解析 "HH:mm"。</summary>
    public static bool TryParseHHmm(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value?.Trim(), "HH:mm", out time);
}

/// <summary>
/// 「某人今天能不能打卡」的單一真相（§5.3）。
///
/// | 當日狀態 | 上下班打卡 | 加班打卡 | 加班申請 |
/// |---|---|---|---|
/// | 上班日 | 開放 | 須先打下班卡 | 可提 |
/// | 休假日 | **鎖定** | 須核准加班單 | 可提 |
/// | 例假日 | **全鎖** | **全鎖** | **全鎖** |
/// | 國定假日 ‧ 活動日預定人力 | **解鎖**（不需加班單） | 第 9 小時起須加班單 | 可提 |
/// | 國定假日 ‧ 未排活動日 | 鎖定 | 須核准加班單 | 可提 |
///
/// 例假日全鎖是為完全符合勞基法例假規範（違者罰鍰 2 萬～100 萬元）——
/// 這是唯一一種連「加班申請」都不給提的日別。
/// </summary>
public static class ClockDayPolicy
{
    /// <summary>今日可否打上下班卡。</summary>
    public static bool AllowsClockInOut(string dayType, bool isActivityAssignee) => dayType switch
    {
        WorkDayTypes.Work          => true,
        WorkDayTypes.PublicHoliday => isActivityAssignee,   // 被排為活動日預定人力才解鎖
        _                          => false,                // 休假日 / 例假日
    };

    /// <summary>今日可否打加班卡（仍須另有已核准的加班申請單，此處只管日別）。</summary>
    public static bool AllowsOvertime(string dayType) =>
        dayType != WorkDayTypes.StatutoryOff;

    /// <summary>今日可否提出加班申請。</summary>
    public static bool AllowsOvertimeRequest(string dayType) =>
        dayType != WorkDayTypes.StatutoryOff;

    /// <summary>不可打上下班卡時，給使用者看的原因（可打卡時回 null）。</summary>
    public static string? ClockInOutLockReason(string dayType, bool isActivityAssignee) => dayType switch
    {
        WorkDayTypes.Work          => null,
        WorkDayTypes.PublicHoliday => isActivityAssignee
            ? null
            : "本日為國定假日（免出勤）。如有出勤需要，請提出加班申請，核准後即可打加班卡。",
        WorkDayTypes.RestDay       => "本日為您排定的休假日。如因緊急公務需加班，請事前提出加班申請，核准後即可打加班卡。",
        WorkDayTypes.StatutoryOff  => "本日為您排定的例假日，依法嚴禁出勤。如遇公務需求，請於上班日再行處理或委由職務代理人協助。",
        _                          => null,
    };
}
