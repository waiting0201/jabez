using Jabez.Api.Common;
using Jabez.Api.Data;
using Jabez.Api.Models.Entities;
using Jabez.Api.Services.Dapper;
using Microsoft.EntityFrameworkCore;

namespace Jabez.Api.Services;

/// <summary>
/// 申請單作廢（2026-12）：逐型別載入、檢查能否作廢、把狀態改為 voided 並處理連動。
/// static、不呼叫 SaveChanges（比照 LeaveRevocationService / CompensatoryLotService），由 ApprovalTaskHandler.VoidAsync 統一存檔與通知。
///
/// 狀態規則在 <see cref="ApprovalVoidRules"/>；本類別只負責「這張單有沒有連動的東西會被作廢弄壞」：
/// <list type="bullet">
///   <item>撥過任何一期款 → 擋（錢已經出去，作廢對不起帳）。</item>
///   <item>預支 / 出差預支：已結案、或底下還有沒被拒絕 / 作廢的沖銷單 → 擋；預支另擋追加批次簽核中。</item>
///   <item>沖銷：母單已結案 → 擋（結案金額是以這張沖銷算出來的）。</item>
///   <item>預審：被有效的預支單引用 → 擋。</item>
///   <item>補休假：作廢後歸還預扣的補休 lot；加班：清空加班費快照、收掉補休 lot。</item>
/// </list>
/// 作廢不動 ApprovalRecords / 指定審核者 / 撥款明細（保留為歷史），只清掉殘留的升級指派。
/// </summary>
public static class ApprovalVoidService
{
    /// <summary>作廢結果：申請人 Id（通知用）與作廢前狀態（寫入紀錄）</summary>
    public sealed record VoidTarget(Guid? ApplicantId, string PreviousStatus);

    public static async Task<VoidTarget> ApplyAsync(
        AppDbContext db, IShiftScheduleReadService shiftSchedule, IWorkdayScheduleProvider scheduleProvider,
        string applicationType, int id)
    {
        if (!ApprovalVoidRules.IsVoidableType(applicationType))
            throw AppException.BadRequest("此類型的申請單不開放作廢。");

        VoidTarget target;
        switch (applicationType)
        {
            case "payment_request":
            {
                var pr = await db.PaymentRequests.Include(x => x.Installments).FirstOrDefaultAsync(x => x.Id == id)
                         ?? throw AppException.NotFound("PaymentRequest");
                EnsureStatus(applicationType, pr.ApprovalStatus);
                EnsureNoPaid(pr.Installments.Any(i => i.PaidAt != null));
                target = new(pr.SubmittedById, pr.ApprovalStatus);
                pr.ApprovalStatus = ApprovalVoidRules.Status;
                break;
            }
            case "advance":
            {
                var adv = await db.AdvanceRequests.Include(x => x.Installments).FirstOrDefaultAsync(x => x.Id == id)
                          ?? throw AppException.NotFound("AdvanceRequest");
                EnsureStatus(applicationType, adv.ApprovalStatus);
                EnsureNoPaid(adv.Installments.Any(i => i.PaidAt != null));
                if (adv.IsClosed)
                    throw AppException.BadRequest("預支單已結案，不可作廢。");
                // 追加批次簽核中：母單狀態是那一批的狀態，作廢會連已核准的前幾批一起作廢，先請申請人處理該批次
                if (adv.CurrentRoundNo > 1 && adv.ApprovalStatus is "pending" or "returned")
                    throw AppException.BadRequest("此預支單有追加預支正在簽核中，請先處理（拒絕 / 放棄）該批次後再作廢。");
                await EnsureNoActiveChildrenAsync(
                    db.WriteOffRecords.AsNoTracking().Where(w => w.AdvanceRequestId == id).Select(w => new { w.RequestNo, w.ApprovalStatus }),
                    x => x.ApprovalStatus, x => x.RequestNo, "預支沖銷");
                target = new(adv.SubmittedById, adv.ApprovalStatus);
                adv.ApprovalStatus = ApprovalVoidRules.Status;
                break;
            }
            case "travel":
            {
                var tr = await db.TravelRequests.Include(x => x.Installments).FirstOrDefaultAsync(x => x.Id == id && !x.IsHolidayTravel)
                         ?? throw AppException.NotFound("TravelRequest");
                EnsureStatus(applicationType, tr.ApprovalStatus);
                EnsureNoPaid(tr.Installments.Any(i => i.PaidAt != null));
                if (tr.IsClosed)
                    throw AppException.BadRequest("出差預支單已結案，不可作廢。");
                await EnsureNoActiveChildrenAsync(
                    db.TravelWriteOffRecords.AsNoTracking().Where(w => w.TravelRequestId == id).Select(w => new { w.RequestNo, w.ApprovalStatus }),
                    x => x.ApprovalStatus, x => x.RequestNo, "出差預支沖銷");
                target = new(tr.EmployeeId, tr.ApprovalStatus);
                tr.ApprovalStatus = ApprovalVoidRules.Status;
                break;
            }
            case "travel_payment":
            {
                var tpr = await db.TravelPaymentRequests.Include(x => x.Installments).FirstOrDefaultAsync(x => x.Id == id)
                          ?? throw AppException.NotFound("TravelPaymentRequest");
                EnsureStatus(applicationType, tpr.ApprovalStatus);
                EnsureNoPaid(tpr.Installments.Any(i => i.PaidAt != null));
                target = new(tpr.EmployeeId, tpr.ApprovalStatus);
                tpr.ApprovalStatus = ApprovalVoidRules.Status;
                break;
            }
            case "write_off":
            {
                var wo = await db.WriteOffRecords.Include(x => x.Installments).FirstOrDefaultAsync(x => x.Id == id)
                         ?? throw AppException.NotFound("WriteOffRecord");
                EnsureStatus(applicationType, wo.ApprovalStatus);
                EnsureNoPaid(wo.Installments.Any(i => i.PaidAt != null), "差額");
                if (await db.AdvanceRequests.AsNoTracking().AnyAsync(a => a.Id == wo.AdvanceRequestId && a.IsClosed))
                    throw AppException.BadRequest("關聯的預支單已結案，此沖銷單不可作廢。");
                target = new(wo.SubmittedById, wo.ApprovalStatus);
                wo.ApprovalStatus = ApprovalVoidRules.Status;
                wo.PendingClose   = false;
                break;
            }
            case "travel_write_off":
            {
                var two = await db.TravelWriteOffRecords.FirstOrDefaultAsync(x => x.Id == id)
                          ?? throw AppException.NotFound("TravelWriteOffRecord");
                EnsureStatus(applicationType, two.ApprovalStatus);
                if (await db.TravelRequests.AsNoTracking().AnyAsync(t => t.Id == two.TravelRequestId && t.IsClosed))
                    throw AppException.BadRequest("關聯的出差預支單已結案，此沖銷單不可作廢。");
                target = new(two.SubmittedById, two.ApprovalStatus);
                two.ApprovalStatus = ApprovalVoidRules.Status;
                two.PendingClose   = false;
                break;
            }
            case "pre_review":
            {
                var prv = await db.PreReviewRequests.FirstOrDefaultAsync(x => x.Id == id)
                          ?? throw AppException.NotFound("PreReviewRequest");
                EnsureStatus(applicationType, prv.ApprovalStatus);
                var linked = await db.AdvanceRequestPreReviews.AsNoTracking()
                    .Where(l => l.PreReviewRequestId == id
                             && l.AdvanceRequest.ApprovalStatus != "rejected"
                             && l.AdvanceRequest.ApprovalStatus != ApprovalVoidRules.Status)
                    .Select(l => l.AdvanceRequest.RequestNo)
                    .ToListAsync();
                if (linked.Count > 0)
                    throw AppException.BadRequest($"此預審單已被預支單引用（{string.Join("、", linked.Select(n => n ?? "草稿"))}），不可作廢。");
                target = new(prv.SubmittedById, prv.ApprovalStatus);
                prv.ApprovalStatus = ApprovalVoidRules.Status;
                break;
            }
            case "leave":
            {
                var lr = await db.LeaveRequests.FirstOrDefaultAsync(x => x.Id == id)
                         ?? throw AppException.NotFound("LeaveRequest");
                EnsureStatus(applicationType, lr.ApprovalStatus);
                target = new(lr.EmployeeId, lr.ApprovalStatus);
                lr.ApprovalStatus = ApprovalVoidRules.Status;
                // 補休假送簽即預扣 lot：作廢後歸還（SyncUsageAsync 對非 pending / approved 一律歸還）
                await CompensatoryLotService.SyncUsageAsync(db, scheduleProvider, lr);
                break;
            }
            case LeaveRevocationService.AppType:
            {
                var rv = await db.LeaveRevocations.FirstOrDefaultAsync(x => x.Id == id)
                         ?? throw AppException.NotFound("LeaveRevocation");
                EnsureStatus(applicationType, rv.ApprovalStatus);
                // 銷假核准前父假單完全沒動，作廢不需回滾
                target = new(rv.EmployeeId, rv.ApprovalStatus);
                rv.ApprovalStatus = ApprovalVoidRules.Status;
                break;
            }
            case "overtime":
            {
                var ot = await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == id)
                         ?? throw AppException.NotFound("OvertimeRequest");
                EnsureStatus(applicationType, ot.ApprovalStatus);
                target = new(ot.EmployeeId, ot.ApprovalStatus);
                ot.ApprovalStatus = ApprovalVoidRules.Status;
                // 同退回 / 拒絕：清掉送簽時的加班費預估快照；補休 lot 只在核准時開，ApplyAsync 對非核准單收掉（冪等）
                OvertimeCompensationService.ClearSnapshot(ot);
                await CompensatoryLotService.ApplyAsync(db, shiftSchedule, scheduleProvider, ot);
                break;
            }
            case ShiftChangeRequestService.AppType:
            {
                var sc = await db.ShiftChangeRequests.FirstOrDefaultAsync(x => x.Id == id)
                         ?? throw AppException.NotFound("ShiftChangeRequest");
                EnsureStatus(applicationType, sc.ApprovalStatus);
                // 改班核准才寫班表，未核准前班表沒動過，作廢不需回滾
                target = new(sc.EmployeeId, sc.ApprovalStatus);
                sc.ApprovalStatus = ApprovalVoidRules.Status;
                break;
            }
            default:
                throw AppException.BadRequest("此類型的申請單不開放作廢。");
        }

        // 殘留的升級指派（多型無 FK）：單已終止，不清的話被指派者的清單判斷會一直帶著它
        db.EscalationOverrides.RemoveRange(await db.EscalationOverrides
            .Where(e => e.ApplicationType == applicationType && e.ApplicationId == id)
            .ToListAsync());

        return target;
    }

    private static void EnsureStatus(string applicationType, string status)
    {
        if (ApprovalVoidRules.StatusBlockReason(applicationType, status) is { } reason)
            throw AppException.BadRequest(reason);
    }

    private static void EnsureNoPaid(bool anyPaid, string what = "")
    {
        if (anyPaid)
            throw AppException.BadRequest($"此申請單已有{what}撥款紀錄（已填實際撥款日），不可作廢。");
    }

    /// <summary>母單底下仍有未被拒絕 / 作廢的沖銷單（含草稿）即擋下，訊息列出單號讓財務知道要先處理哪幾張。</summary>
    private static async Task EnsureNoActiveChildrenAsync<T>(
        IQueryable<T> children, Func<T, string> status, Func<T, string?> requestNo, string label)
    {
        var active = (await children.ToListAsync())
            .Where(c => status(c) is not ("rejected" or ApprovalVoidRules.Status))
            .ToList();
        if (active.Count > 0)
            throw AppException.BadRequest(
                $"此單底下仍有{label}單（{string.Join("、", active.Select(c => requestNo(c) ?? "草稿"))}），請先拒絕、作廢或刪除後再作廢。");
    }
}
