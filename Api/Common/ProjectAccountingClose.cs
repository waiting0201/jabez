using Jabez.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Jabez.Api.Common;

/// <summary>
/// 專案「關帳時間」判定的單一真相（2026-11-25；2026-12-10 由日期改為日期＋時分）。
///
/// 規則：關帳時間<b>那一分鐘仍可用</b>，<b>下一分鐘起</b>帳務類申請看不到也不能選該專案 ——
/// 請款 / 預審 / 預支（含追加）/ 預支沖銷 / 出差 / 出差請款 / 出差沖銷。
/// 加班申請、下班打卡專案工時佔比、工時總表不受影響（走 <c>/projects/active?all=true</c>）。
/// 關帳時間可改、可清空：延續案跨年切帳後改時間，帳務功能即恢復。
///
/// 以<b>現在</b>判定（不是單據日期）：問的是「現在還能不能用這個專案建帳」。
/// 只擋建立 / 修改 / 送簽；已送簽中的單照常簽核，已核准的單不受影響。
/// </summary>
public static class ProjectAccountingClose
{
    /// <summary>Dapper WHERE 片段（別名 p、參數 @AccountingNow，值取 <see cref="NowMinute"/>）：未關帳者。</summary>
    public const string OpenSqlClause = "(p.AccountingCloseDate IS NULL OR p.AccountingCloseDate >= @AccountingNow)";

    /// <summary>捨去秒數：資料只到分，比對與寫入都以此為準（23:59 涵蓋到 23:59:59）。</summary>
    public static DateTime ToMinute(DateTime value)
        => new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0);

    /// <summary>台北時間的「現在」（到分），關帳比對的唯一基準。</summary>
    public static DateTime NowMinute => ToMinute(Clock.Now);

    public static bool IsClosed(DateTime? closeAt, DateTime now)
        => closeAt.HasValue && ToMinute(now) > closeAt.Value;

    /// <summary>專案已過關帳時間即丟 400。projectId 為 null（出差未選專案）直接通過。</summary>
    public static async Task EnsureOpenAsync(AppDbContext db, int? projectId)
    {
        if (projectId is not { } id) return;
        var p = await db.Projects.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new { x.Code, x.Name, x.AccountingCloseDate })
            .FirstOrDefaultAsync();
        if (p is null) return;   // 存在性由各 Handler 既有檢查負責
        if (IsClosed(p.AccountingCloseDate, Clock.Now))
            throw AppException.BadRequest(
                $"專案「{p.Code} {p.Name}」已於 {p.AccountingCloseDate:yyyy/MM/dd HH:mm} 關帳，無法再建立或送出帳務申請；如需繼續使用請洽專案管理調整關帳時間。");
    }

    /// <summary>出差沖銷：專案取自母出差單。</summary>
    public static async Task EnsureTravelOpenAsync(AppDbContext db, int travelRequestId)
        => await EnsureOpenAsync(db, await db.TravelRequests.AsNoTracking()
            .Where(t => t.Id == travelRequestId).Select(t => t.ProjectId).FirstOrDefaultAsync());
}
