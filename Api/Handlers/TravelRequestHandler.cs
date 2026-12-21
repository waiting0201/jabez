using Jabez.Api.Common;
using Jabez.Api.Data;
using Jabez.Api.Models.Dtos;
using Jabez.Api.Models.Entities;
using Jabez.Api.Services;
using Jabez.Api.Services.Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;

namespace Jabez.Api.Handlers;

/// <summary>
/// GET    /travel-requests           → 列表（分頁）
/// POST   /travel-requests           → 新增（EmployeeId 由 JWT 決定）
/// GET    /travel-requests/{id}      → 單筆
/// PUT    /travel-requests/{id}      → 更新（僅 draft/returned 才允許）
/// DELETE /travel-requests/{id}      → 刪除（僅 draft 才允許）
/// PATCH  /travel-requests/{id}/submit → 送出（draft → pending）
/// </summary>
public sealed class TravelRequestHandler(
    AppDbContext db,
    ITravelRequestReadService reader,
    IJwtService jwtService,
    IApprovalNotificationService notifier,
    IApprovalFlowService approvalFlow,
    ICalendarDayReadService calendarDayReader,
    IBlobStorageService blob,
    IWorkdayScheduleProvider scheduleProvider,
    IEmployeeWorkdaysFactory workdaysFactory)
{
    private const string ContainerName = "invoices";
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// 〈假日執行活動申請〉退場閘門（四週彈性工時 §8）。
    ///
    /// 新制下全公司改用〈加班申請〉，本申請別**只保留唯讀**：列表、詳情、簽核台分支、
    /// 薪資的假日津貼取數全部原封不動（薪資是即時重算、無月結快照，移除取數會讓
    /// 歷史月份的金額憑空消失，但錢早就發出去了），只關掉**新增 / 編輯 / 送簽**三個寫入口。
    ///
    /// ⚠ **以「今天」判斷，不是以活動日期判斷** —— 這是全站少數的例外，理由是這裡問的不是
    /// 「這筆資料該用哪套規則算」而是「現在還能不能建新的單」，屬於制度開關而非資料解讀。
    /// 已建立的草稿在切換後會卡住無法送簽，屬預期行為（改提加班申請）。
    ///
    /// 切換日為 null（尚未切換）時完全不擋，故本階段部署不改變任何現行行為。
    /// 切換後另有寬限期（<see cref="HolidayTravelRetirement.GraceUntil"/>，補申請切換前的活動），
    /// 寬限期內送簽另限活動日期須早於切換日（見 <see cref="SubmitAsync"/>）。
    /// </summary>
    private async Task<IActionResult?> GuardHolidayTravelRetiredAsync(bool isHolidayTravel)
    {
        if (!isHolidayTravel) return null;

        var switchDate = await scheduleProvider.GetSwitchDateAsync();
        if (!HolidayTravelRetirement.IsRetired(Clock.Now, switchDate)) return null;

        return new BadRequestObjectResult(ApiResponse.Fail(
            "〈假日執行活動申請〉已隨四週彈性工時上線退場，不再受理新增與送簽；"
          + "假日出勤請改提〈加班申請〉。既有單據仍可查閱。"));
    }

    public async Task<IActionResult> GetAllAsync(HttpRequest req, bool isHolidayTravel = false)
    {
        var userId = await GetUserIdAsync(req);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        Guid? filterUserId = user?.IsSuperAdmin == true ? null : userId;
        int page     = int.TryParse(req.Query["page"],     out var p)  ? Math.Max(1, p)         : 1;
        int pageSize = int.TryParse(req.Query["pageSize"], out var ps) ? Math.Clamp(ps, 1, 100) : 20;
        // 假日執行活動無結案概念，不吃 closed
        bool? closed = isHolidayTravel ? null : ClosedListFilter.Parse(req.Query["closed"]);
        var result = await reader.GetPagedAsync(page, pageSize, filterUserId, isHolidayTravel, closed);
        return new OkObjectResult(ApiResponse.Ok(result));
    }

    public async Task<IActionResult> GetByIdAsync(HttpRequest req, string id, bool isHolidayTravel = false)
    {
        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel request ID format."));

        // 申請人以外，簽核關係人也要讀得到（簽核詳情頁的列印 PDF 走本端點取原料），判準見 RequestViewAccess
        var owner = await db.TravelRequests.AsNoTracking()
            .Where(x => x.Id == intId)
            .Select(x => new { x.EmployeeId, x.IsHolidayTravel })
            .FirstOrDefaultAsync();
        if (owner is null || owner.IsHolidayTravel != isHolidayTravel)
            return new NotFoundObjectResult(ApiResponse.Fail("Travel request not found."));

        var principal = await jwtService.ValidateRequestAsync(req);
        var appType = owner.IsHolidayTravel ? "holiday_travel" : "travel";
        if (!await RequestViewAccess.CanViewAsync(db, principal, userId, appType, intId, owner.EmployeeId == userId,
                RequestViewAccess.StepReviewerProbe(db, approvalFlow, appType, intId, userId)))
            return new NotFoundObjectResult(ApiResponse.Fail("Travel request not found."));

        var item = await reader.GetByIdAsync(intId);
        return new OkObjectResult(ApiResponse.Ok(item));
    }

    public async Task<IActionResult> CreateAsync(HttpRequest req, bool isHolidayTravel = false)
    {
        if (await GuardHolidayTravelRetiredAsync(isHolidayTravel) is { } retired) return retired;

        var appType = isHolidayTravel ? "holiday_travel" : "travel";
        // BUG-04: EmployeeId 由 JWT 中的 sub claim 決定，不信任客戶端傳入的值
        var employeeId = await GetUserIdAsync(req);

        // 假日執行活動前端送 FormData（含發票檔案上傳），一般出差送 JSON
        if (isHolidayTravel)
            return await CreateFromFormDataAsync(req, employeeId, appType);

        var body = await req.ReadFromJsonAsync<CreateTravelRequestRequest>();
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        if (string.IsNullOrWhiteSpace(body.Destination))
            return new BadRequestObjectResult(ApiResponse.Fail("Destination is required."));

        if (body.StartDate == default || body.EndDate == default)
            return new BadRequestObjectResult(ApiResponse.Fail("StartDate and EndDate are required."));

        if (body.EndDate < body.StartDate)
            return new BadRequestObjectResult(ApiResponse.Fail("EndDate must be on or after StartDate."));

        // 預支款需求日為必填（假日執行活動走 form-data 分支，不適用本欄位）
        if (!body.AdvanceNeededDate.HasValue)
            return new BadRequestObjectResult(ApiResponse.Fail("AdvanceNeededDate is required."));

        // 年份合理性（擋民國年誤植）
        RequestDateGuard.EnsureAll(
            (body.StartDate, "出差開始日"), (body.EndDate, "出差結束日"),
            (body.AdvanceNeededDate, "預支款需求日"));

        // 明細項目驗證：至少需要一筆
        if (body.Items is null || body.Items.Length == 0)
            return new BadRequestObjectResult(ApiResponse.Fail("At least one item is required."));

        // 金額合理性（2026-10 安全稽核）：不可為負數
        AmountGuard.EnsureItems(body.Items,
            i => new AmountGuard.ItemAmounts(i.UnitPrice, i.TotalPrice),
            "出差費用明細");

        // 指定審核者存在性驗證
        if (body.DesignatedReviewers is { Length: > 0 })
        {
            var reviewerIds = body.DesignatedReviewers.Select(r => r.ReviewerId).Distinct().ToList();
            var existCount = await db.Users.AsNoTracking().CountAsync(u => reviewerIds.Contains(u.Id));
            if (existCount != reviewerIds.Count)
                return new BadRequestObjectResult(ApiResponse.Fail("一或多位指定審核者不存在。"));
        }

        // 建立明細項目，計算 GrandTotal
        var items = body.Items.Select((i, idx) => new TravelRequestItem
        {
            Category  = i.Category,
            SeqNo     = i.SeqNo,
            ItemName  = i.ItemName,
            UnitPrice = i.UnitPrice,
            Quantity  = i.Quantity,
            TotalPrice = i.TotalPrice,
            Note      = i.Note,
            SortOrder = i.SortOrder > 0 ? i.SortOrder : idx,
        }).ToList();

        // 過了關帳時間不可再用此專案建帳（Common/ProjectAccountingClose）
        await ProjectAccountingClose.EnsureOpenAsync(db, body.ProjectId);

        var today = Clock.Now;

        var travelRequest = new TravelRequest
        {
            EmployeeId      = employeeId,   // 強制使用 JWT 身分，忽略 body.EmployeeId
            // ApprovalItemId 不採用前端值：一律於 SubmitAsync 依申請人部門解析（防止竄改流程）
            Destination     = body.Destination,
            StartDate       = body.StartDate,
            EndDate         = body.EndDate,
            AdvanceNeededDate = body.AdvanceNeededDate,
            GrandTotal      = items.Sum(i => i.TotalPrice),
            Purpose         = body.Purpose,
            ProjectId       = body.ProjectId,
            IsHolidayTravel = false,
            ApprovalStatus  = "draft",
            CreatedAt       = today,
            Items           = items,
        };
        db.TravelRequests.Add(travelRequest);
        await db.SaveChangesAsync();

        // 儲存指定審核者
        if (body.DesignatedReviewers is { Length: > 0 })
        {
            db.RequestDesignatedReviewers.AddRange(
                DesignatedReviewerHelper.BuildEntities(appType, travelRequest.Id, body.DesignatedReviewers));
            await db.SaveChangesAsync();
        }

        var dto = await reader.GetByIdAsync(travelRequest.Id);
        return new ObjectResult(ApiResponse.Ok(dto, "Travel request created.")) { StatusCode = 201 };
    }

    /// <summary>假日執行活動：從 FormData 建立（不含發票/明細，只保留基本欄位、參與者、指定審核者）</summary>
    private async Task<IActionResult> CreateFromFormDataAsync(HttpRequest req, Guid employeeId, string appType)
    {
        var form = await req.ReadFormAsync();

        var destination = form["destination"].ToString();
        var purpose     = form["purpose"].ToString();
        var projectId   = int.TryParse(form["projectId"], out var pid) ? (int?)pid : null;
        var startDate   = DateTime.TryParse(form["startDate"], out var sd) ? sd : default;
        var endDate     = DateTime.TryParse(form["endDate"], out var ed) ? ed : default;

        if (string.IsNullOrWhiteSpace(destination))
            return new BadRequestObjectResult(ApiResponse.Fail("Destination is required."));
        if (startDate == default || endDate == default)
            return new BadRequestObjectResult(ApiResponse.Fail("StartDate and EndDate are required."));
        if (endDate < startDate)
            return new BadRequestObjectResult(ApiResponse.Fail("EndDate must be on or after StartDate."));

        // 年份合理性（擋民國年誤植）
        RequestDateGuard.EnsureAll((startDate, "活動開始日"), (endDate, "活動結束日"));

        // 解析指定審核者 JSON
        DesignatedReviewerRequest[]? designatedReviewers = null;
        var drJson = form["designatedReviewers"].ToString();
        if (!string.IsNullOrEmpty(drJson))
            designatedReviewers = JsonSerializer.Deserialize<DesignatedReviewerRequest[]>(drJson, JsonOpts);

        if (designatedReviewers is { Length: > 0 })
        {
            var reviewerIds = designatedReviewers.Select(r => r.ReviewerId).Distinct().ToList();
            var existCount = await db.Users.AsNoTracking().CountAsync(u => reviewerIds.Contains(u.Id));
            if (existCount != reviewerIds.Count)
                return new BadRequestObjectResult(ApiResponse.Fail("一或多位指定審核者不存在。"));
        }

        // 解析參與者 JSON
        ParticipantRequest[]? participants = null;
        var pJson = form["participants"].ToString();
        if (!string.IsNullOrEmpty(pJson))
            participants = JsonSerializer.Deserialize<ParticipantRequest[]>(pJson, JsonOpts);

        if (participants is { Length: > 0 })
        {
            var participantIds = participants.Select(p => p.UserId).Distinct().ToList();
            var existCount = await db.Users.AsNoTracking().CountAsync(u => participantIds.Contains(u.Id));
            if (existCount != participantIds.Count)
                return new BadRequestObjectResult(ApiResponse.Fail("一或多位出差參與者不存在。"));

            // 參與人員必須在職（2026-10 安全稽核）
            await HolidayTravelParticipantGuard.EnsureParticipantsActiveAsync(db, participantIds);

            var dateError = ValidateParticipants(participants, startDate, endDate);
            if (dateError is not null)
                return new BadRequestObjectResult(ApiResponse.Fail(dateError));
        }

        var today = Clock.Now;

        var travelRequest = new TravelRequest
        {
            EmployeeId      = employeeId,
            Destination     = destination,
            StartDate       = startDate,
            EndDate         = endDate,
            GrandTotal      = 0m,
            Purpose         = purpose,
            ProjectId       = projectId,
            IsHolidayTravel = true,
            ApprovalStatus  = "draft",
            CreatedAt       = today,
            Items           = new List<TravelRequestItem>(),
        };
        db.TravelRequests.Add(travelRequest);
        await db.SaveChangesAsync();

        // 儲存指定審核者
        if (designatedReviewers is { Length: > 0 })
        {
            db.RequestDesignatedReviewers.AddRange(
                DesignatedReviewerHelper.BuildEntities(appType, travelRequest.Id, designatedReviewers));
            await db.SaveChangesAsync();
        }

        // 儲存參與者（含個人參與日期；HolidayDays 為草稿估算，Submit 時權威重算）
        if (participants is { Length: > 0 })
        {
            var (hasCalendarData, holidaySet) = participants.Any(p => p.Dates is { Length: > 0 })
                ? await GetHolidaySetAsync(startDate, endDate)
                : (false, new HashSet<DateTime>());
            db.TravelRequestParticipants.AddRange(
                BuildParticipantEntities(travelRequest.Id, participants, holidaySet, hasCalendarData));
            await db.SaveChangesAsync();
        }

        var dto = await reader.GetByIdAsync(travelRequest.Id);
        return new ObjectResult(ApiResponse.Ok(dto, "Travel request created.")) { StatusCode = 201 };
    }

    public async Task<IActionResult> UpdateAsync(HttpRequest req, string id, bool isHolidayTravel = false)
    {
        if (await GuardHolidayTravelRetiredAsync(isHolidayTravel) is { } retired) return retired;

        var appType = isHolidayTravel ? "holiday_travel" : "travel";
        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel request ID format."));

        // 假日執行活動前端送 FormData（含發票檔案上傳），一般出差送 JSON
        if (isHolidayTravel)
            return await UpdateFromFormDataAsync(req, userId, intId, appType);

        var body = await req.ReadFromJsonAsync<UpdateTravelRequestRequest>();
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var item = currentUser?.IsSuperAdmin == true
            ? await db.TravelRequests.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == intId)
            : await db.TravelRequests.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (item is null) throw AppException.NotFound("TravelRequest");
        // 2026-10 安全修正：路由型別須與資料型別一致（出差 / 假日執行活動共用一張表，不比對會互相冒用退場閘門與重複給付檢查）
        if (item.IsHolidayTravel != (appType == "holiday_travel")) throw AppException.NotFound("TravelRequest");

        if (item.ApprovalStatus != "draft" && item.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned travel requests can be edited.");
        // 2026-10 安全修正：財務已填撥款日（PaidAt）的單據即使被退回，也不可再修改 / 刪除（已撥款是事實，不可被抹除；Superadmin 亦同）
        if (await db.TravelRequestInstallments.AsNoTracking().AnyAsync(i => i.TravelRequestId == item.Id && i.PaidAt != null))
            throw AppException.BadRequest("此申請單已有撥款紀錄，不可修改或刪除，請洽財務。");

        // 指定審核者整組替換（提供 DesignatedReviewers 時才更新）
        if (body.DesignatedReviewers is not null)
        {
            if (body.DesignatedReviewers.Length > 0)
            {
                var reviewerIds = body.DesignatedReviewers.Select(r => r.ReviewerId).Distinct().ToList();
                var existCount = await db.Users.AsNoTracking().CountAsync(u => reviewerIds.Contains(u.Id));
                if (existCount != reviewerIds.Count)
                    return new BadRequestObjectResult(ApiResponse.Fail("一或多位指定審核者不存在。"));
            }
            var old = await db.RequestDesignatedReviewers
                .Where(r => r.RequestType == appType && r.RequestId == intId)
                .ToListAsync();
            db.RequestDesignatedReviewers.RemoveRange(old);
            if (body.DesignatedReviewers.Length > 0)
            {
                db.RequestDesignatedReviewers.AddRange(
                    DesignatedReviewerHelper.BuildEntities(appType, intId, body.DesignatedReviewers));
            }
        }

        // 年份合理性（擋民國年誤植，比照 CreateAsync）
        RequestDateGuard.EnsureAll(
            (body.StartDate, "出差開始日"), (body.EndDate, "出差結束日"),
            (body.AdvanceNeededDate, "預支款需求日"));

        if (body.Destination is not null)  item.Destination = body.Destination;
        if (body.StartDate.HasValue)       item.StartDate   = body.StartDate.Value;
        if (body.EndDate.HasValue)         item.EndDate     = body.EndDate.Value;
        // 預支款需求日為必填：有帶值才覆寫（不接受清空）
        if (body.AdvanceNeededDate.HasValue) item.AdvanceNeededDate = body.AdvanceNeededDate;
        if (body.Purpose is not null)      item.Purpose     = body.Purpose;
        if (body.ProjectId.HasValue)       item.ProjectId   = body.ProjectId == 0 ? null : body.ProjectId;
        if (body.ProjectId is > 0) await ProjectAccountingClose.EnsureOpenAsync(db, body.ProjectId);

        // 明細項目整組替換（提供 Items 時才更新）
        if (body.Items is { Length: > 0 })
        {
            // 金額合理性（2026-10 安全稽核）：不可為負數
            AmountGuard.EnsureItems(body.Items,
                i => new AmountGuard.ItemAmounts(i.UnitPrice, i.TotalPrice),
                "出差費用明細");

            db.TravelRequestItems.RemoveRange(item.Items);
            var newItems = body.Items.Select((i, idx) => new TravelRequestItem
            {
                TravelRequestId = intId,
                Category  = i.Category,
                SeqNo     = i.SeqNo,
                ItemName  = i.ItemName,
                UnitPrice = i.UnitPrice,
                Quantity  = i.Quantity,
                TotalPrice = i.TotalPrice,
                Note      = i.Note,
                SortOrder = i.SortOrder > 0 ? i.SortOrder : idx,
            }).ToList();
            item.Items      = newItems;
            item.GrandTotal = newItems.Sum(i => i.TotalPrice);
        }

        await db.SaveChangesAsync();

        var dto = await reader.GetByIdAsync(item.Id);
        return new OkObjectResult(ApiResponse.Ok(dto, "Travel request updated."));
    }

    /// <summary>假日執行活動：從 FormData 更新（不含發票/明細，只保留基本欄位、參與者、指定審核者）</summary>
    private async Task<IActionResult> UpdateFromFormDataAsync(HttpRequest req, Guid userId, int intId, string appType)
    {
        var form = await req.ReadFormAsync();

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var item = currentUser?.IsSuperAdmin == true
            ? await db.TravelRequests.Include(x => x.Items).Include(x => x.Participants).ThenInclude(p => p.Dates).FirstOrDefaultAsync(x => x.Id == intId)
            : await db.TravelRequests.Include(x => x.Items).Include(x => x.Participants).ThenInclude(p => p.Dates).FirstOrDefaultAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (item is null) throw AppException.NotFound("TravelRequest");
        // 2026-10 安全修正：路由型別須與資料型別一致（出差 / 假日執行活動共用一張表，不比對會互相冒用退場閘門與重複給付檢查）
        if (item.IsHolidayTravel != (appType == "holiday_travel")) throw AppException.NotFound("TravelRequest");

        if (item.ApprovalStatus != "draft" && item.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned travel requests can be edited.");
        // 2026-10 安全修正：財務已填撥款日（PaidAt）的單據即使被退回，也不可再修改 / 刪除（已撥款是事實，不可被抹除；Superadmin 亦同）
        if (await db.TravelRequestInstallments.AsNoTracking().AnyAsync(i => i.TravelRequestId == item.Id && i.PaidAt != null))
            throw AppException.BadRequest("此申請單已有撥款紀錄，不可修改或刪除，請洽財務。");

        // 基本欄位更新
        var destination = form["destination"].ToString();
        if (!string.IsNullOrEmpty(destination)) item.Destination = destination;

        var datesChanged = false;
        if (DateTime.TryParse(form["startDate"], out var sd) && item.StartDate != sd)
        {
            RequestDateGuard.Ensure(sd, "活動開始日");   // 年份合理性（擋民國年誤植）
            item.StartDate = sd;
            datesChanged = true;
        }
        if (DateTime.TryParse(form["endDate"], out var ed) && item.EndDate != ed)
        {
            RequestDateGuard.Ensure(ed, "活動結束日");
            item.EndDate = ed;
            datesChanged = true;
        }

        // 假日活動：日期變更時同步重算 HolidayDays（行事曆缺資料時退回 0，由 Submit 階段強制驗證）
        if (item.IsHolidayTravel && datesChanged)
        {
            var hasCalendarData = await calendarDayReader.HasDataForRangeAsync(item.StartDate, item.EndDate);
            item.HolidayDays = hasCalendarData
                ? await calendarDayReader.CountHolidaysAsync(item.StartDate, item.EndDate)
                : 0;
        }

        var purpose = form["purpose"].ToString();
        if (!string.IsNullOrEmpty(purpose)) item.Purpose = purpose;
        if (int.TryParse(form["projectId"], out var pid))
            item.ProjectId = pid == 0 ? null : pid;

        // 指定審核者整組替換
        var drJson = form["designatedReviewers"].ToString();
        if (!string.IsNullOrEmpty(drJson))
        {
            var designatedReviewers = JsonSerializer.Deserialize<DesignatedReviewerRequest[]>(drJson, JsonOpts);
            if (designatedReviewers is { Length: > 0 })
            {
                var reviewerIds = designatedReviewers.Select(r => r.ReviewerId).Distinct().ToList();
                var existCount = await db.Users.AsNoTracking().CountAsync(u => reviewerIds.Contains(u.Id));
                if (existCount != reviewerIds.Count)
                    return new BadRequestObjectResult(ApiResponse.Fail("一或多位指定審核者不存在。"));
            }
            var old = await db.RequestDesignatedReviewers
                .Where(r => r.RequestType == appType && r.RequestId == intId)
                .ToListAsync();
            db.RequestDesignatedReviewers.RemoveRange(old);
            if (designatedReviewers is { Length: > 0 })
            {
                db.RequestDesignatedReviewers.AddRange(
                    DesignatedReviewerHelper.BuildEntities(appType, intId, designatedReviewers));
            }
        }

        // 參與者整組替換（含個人參與日期；HolidayDays 為草稿估算，Submit 時權威重算）
        var pJson = form["participants"].ToString();
        if (!string.IsNullOrEmpty(pJson))
        {
            var participants = JsonSerializer.Deserialize<ParticipantRequest[]>(pJson, JsonOpts);
            if (participants is { Length: > 0 })
            {
                var participantIds = participants.Select(p => p.UserId).Distinct().ToList();
                var existCount = await db.Users.AsNoTracking().CountAsync(u => participantIds.Contains(u.Id));
                if (existCount != participantIds.Count)
                    return new BadRequestObjectResult(ApiResponse.Fail("一或多位出差參與者不存在。"));

                // 參與人員必須在職（2026-10 安全稽核）
                await HolidayTravelParticipantGuard.EnsureParticipantsActiveAsync(db, participantIds);

                var dateError = ValidateParticipants(participants, item.StartDate, item.EndDate);
                if (dateError is not null)
                    return new BadRequestObjectResult(ApiResponse.Fail(dateError));
            }
            db.TravelRequestParticipants.RemoveRange(item.Participants);
            if (participants is { Length: > 0 })
            {
                var (hasCalendarData, holidaySet) = participants.Any(p => p.Dates is { Length: > 0 })
                    ? await GetHolidaySetAsync(item.StartDate, item.EndDate)
                    : (false, new HashSet<DateTime>());
                db.TravelRequestParticipants.AddRange(
                    BuildParticipantEntities(intId, participants, holidaySet, hasCalendarData));
            }
        }
        else if (datesChanged && item.Participants.Any(p => p.Dates.Count > 0))
        {
            // 防禦分支：未重送 participants 但活動期間變更 → 剪除落出新區間的日期並重算個人假日天數（含時段權重）
            var (hasCalendarData, holidaySet) = await GetHolidaySetAsync(item.StartDate, item.EndDate);
            foreach (var p in item.Participants)
            {
                if (p.Dates.Count == 0) continue;
                var outOfRange = p.Dates
                    .Where(d => d.Date < item.StartDate.Date || d.Date > item.EndDate.Date)
                    .ToList();
                if (outOfRange.Count > 0)
                {
                    db.TravelRequestParticipantDates.RemoveRange(outOfRange);
                    foreach (var d in outOfRange) p.Dates.Remove(d);
                }
                p.HolidayDays = p.Dates.Count == 0
                    ? null
                    : (hasCalendarData
                        ? p.Dates.Where(d => holidaySet.Contains(d.Date.Date))
                                 .Sum(d => ParticipantDateSlots.Weight(d.Slot))
                        : 0m);
            }
        }

        // 假日活動不再使用明細與發票；若既存資料留有舊 Items，一併清除（含 Blob）
        if (item.Items.Count > 0)
        {
            var oldFileUrls = item.Items
                .Where(i => !string.IsNullOrEmpty(i.FileUrl))
                .Select(i => i.FileUrl!)
                .ToList();

            db.TravelRequestItems.RemoveRange(item.Items);
            item.Items = new List<TravelRequestItem>();

            foreach (var url in oldFileUrls)
            {
                var blobName = blob.ExtractBlobName(url, ContainerName);
                if (blobName is not null)
                    await blob.DeleteAsync(ContainerName, blobName);
            }
        }
        item.GrandTotal = 0m;

        await db.SaveChangesAsync();

        var dto = await reader.GetByIdAsync(item.Id);
        return new OkObjectResult(ApiResponse.Ok(dto, "Travel request updated."));
    }

    public async Task<IActionResult> DeleteAsync(HttpRequest req, string id, bool isHolidayTravel = false)
    {
        var routeAppType = isHolidayTravel ? "holiday_travel" : "travel";
        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var item = currentUser?.IsSuperAdmin == true
            ? await db.TravelRequests.FirstOrDefaultAsync(x => x.Id == intId)
            : await db.TravelRequests.FirstOrDefaultAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (item is null) throw AppException.NotFound("TravelRequest");
        // 2026-10 安全修正：路由型別須與資料型別一致（出差 / 假日執行活動共用一張表，不比對會互相冒用退場閘門與重複給付檢查）
        if (item.IsHolidayTravel != (routeAppType == "holiday_travel")) throw AppException.NotFound("TravelRequest");

        if (item.ApprovalStatus != "draft" && item.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned travel requests can be deleted.");
        // 2026-10 安全修正：財務已填撥款日（PaidAt）的單據即使被退回，也不可再修改 / 刪除（已撥款是事實，不可被抹除；Superadmin 亦同）
        if (await db.TravelRequestInstallments.AsNoTracking().AnyAsync(i => i.TravelRequestId == item.Id && i.PaidAt != null))
            throw AppException.BadRequest("此申請單已有撥款紀錄，不可修改或刪除，請洽財務。");
        // 財務通過後即可先建沖銷，出差單再被退回時底下可能已有沖銷單；FK 為 Cascade，不擋會連沖銷單一起刪掉
        if (await db.TravelWriteOffRecords.AsNoTracking().AnyAsync(w => w.TravelRequestId == item.Id))
            throw AppException.BadRequest("此出差申請已有沖銷單，不可刪除；請先刪除沖銷單，或洽有權限者將此出差申請作廢。");

        // 一併清除此申請單的審核流程足跡（多型關聯無 FK，須手動刪除，否則殘留列會擋住使用者刪除）
        var appType = item.IsHolidayTravel ? "holiday_travel" : "travel";
        db.ApprovalRecords.RemoveRange(
            await db.ApprovalRecords.Where(r => r.ApplicationType == appType && r.ApplicationId == item.Id).ToListAsync());
        db.ApprovalReturnLogs.RemoveRange(
            await db.ApprovalReturnLogs.Where(r => r.ApplicationType == appType && r.ApplicationId == item.Id).ToListAsync());
        db.EscalationOverrides.RemoveRange(
            await db.EscalationOverrides.Where(o => o.ApplicationType == appType && o.ApplicationId == item.Id).ToListAsync());
        db.RequestDesignatedReviewers.RemoveRange(
            await db.RequestDesignatedReviewers.Where(r => r.RequestType == appType && r.RequestId == item.Id).ToListAsync());

        db.TravelRequests.Remove(item);
        await db.SaveChangesAsync();

        return new OkObjectResult(ApiResponse.Ok($"Travel request '{id}' deleted."));
    }

    /// <summary>送出申請（draft → pending）</summary>
    public async Task<IActionResult> SubmitAsync(HttpRequest req, string id, bool isHolidayTravel = false)
    {
        if (await GuardHolidayTravelRetiredAsync(isHolidayTravel) is { } retired) return retired;

        // 根據路由決定申請類型（假日執行活動 vs 一般出差）
        var appType = isHolidayTravel ? "holiday_travel" : "travel";

        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var item = currentUser?.IsSuperAdmin == true
            ? await db.TravelRequests.FirstOrDefaultAsync(x => x.Id == intId)
            : await db.TravelRequests.FirstOrDefaultAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (item is null) throw AppException.NotFound("TravelRequest");
        // 2026-10 安全修正：路由型別須與資料型別一致（出差 / 假日執行活動共用一張表，不比對會互相冒用退場閘門與重複給付檢查）
        if (item.IsHolidayTravel != (appType == "holiday_travel")) throw AppException.NotFound("TravelRequest");

        if (item.ApprovalStatus != "draft" && item.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned travel requests can be submitted.");

        // 過了關帳時間不可再送出此專案的帳務申請（已送簽中的單照常簽核）
        await ProjectAccountingClose.EnsureOpenAsync(db, item.ProjectId);

        // 退場寬限期只為補申請切換前的活動；切換日當天起的假日出勤一律改提〈加班申請〉
        if (isHolidayTravel)
        {
            var switchDate = await scheduleProvider.GetSwitchDateAsync();
            if (HolidayTravelRetirement.InGrace(Clock.Now, switchDate) && item.EndDate.Date >= switchDate!.Value.Date)
                return new BadRequestObjectResult(ApiResponse.Fail(
                    $"〈假日執行活動申請〉僅補受理 {switchDate.Value:yyyy/MM/dd} 以前的活動；"
                  + "此後的假日出勤請改提〈加班申請〉。"));
        }

        // 送簽時才取號：單號日期＝送簽日，草稿不佔號。
        // 退回（returned）重送時已有單號，不可重新配號，否則已流通的單號會被改掉。
        if (string.IsNullOrEmpty(item.RequestNo))
            item.RequestNo = await RequestNoGenerator.NextAsync(
                db.TravelRequests.Select(x => x.RequestNo), isHolidayTravel ? "HTR-" : "TR-", Clock.Now);

        // 送簽日期只在首次送簽寫入：退回（returned）重送不改，與單號規則一致。
        item.SubmittedAt ??= Clock.Now;

        // 送出前確認有明細項目（假日執行活動不需明細）
        if (!isHolidayTravel)
        {
            var hasItems = await db.TravelRequestItems.AnyAsync(i => i.TravelRequestId == intId);
            if (!hasItems)
                return new BadRequestObjectResult(ApiResponse.Fail("出差申請至少需要一筆費用明細項目。"));
        }

        // 假日執行活動：計算 HolidayDays（送出時計算，需確認行事曆資料已匯入）
        if (isHolidayTravel)
        {
            var hasCalendarData = await calendarDayReader.HasDataForRangeAsync(item.StartDate, item.EndDate);
            if (!hasCalendarData)
                return new BadRequestObjectResult(ApiResponse.Fail($"行事曆資料尚未匯入（{item.StartDate:yyyy/MM/dd} ~ {item.EndDate:yyyy/MM/dd}），請聯絡管理員匯入後再送出。"));

            item.HolidayDays = await calendarDayReader.CountHolidaysAsync(item.StartDate, item.EndDate);

            // 參與人員個人假日天數權威重算（有勾選參與日期者 = 勾選日中屬假日的天數；未勾選 = NULL 全程參與）
            var participantsWithDates = await db.TravelRequestParticipants
                .Include(p => p.Dates)
                .Where(p => p.TravelRequestId == item.Id)
                .ToListAsync();
            if (participantsWithDates.Any(p => p.Dates.Count > 0))
            {
                var holidayDates = await calendarDayReader.GetHolidayDatesAsync(item.StartDate, item.EndDate);
                var holidaySet = holidayDates.Select(d => d.Date).ToHashSet();
                foreach (var p in participantsWithDates)
                {
                    // 防禦性剔除落出活動期間的日期（正常流程 Update 已剪除）
                    var outOfRange = p.Dates
                        .Where(d => d.Date < item.StartDate.Date || d.Date > item.EndDate.Date)
                        .ToList();
                    if (outOfRange.Count > 0)
                    {
                        db.TravelRequestParticipantDates.RemoveRange(outOfRange);
                        foreach (var d in outOfRange) p.Dates.Remove(d);
                    }
                    p.HolidayDays = p.Dates.Count == 0
                        ? null
                        : p.Dates.Where(d => holidaySet.Contains(d.Date.Date))
                                 .Sum(d => ParticipantDateSlots.Weight(d.Slot));
                }
            }
        }

        // 假日執行活動（2026-10 安全稽核）：送簽時再驗一次參與人員 ——
        // 在職，且同一人同一假日不得重複出現在另一張非拒絕非草稿的假日活動單 /
        // 已核准的加班費型加班單 / 涵蓋該日的已核准有薪假（原本只有加班費型會「警示」，不擋）。
        if (isHolidayTravel)
        {
            var participantUserIds = await db.TravelRequestParticipants.AsNoTracking()
                .Where(p => p.TravelRequestId == item.Id)
                .Select(p => p.UserId)
                .ToListAsync();
            await HolidayTravelParticipantGuard.EnsureParticipantsActiveAsync(db, participantUserIds);
            await HolidayTravelParticipantGuard.EnsureNoConflictsAsync(
                db, calendarDayReader, workdaysFactory, item.Id, onlyAgainstApproved: false);
        }

        // 退回重送時清除舊審核記錄，重置指定審核者狀態，重新走流程
        // 2026-10 安全修正：不論 draft 或 returned 送出一律清空舊簽核足跡（原只清 returned）。
        // 殘留的舊 approved 紀錄會讓後續關卡誤判「此人已審過」而被自動代簽，未經審核即核准。
        var oldRecords = await db.ApprovalRecords
            .Where(r => r.ApplicationType == appType && r.ApplicationId == item.Id)
            .ToListAsync();
        db.ApprovalRecords.RemoveRange(oldRecords);

        var oldOverrides = await db.EscalationOverrides
            .Where(o => o.ApplicationType == appType && o.ApplicationId == item.Id)
            .ToListAsync();
        db.EscalationOverrides.RemoveRange(oldOverrides);

        // 重置指定審核者狀態為 pending
        var rdrsToReset = await db.RequestDesignatedReviewers
            .Where(r => r.RequestType == appType && r.RequestId == item.Id)
            .ToListAsync();
        foreach (var rdr in rdrsToReset)
        {
            rdr.Status     = "pending";
            rdr.ReviewedAt = null;
            rdr.Comment    = null;
        }

        // Superadmin 無部門歸屬，直接自動核准
        var submitter = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (submitter?.IsSuperAdmin == true)
        {
            item.ApprovalStatus   = "approved";
            item.CurrentStepOrder = 1;
            item.ReviewedAt       = Clock.Now;
            item.ReviewedById     = userId;
            item.ReviewNote       = "系統自動核准（Superadmin）";
            await db.SaveChangesAsync();
            var saDto = await reader.GetByIdAsync(item.Id);
            return new OkObjectResult(ApiResponse.Ok(saDto, "Travel request auto-approved."));
        }

        // 自動關聯簽核流程（依申請人部門挑流程：部門專屬優先，否則退回通用預設）
        if (item.ApprovalItemId is null)
            item.ApprovalItemId = await approvalFlow.ResolveApprovalItemIdAsync(appType, submitter?.DepartmentId);

        // 正規化各 designee 所屬步驟並驗證每個指定審核步驟皆有審核者
        await DesignatedReviewerHelper.ValidateAndNormalizeAsync(db, appType, item.Id, item.ApprovalItemId, userId);
        await db.SaveChangesAsync();

        // 查詢指定審核者清單傳給 ResolveStartingStepAsync（含 ApprovalStepOrder 綁定步驟）
        var designatedReviewers = await DesignatedReviewerHelper.ReadForFlowAsync(db, appType, item.Id);

        // 解析審核步驟（含升級審核邏輯）
        var (startStep, autoApproved, escalation) =
            await approvalFlow.ResolveStartingStepAsync(item.ApprovalItemId, userId, appType, designatedReviewers);

        if (autoApproved)
        {
            item.ApprovalStatus   = "approved";
            item.CurrentStepOrder = startStep;
            item.ReviewedAt       = Clock.Now;
            item.ReviewedById     = userId;
            item.ReviewNote       = "系統自動核准（所有審核步驟皆為申請人本人）";
        }
        else
        {
            item.ApprovalStatus   = "pending";
            item.CurrentStepOrder = startStep;
        }

        // 升級審核：記錄指派的審核者
        if (escalation is not null)
        {
            db.EscalationOverrides.Add(new EscalationOverride
            {
                ApplicationType  = appType,
                ApplicationId    = item.Id,
                StepOrder        = startStep,
                ReviewerId       = escalation.ReviewerId,
                OnBehalfOfUserId = escalation.OnBehalfOfUserId,
                CreatedAt        = Clock.Now,
            });
        }

        await db.SaveChangesAsync();

        // 通知審核者
        if (!autoApproved)
        {
            if (escalation is not null)
                await notifier.NotifySpecificReviewerAsync(appType, item.Id, escalation.ReviewerId, userId, escalation.OnBehalfOfUserId is not null);
            else
            {
                // 指定審核步驟（原生 UseApplicantDesignated 或例外指定審核命中）：讀 designee 快照，
                // 與 ResolveStartingStepAsync 的判定同源，確保不會誤走部門/職稱通知
                bool isDesignatedStep = designatedReviewers.Any(r => r.ApprovalStepOrder == startStep);
                if (isDesignatedStep)
                {
                    var firstReviewer = await db.RequestDesignatedReviewers
                        .AsNoTracking()
                        .Where(r => r.RequestType == appType && r.RequestId == item.Id
                                 && r.ApprovalStepOrder == startStep && r.Status == "pending")
                        .OrderBy(r => r.StepOrder)
                        .FirstOrDefaultAsync();
                    if (firstReviewer is not null)
                        await notifier.NotifySpecificReviewerAsync(appType, item.Id, firstReviewer.ReviewerId, userId, false);
                }
                else
                    await notifier.NotifyReviewersAsync(appType, item.Id, item.ApprovalItemId, startStep, userId);
            }
        }

        var dto = await reader.GetByIdAsync(item.Id);
        var msg = autoApproved ? "Travel request auto-approved." : "Travel request submitted.";
        return new OkObjectResult(ApiResponse.Ok(dto, msg));
    }

    /// <summary>
    /// 新增 / 更新出差撥款分期明細。
    /// 僅財務體系部門或 Superadmin 可操作。
    /// 每筆新填入 PaidAt 的 installment 觸發一次「已撥款」通知。
    /// </summary>
    public async Task<IActionResult> UpsertInstallmentsAsync(HttpRequest req, string id, bool isHolidayTravel = false)
    {
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid ID format."));

        var principal = await jwtService.ValidateRequestAsync(req);
        if (principal is null)
            return new UnauthorizedObjectResult(ApiResponse.Fail("Unauthorized."));

        var userIdStr = principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdStr, out var userId))
            return new UnauthorizedObjectResult(ApiResponse.Fail("Invalid token claims."));

        var user = await db.Users.AsNoTracking().Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return new UnauthorizedObjectResult(ApiResponse.Fail("User not found."));
        if (!user.IsSuperAdmin && !DepartmentCodes.FinancialAndAbove.Contains(user.Department?.Code ?? ""))
            throw AppException.Forbidden("僅財務體系部門或 Superadmin 可設定撥款明細。");

        var tr = await db.TravelRequests
                         .Include(t => t.Installments)
                         .FirstOrDefaultAsync(t => t.Id == intId)
                 ?? throw AppException.NotFound("TravelRequest");
        if (tr.IsHolidayTravel != isHolidayTravel) throw AppException.NotFound("TravelRequest");

        // 2026-11-09 業務決議：財務為最終撥款環節，可操作全部單據的撥款明細（含自己送出的），
        // 撤銷 2026-10「申請人不可操作自己單據」的限制。進入權限仍限財務部門 / Superadmin（見上方）。

        if (tr.ApprovalStatus != "approved")
            return new BadRequestObjectResult(ApiResponse.Fail("只有已核准的出差申請可以設定撥款明細。"));

        var body = await req.ReadFromJsonAsync<UpsertInstallmentsRequest>(JsonOpts);
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        // 共用 validate + diff（不 SaveChanges）
        var newlyPaid = InstallmentUpsertService.Apply(
            db, tr.Installments, body.Installments, tr.GrandTotal, userId,
            () => new TravelRequestInstallment { TravelRequestId = tr.Id });

        await db.SaveChangesAsync();

        if (tr.EmployeeId.HasValue)
            foreach (var np in newlyPaid)
                await notifier.NotifyApplicantPaidAsync(
                    "travel", tr.Id, tr.EmployeeId.Value, np.Amount, np.PaidAt,
                    installmentNo: np.InstallmentNo, totalInstallments: np.TotalInstallments);

        return new OkObjectResult(ApiResponse.Ok(
            new { tr.Id, InstallmentCount = body.Installments.Count },
            $"已更新 {body.Installments.Count} 筆撥款明細。"));
    }

    // ── 假日天數查詢 ────────────────────────────────────────────────────────────

    /// <summary>查詢日期範圍內的假日天數（依行事曆資料）</summary>
    public async Task<IActionResult> CountHolidaysAsync(HttpRequest req)
    {
        if (!DateTime.TryParse(req.Query["startDate"], out var startDate) ||
            !DateTime.TryParse(req.Query["endDate"], out var endDate))
            return new BadRequestObjectResult(ApiResponse.Fail("請提供 startDate 和 endDate 參數。"));

        if (endDate < startDate)
            return new BadRequestObjectResult(ApiResponse.Fail("endDate 不可早於 startDate。"));

        var hasData = await calendarDayReader.HasDataForRangeAsync(startDate, endDate);
        if (!hasData)
            return new OkObjectResult(ApiResponse.Ok(new { holidayDays = (int?)null, hasCalendarData = false },
                "行事曆資料尚未匯入。"));

        var holidayDates = await calendarDayReader.GetHolidayDatesAsync(startDate, endDate);
        return new OkObjectResult(ApiResponse.Ok(new
        {
            holidayDays = holidayDates.Count,
            hasCalendarData = true,
            holidayDates = holidayDates.Select(d => d.ToString("yyyy-MM-dd")).ToArray(),
        }));
    }

    // ── Helper ──────────────────────────────────────────────────────────────────

    /// <summary>從 JWT Bearer Token 取出 sub claim 作為使用者 GUID</summary>
    private async Task<Guid> GetUserIdAsync(HttpRequest req)
    {
        var principal = await jwtService.ValidateRequestAsync(req);
        var userIdStr = principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdStr, out var userId))
            throw AppException.Unauthorized("Invalid token claims.");
        return userId;
    }

    /// <summary>
    /// 驗證參與人員：同一人不可重複列入、參與日期必須落在活動期間內、時段值合法、
    /// 且同一人同一天不重複（同日重複會撞唯一索引 (ParticipantId, Date) 變成 500，這裡先擋成 400）。
    /// 回傳錯誤訊息（null = 通過）。
    ///
    /// ⚠ 同一人重複列入（2026-09）：DB 已有唯一索引 (TravelRequestId, UserId) 擋住，
    /// 但撞索引是 500；這裡先擋成 400 給出可讀訊息。申請人自 2026-09 起不再自動計入、
    /// 要領津貼得自行列入清單，重複列入的機會因此變高（前端下拉亦排除已選過的人）。
    /// </summary>
    private static string? ValidateParticipants(ParticipantRequest[] participants, DateTime startDate, DateTime endDate)
    {
        if (participants.Select(p => p.UserId).Distinct().Count() != participants.Length)
            return "同一位人員不可重複列入參與執行人員。";

        foreach (var p in participants)
        {
            if (p.Dates is not { Length: > 0 }) continue;

            if (p.Dates.Any(d => d.Date.Date < startDate.Date || d.Date.Date > endDate.Date))
                return "參與日期必須落在活動期間內。";

            if (p.Dates.Any(d => !ParticipantDateSlots.IsValid(d.Slot)))
                return "參與時段只能是 full / am / pm。";

            if (p.Dates.Select(d => d.Date.Date).Distinct().Count() != p.Dates.Length)
                return "同一位人員的同一天不可重複指定參與時段。";
        }
        return null;
    }

    /// <summary>
    /// 建立參與人員 entity（含參與日期子集合）。
    /// 日期正規化（.Date）+ 依日期去重 + 排序；時段正規化為 full / am / pm。
    /// HolidayDays：無勾選日期 = NULL（全程參與），
    /// 有勾選 = Σ(勾選日 ∩ 行事曆假日 的時段權重，full=1.0 / am=pm=0.5)（行事曆缺資料時先存 0，Submit 時權威重算）。
    /// </summary>
    private static List<TravelRequestParticipant> BuildParticipantEntities(
        int travelRequestId, ParticipantRequest[] participants,
        HashSet<DateTime> holidaySet, bool hasCalendarData)
    {
        return participants.Select(p =>
        {
            var dates = (p.Dates ?? Array.Empty<ParticipantDateRequest>())
                .Select(d => new { Date = d.Date.Date, Slot = ParticipantDateSlots.Normalize(d.Slot) })
                .GroupBy(d => d.Date)          // 同日只留一列（唯一索引保護；已於 Validate 擋下）
                .Select(g => g.First())
                .OrderBy(d => d.Date)
                .ToList();
            return new TravelRequestParticipant
            {
                TravelRequestId = travelRequestId,
                UserId          = p.UserId,
                SortOrder       = p.SortOrder,
                HolidayDays     = dates.Count == 0
                    ? null
                    : (hasCalendarData
                        ? dates.Where(d => holidaySet.Contains(d.Date))
                               .Sum(d => ParticipantDateSlots.Weight(d.Slot))
                        : 0m),
                Dates           = dates
                    .Select(d => new TravelRequestParticipantDate { Date = d.Date, Slot = d.Slot })
                    .ToList(),
            };
        }).ToList();
    }

    /// <summary>撈取活動期間內的假日集合（僅在有參與者勾選日期時查詢；回傳 hasCalendarData + 假日 Set）</summary>
    private async Task<(bool HasCalendarData, HashSet<DateTime> HolidaySet)> GetHolidaySetAsync(
        DateTime startDate, DateTime endDate)
    {
        var hasData = await calendarDayReader.HasDataForRangeAsync(startDate, endDate);
        if (!hasData) return (false, new HashSet<DateTime>());
        var dates = await calendarDayReader.GetHolidayDatesAsync(startDate, endDate);
        return (true, dates.Select(d => d.Date).ToHashSet());
    }
}
