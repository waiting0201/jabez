using Jabez.Api.Data;
using Jabez.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Jabez.Api.Common;

/// <summary>
/// 「母單（預支 / 出差預支）走到哪一步，沖銷單就能做到哪一步」的單一真相（2026-12-21）。
///
/// 1. 建立 / 修改 / 送簽沖銷：母單已核准，<b>或簽核中且財務管理部關卡已通過</b>（只差總監等後續關卡）。
///    追加預支批次簽核中同樣適用 —— <c>CurrentStepOrder</c> 於追加送簽時重置，故判的是「本批次」是否過財務。
/// 2. 沖銷單的中間關卡：母單仍符合上述條件即可照常簽核；母單被退回 / 拒絕 / 作廢則不可再核准（仍可退回 / 拒絕）。
/// 3. 沖銷單的最終核准（連帶結案）：<b>母單必須已核准</b>，否則母單之後被拒絕會留下已核准的沖銷單。
///
/// 「財務已通過」以關卡次序判定（流程有財務關卡，且全部落在目前關卡之前），不看 ApprovalRecords：
/// 申請人本人即財務等情況該關會被自動跳過、不留簽核紀錄，看紀錄會永遠判成未通過。
/// 部門一律比對 <see cref="DepartmentCodes.FinanceStep"/>，禁止硬編碼 "FIN"。
/// </summary>
public static class WriteOffParentGate
{
    /// <summary>可沖銷的預支單（不含結案 / 關帳條件，由呼叫端另行判斷）。</summary>
    public static IQueryable<AdvanceRequest> WhereWriteOffable(this IQueryable<AdvanceRequest> query, AppDbContext db)
    {
        string[] codes = [.. DepartmentCodes.FinanceStep];
        return query.Where(a => a.ApprovalStatus == "approved"
            || (a.ApprovalStatus == "pending"
                && db.ApprovalSteps.Any(s => s.ApprovalItemId == a.ApprovalItemId
                        && s.Department != null && codes.Contains(s.Department.Code)
                        && s.StepOrder < a.CurrentStepOrder)
                && !db.ApprovalSteps.Any(s => s.ApprovalItemId == a.ApprovalItemId
                        && s.Department != null && codes.Contains(s.Department.Code)
                        && s.StepOrder >= a.CurrentStepOrder)));
    }

    /// <summary>可沖銷的出差單。「財務通過即可沖銷」只適用出差預支，假日執行活動維持須已核准。</summary>
    public static IQueryable<TravelRequest> WhereWriteOffable(this IQueryable<TravelRequest> query, AppDbContext db)
    {
        string[] codes = [.. DepartmentCodes.FinanceStep];
        return query.Where(t => t.ApprovalStatus == "approved"
            || (t.ApprovalStatus == "pending" && !t.IsHolidayTravel
                && db.ApprovalSteps.Any(s => s.ApprovalItemId == t.ApprovalItemId
                        && s.Department != null && codes.Contains(s.Department.Code)
                        && s.StepOrder < t.CurrentStepOrder)
                && !db.ApprovalSteps.Any(s => s.ApprovalItemId == t.ApprovalItemId
                        && s.Department != null && codes.Contains(s.Department.Code)
                        && s.StepOrder >= t.CurrentStepOrder)));
    }

    /// <summary>建立 / 修改 / 送簽預支沖銷前呼叫。</summary>
    public static async Task EnsureAdvanceWriteOffableAsync(AppDbContext db, AdvanceRequest ar)
    {
        if (await db.AdvanceRequests.AsNoTracking().Where(a => a.Id == ar.Id).WhereWriteOffable(db).AnyAsync()) return;

        throw AppException.BadRequest(ar.CurrentRoundNo > 1 && ar.ApprovalStatus is "pending" or "returned"
            ? "此預支申請有進行中的追加批次，該批次經財務核准後才可沖銷。"
            : "預支申請須經財務核准後才可沖銷。");
    }

    /// <summary>建立 / 修改 / 送簽出差預支沖銷前呼叫。</summary>
    public static async Task EnsureTravelWriteOffableAsync(AppDbContext db, int travelRequestId)
    {
        if (!await db.TravelRequests.AsNoTracking().Where(t => t.Id == travelRequestId).WhereWriteOffable(db).AnyAsync())
            throw AppException.BadRequest("出差預支申請須經財務核准後才可沖銷。");
    }

    /// <summary>
    /// 核准預支沖銷任一關卡前呼叫；回傳母單是否已核准（false ＝ 只能推進中間關卡，不可最終核准）。
    /// 追加批次簽核中 / 被退回時，原預支早已核准，中間關卡不擋（維持既有行為），只擋最終核准。
    /// </summary>
    public static async Task<bool> EnsureAdvanceReviewableAsync(AppDbContext db, int advanceRequestId)
    {
        var ar = await db.AdvanceRequests.AsNoTracking()
            .Where(a => a.Id == advanceRequestId)
            .Select(a => new { a.RequestNo, a.ApprovalStatus, a.CurrentRoundNo })
            .FirstOrDefaultAsync() ?? throw AppException.NotFound("AdvanceRequest");

        if (ar.ApprovalStatus == "approved") return true;
        if (ar.CurrentRoundNo > 1 && ar.ApprovalStatus is "pending" or "returned") return false;
        if (await db.AdvanceRequests.AsNoTracking().Where(a => a.Id == advanceRequestId).WhereWriteOffable(db).AnyAsync())
            return false;

        throw AppException.BadRequest($"關聯的預支單 {ar.RequestNo} 目前未通過財務核准（可能已被退回或拒絕），此沖銷單暫不可核准。");
    }

    /// <summary>出差預支沖銷版，規則同 <see cref="EnsureAdvanceReviewableAsync"/>。</summary>
    public static async Task<bool> EnsureTravelReviewableAsync(AppDbContext db, int travelRequestId)
    {
        var tr = await db.TravelRequests.AsNoTracking()
            .Where(t => t.Id == travelRequestId)
            .Select(t => new { t.RequestNo, t.ApprovalStatus })
            .FirstOrDefaultAsync() ?? throw AppException.NotFound("TravelRequest");

        if (tr.ApprovalStatus == "approved") return true;
        if (await db.TravelRequests.AsNoTracking().Where(t => t.Id == travelRequestId).WhereWriteOffable(db).AnyAsync())
            return false;

        throw AppException.BadRequest($"關聯的出差預支單 {tr.RequestNo} 目前未通過財務核准（可能已被退回或拒絕），此沖銷單暫不可核准。");
    }

    /// <summary>
    /// 沖銷單即將轉為 approved 時呼叫（簽核最後一關、自動核准皆是）：母單未核准即擋下。
    /// 後續關卡可能被自動跳過，事前無從得知這次是不是最後一關，故在寫入狀態的當下判斷。
    /// </summary>
    public static void EnsureCanFinalize(bool parentApproved, string parentLabel)
    {
        if (!parentApproved)
            throw AppException.BadRequest($"關聯的{parentLabel}尚未完成簽核，請先核准{parentLabel}，再核准此沖銷單。");
    }
}
