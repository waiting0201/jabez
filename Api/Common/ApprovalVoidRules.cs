namespace Jabez.Api.Common;

/// <summary>
/// 申請單「作廢」規則單一真相（2026-12，純函式無 I/O）。
///
/// 兩種情境、同一個動作（權限 <see cref="PermissionCodes.ApprovalTasksVoid"/>，Superadmin 恆可）：
/// <list type="bullet">
///   <item><b>財務類</b>：簽核中 / 退回修改中 / 已核准皆可作廢（例：核准後尚未付款但換了廠商）。
///         <b>撥過任何一期款即不可作廢</b>，其餘子單條件由 <c>ApprovalVoidService</c> 逐型別檢查。</item>
///   <item><b>請假 / 銷假 / 加班 / 改班</b>：只限簽核中 / 退回修改中（逾時沒人簽、過了時效）。
///         已核准的單已影響補休、薪資或班表，不開放作廢 —— 請假要取消請走銷假。</item>
/// </list>
/// 作廢後 ApprovalStatus = <see cref="Status"/>，屬終止狀態（同 rejected）：不能編輯、刪除、重送、恢復。
/// ⚠ 全站以「排除清單」判斷有效單的地方（<c>!= "rejected"</c>）都必須一併排除 voided，
/// 否則作廢的單會繼續佔發票號碼 / 同日加班 / 銷假日 / 沖銷金額，見 docs/business/approval-flow.md §作廢。
/// </summary>
public static class ApprovalVoidRules
{
    public const string Status = "voided";

    /// <summary>財務類：pending / returned / approved 可作廢</summary>
    public static readonly IReadOnlySet<string> FinanceTypes = new HashSet<string>
    {
        "payment_request", "advance", "travel", "travel_payment", "write_off", "travel_write_off", "pre_review",
    };

    /// <summary>請假 / 銷假 / 加班 / 改班：只限 pending / returned</summary>
    public static readonly IReadOnlySet<string> AttendanceTypes = new HashSet<string>
    {
        "leave", "leave_revocation", "overtime", "shift_change",
    };

    /// <summary>可作廢的申請類型（假日執行活動已退場、不開放）</summary>
    public static bool IsVoidableType(string applicationType)
        => FinanceTypes.Contains(applicationType) || AttendanceTypes.Contains(applicationType);

    /// <summary>
    /// 該類型在目前狀態下能否作廢；不能時回傳給使用者看的原因（null＝可以）。
    /// </summary>
    public static string? StatusBlockReason(string applicationType, string currentStatus)
    {
        if (currentStatus == Status) return "此申請單已作廢。";
        if (FinanceTypes.Contains(applicationType))
            return currentStatus is "pending" or "returned" or "approved"
                ? null
                : "只有簽核中、退回修改中或已核准的申請單可以作廢。";
        if (AttendanceTypes.Contains(applicationType))
            return currentStatus is "pending" or "returned"
                ? null
                : currentStatus == "approved"
                    ? "已核准的請假 / 加班 / 改班申請不可作廢（請假請改走銷假）。"
                    : "只有簽核中或退回修改中的申請單可以作廢。";
        return "此類型的申請單不開放作廢。";
    }
}
