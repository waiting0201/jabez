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

namespace Jabez.Api.Handlers;

/// <summary>
/// GET    /overtime-requests           → 列表（支援 ?status=&amp;date=YYYY-MM-DD 篩選，回傳當前使用者資料）
/// POST   /overtime-requests           → 新增（EmployeeId 由 JWT 決定）
/// GET    /overtime-requests/{id}      → 單筆
/// PUT    /overtime-requests/{id}      → 更新（僅 draft 才允許）
/// DELETE /overtime-requests/{id}      → 刪除（僅 draft 才允許）
/// PATCH  /overtime-requests/{id}/submit → 送出（draft → pending）
/// GET    /overtime-requests/estimate    → 加班費即時試算（僅本人）
/// GET    /overtime-requests/post-hoc-context?date= → 事後申請資格 / 預填資料（僅本人）
/// </summary>
public sealed class OvertimeRequestHandler(
    AppDbContext db,
    IOvertimeRequestReadService reader,
    IJwtService jwtService,
    IApprovalNotificationService notifier,
    IApprovalFlowService approvalFlow,
    ICalendarDayReadService calendarReader,
    IWorkPatternReadService workPattern,
    IShiftScheduleReadService shiftSchedule,
    IWorkdayScheduleProvider scheduleProvider,
    IEmployeeWorkdaysFactory workdaysFactory)
{
    public async Task<IActionResult> GetAllAsync(HttpRequest req)
    {
        var userId = await GetUserIdAsync(req);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        Guid? filterUserId = user?.IsSuperAdmin == true ? null : userId;
        var statusParam = req.Query["status"].ToString();
        var dateParam   = req.Query["date"].ToString();

        // 若有 status 或 date 查詢參數，走篩選路徑並以當前使用者身分過濾
        bool hasFilter = !string.IsNullOrEmpty(statusParam) || !string.IsNullOrEmpty(dateParam);
        if (hasFilter)
        {
            string?   status = string.IsNullOrEmpty(statusParam) ? null : statusParam;
            DateOnly? date   = DateOnly.TryParse(dateParam, out var d) ? d : (DateOnly?)null;

            var filtered = await reader.GetFilteredAsync(status, date, filterUserId);
            return new OkObjectResult(ApiResponse.Ok(filtered));
        }

        // 預設分頁列表
        int page     = int.TryParse(req.Query["page"],     out var p)  ? Math.Max(1, p)         : 1;
        int pageSize = int.TryParse(req.Query["pageSize"], out var ps) ? Math.Clamp(ps, 1, 100) : 20;
        var result = await reader.GetPagedAsync(page, pageSize, filterUserId);
        return new OkObjectResult(ApiResponse.Ok(result));
    }

    public async Task<IActionResult> GetByIdAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid overtime request ID format."));

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var exists = user?.IsSuperAdmin == true
            ? await db.OvertimeRequests.AnyAsync(x => x.Id == intId)
            : await db.OvertimeRequests.AnyAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (!exists)
            return new NotFoundObjectResult(ApiResponse.Fail("Overtime request not found."));

        var item = await reader.GetByIdAsync(intId);
        return new OkObjectResult(ApiResponse.Ok(item));
    }

    public async Task<IActionResult> CreateAsync(HttpRequest req)
    {
        // BUG-04: EmployeeId 由 JWT 中的 sub claim 決定，不信任客戶端傳入的值
        var employeeId = await GetUserIdAsync(req);

        var body = await req.ReadFromJsonAsync<CreateOvertimeRequestRequest>();
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        if (body.OvertimeDate == default)
            return new BadRequestObjectResult(ApiResponse.Fail("OvertimeDate is required."));

        // 年份合理性（擋民國年誤植：0115-09-06 這種單子送出後打卡頁永遠撈不到）
        RequestDateGuard.Ensure(body.OvertimeDate, "加班日期");

        if (string.IsNullOrWhiteSpace(body.Reason))
            return new BadRequestObjectResult(ApiResponse.Fail("Reason is required."));

        // 關聯專案明細（必填，至少一列）；父表 EstimatedHours 為其合計快取
        var projectRows = await BuildProjectsAsync(body.Projects);

        // 超出加班上限一律於此擋下（見 GuardOvertimeHoursAsync）
        await GuardOvertimeHoursAsync(employeeId, body.OvertimeDate, projectRows.Sum(r => r.EstimatedHours));

        // 送件檢查：補登期限 / 同日唯一 / 每月上限（見 OvertimeRequestGuard）
        await GuardSubmissionRulesAsync(employeeId, body.OvertimeDate, projectRows.Sum(r => r.EstimatedHours), excludeId: null,
            isPostHoc: OvertimeRequestKinds.Normalize(body.RequestKind) == OvertimeRequestKinds.PostHoc);

        // 申請類別；事後申請另驗資格 / 起訖 / 專案時數（normal 時起訖一律清空）
        var requestKind = OvertimeRequestKinds.Normalize(body.RequestKind);
        var actualStart = requestKind == OvertimeRequestKinds.PostHoc ? body.ActualStartTime : null;
        var actualEnd   = requestKind == OvertimeRequestKinds.PostHoc ? body.ActualEndTime   : null;
        if (requestKind == OvertimeRequestKinds.PostHoc)
            await OvertimeRequestGuard.EnsurePostHocAsync(db, calendarReader, shiftSchedule, scheduleProvider, workdaysFactory,
                employeeId, body.OvertimeDate, actualStart, actualEnd, projectRows.Sum(r => r.EstimatedHours));

        // 指定審核者存在性驗證
        if (body.DesignatedReviewers is { Length: > 0 })
        {
            var reviewerIds = body.DesignatedReviewers.Select(r => r.ReviewerId).Distinct().ToList();
            var existCount = await db.Users.AsNoTracking().CountAsync(u => reviewerIds.Contains(u.Id));
            if (existCount != reviewerIds.Count)
                return new BadRequestObjectResult(ApiResponse.Fail("一或多位指定審核者不存在。"));
        }

        var item = new OvertimeRequest
        {
            EmployeeId     = employeeId,   // 強制使用 JWT 身分，忽略 body.EmployeeId
            // ApprovalItemId 不採用前端值：一律於 SubmitAsync 依申請人部門解析（防止竄改流程）
            OvertimeDate   = body.OvertimeDate,
            EstimatedHours = projectRows.Sum(r => r.EstimatedHours),
            // 防灌工時（2026-10）：新單的給付基準＝依實際加班打卡結算，建立時為 0（沒打加班卡＝不給付）。
            // 舊單此欄為 null（沿用 EstimatedHours），見 OvertimeSettlement。
            SettledHours   = 0m,
            // 補償方式二擇一；未知值正規化為補休（安全側，寧可少發現金也不可雙重給付）
            CompensationType = OvertimeCompensationService.Normalize(body.CompensationType),
            Reason         = body.Reason,
            RequestKind    = requestKind,
            ActualStartTime = actualStart,
            ActualEndTime   = actualEnd,
            ApprovalStatus = "draft",
            CreatedAt      = Clock.Now,
            Projects       = projectRows,   // EF 一併插入並自動填 FK
        };
        db.OvertimeRequests.Add(item);
        await db.SaveChangesAsync();

        // 儲存指定審核者
        if (body.DesignatedReviewers is { Length: > 0 })
        {
            db.RequestDesignatedReviewers.AddRange(
                DesignatedReviewerHelper.BuildEntities("overtime", item.Id, body.DesignatedReviewers));
            await db.SaveChangesAsync();
        }

        var dto = await reader.GetByIdAsync(item.Id);
        return new ObjectResult(ApiResponse.Ok(dto, "Overtime request created.")) { StatusCode = 201 };
    }

    public async Task<IActionResult> UpdateAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid overtime request ID format."));

        var body = await req.ReadFromJsonAsync<UpdateOvertimeRequestRequest>();
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var item = currentUser?.IsSuperAdmin == true
            ? await db.OvertimeRequests.Include(x => x.Projects).FirstOrDefaultAsync(x => x.Id == intId)
            : await db.OvertimeRequests.Include(x => x.Projects).FirstOrDefaultAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (item is null) throw AppException.NotFound("OvertimeRequest");

        if (item.ApprovalStatus != "draft" && item.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned overtime requests can be edited.");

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
                .Where(r => r.RequestType == "overtime" && r.RequestId == intId)
                .ToListAsync();
            db.RequestDesignatedReviewers.RemoveRange(old);
            if (body.DesignatedReviewers.Length > 0)
            {
                db.RequestDesignatedReviewers.AddRange(
                    DesignatedReviewerHelper.BuildEntities("overtime", intId, body.DesignatedReviewers));
            }
        }

        // 關聯專案整批替換（必填，不支援省略；一併重算父表 EstimatedHours 合計快取）
        var projectRows = await BuildProjectsAsync(body.Projects);
        db.OvertimeRequestProjects.RemoveRange(item.Projects);
        projectRows.ForEach(p => p.OvertimeRequestId = item.Id);
        await db.OvertimeRequestProjects.AddRangeAsync(projectRows);
        item.EstimatedHours = projectRows.Sum(r => r.EstimatedHours);

        // 年份合理性（擋民國年誤植，比照 CreateAsync）
        RequestDateGuard.Ensure(body.OvertimeDate, "加班日期");

        if (body.OvertimeDate.HasValue)    item.OvertimeDate    = body.OvertimeDate.Value;
        if (body.Reason is not null)       item.Reason          = body.Reason;
        if (body.CompensationType is not null)
            item.CompensationType = OvertimeCompensationService.Normalize(body.CompensationType);

        // 申請類別 / 事後申請起訖：kind 為 null＝不變更；事後申請起訖整組以 body 為準，normal 一律清空
        if (body.RequestKind is not null)
            item.RequestKind = OvertimeRequestKinds.Normalize(body.RequestKind);
        if (item.RequestKind == OvertimeRequestKinds.PostHoc)
        {
            item.ActualStartTime = body.ActualStartTime;
            item.ActualEndTime   = body.ActualEndTime;
        }
        else
        {
            item.ActualStartTime = null;
            item.ActualEndTime   = null;
        }

        // 超出加班上限一律於此擋下（見 GuardOvertimeHoursAsync）
        await GuardOvertimeHoursAsync(item.EmployeeId!.Value, item.OvertimeDate, item.EstimatedHours);

        // 送件檢查（編輯自己這張不算同日重複，故排除 item.Id）
        await GuardSubmissionRulesAsync(item.EmployeeId!.Value, item.OvertimeDate, item.EstimatedHours, excludeId: item.Id,
            isPostHoc: item.RequestKind == OvertimeRequestKinds.PostHoc);

        if (item.RequestKind == OvertimeRequestKinds.PostHoc)
            await OvertimeRequestGuard.EnsurePostHocAsync(db, calendarReader, shiftSchedule, scheduleProvider, workdaysFactory,
                item.EmployeeId!.Value, item.OvertimeDate, item.ActualStartTime, item.ActualEndTime, item.EstimatedHours);

        // 日期 / 時數 / 補償方式任一可能已變動 → 舊的加班費快照必須失效，重新送簽時再算一次
        OvertimeCompensationService.ClearSnapshot(item);

        // 補休 lot 同理收掉（進得來的只有 draft / returned，理論上不該有 lot，此處為防呆）
        await CompensatoryLotService.RevokeAsync(db, item.Id);

        await db.SaveChangesAsync();

        var dto = await reader.GetByIdAsync(item.Id);
        return new OkObjectResult(ApiResponse.Ok(dto, "Overtime request updated."));
    }

    public async Task<IActionResult> DeleteAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid overtime request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var item = currentUser?.IsSuperAdmin == true
            ? await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == intId)
            : await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (item is null) throw AppException.NotFound("OvertimeRequest");

        if (item.ApprovalStatus != "draft" && item.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned overtime requests can be deleted.");

        // 一併清除此申請單的審核流程足跡（多型關聯無 FK，須手動刪除，否則殘留列會擋住使用者刪除）
        // 註：OvertimeRequestProjects 有真 FK + Cascade，由 DB 連帶刪除，無須手動處理。
        db.ApprovalRecords.RemoveRange(
            await db.ApprovalRecords.Where(r => r.ApplicationType == "overtime" && r.ApplicationId == item.Id).ToListAsync());
        db.ApprovalReturnLogs.RemoveRange(
            await db.ApprovalReturnLogs.Where(r => r.ApplicationType == "overtime" && r.ApplicationId == item.Id).ToListAsync());
        db.EscalationOverrides.RemoveRange(
            await db.EscalationOverrides.Where(o => o.ApplicationType == "overtime" && o.ApplicationId == item.Id).ToListAsync());
        db.RequestDesignatedReviewers.RemoveRange(
            await db.RequestDesignatedReviewers.Where(r => r.RequestType == "overtime" && r.RequestId == item.Id).ToListAsync());

        // 補休 lot：SourceOvertimeRequestId 的 FK 是 NoAction，殘留列會擋住刪單。
        // 已被扣抵過的 lot 由 RevokeAsync 保留、只歸零剩餘時數（扣抵紀錄指向已核准的補休假單，
        // 刪掉會讓那張假單變成憑空來的補休）—— 但那種 lot 的來源單必為 approved，
        // 而 approved 的加班單本來就刪不掉，故此處實際上一律是直接刪除。
        await CompensatoryLotService.RevokeAsync(db, item.Id);

        db.OvertimeRequests.Remove(item);
        await db.SaveChangesAsync();

        return new OkObjectResult(ApiResponse.Ok($"Overtime request '{id}' deleted."));
    }

    /// <summary>送出申請（draft → pending）</summary>
    public async Task<IActionResult> SubmitAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid overtime request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var item = currentUser?.IsSuperAdmin == true
            ? await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == intId)
            : await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == intId && x.EmployeeId == userId);
        if (item is null) throw AppException.NotFound("OvertimeRequest");

        if (item.ApprovalStatus != "draft" && item.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned overtime requests can be submitted.");

        // 超出加班上限一律於此擋下（見 GuardOvertimeHoursAsync）。
        // Create / Update 已擋過一次，這裡是最後一道防線 —— 例如活動日排定於建單後才變動，
        // 或退回（returned）重送時日別已與建單當下不同。
        await GuardOvertimeHoursAsync(item.EmployeeId!.Value, item.OvertimeDate, item.EstimatedHours);

        // 送件檢查：Create / Update 之後日期可能過期（草稿放了幾天）、同日可能已另有一張、請假或月上限可能已變動，
        // 這裡是最後一道防線。
        await GuardSubmissionRulesAsync(item.EmployeeId!.Value, item.OvertimeDate, item.EstimatedHours, excludeId: item.Id,
            isPostHoc: item.RequestKind == OvertimeRequestKinds.PostHoc);

        // 事後申請：草稿放了幾天後可能已超過「加班日後一個工作日」期限、或當日已被補了加班卡，送簽時再驗一次
        if (item.RequestKind == OvertimeRequestKinds.PostHoc)
            await OvertimeRequestGuard.EnsurePostHocAsync(db, calendarReader, shiftSchedule, scheduleProvider, workdaysFactory,
                item.EmployeeId!.Value, item.OvertimeDate, item.ActualStartTime, item.ActualEndTime, item.EstimatedHours);

        // 上線前建立的草稿 / 退回單（SettledHours 為 null）在此併入新制：它們還沒核准過、沒有任何給付歷史，
        // 併入不會改動歷史月份薪資；若留 null，同一個漏洞（只填申請單、不打卡也領錢）會一直開著。
        // 已送簽（pending）的舊單不在此列 —— 它們不經過這裡，維持 null。
        item.SettledHours ??= 0m;

        // 送簽時才取號：單號日期＝送簽日，草稿不佔號。
        // 退回（returned）重送時已有單號，不可重新配號，否則已流通的單號會被改掉。
        if (string.IsNullOrEmpty(item.RequestNo))
            item.RequestNo = await RequestNoGenerator.NextAsync(
                db.OvertimeRequests.Select(x => x.RequestNo), "OT-", Clock.Now);

        // 送簽日期只在首次送簽寫入：退回（returned）重送不改，與單號規則一致。
        item.SubmittedAt ??= Clock.Now;

        // 退回重送時清除舊審核記錄，重置指定審核者狀態，重新走流程
        // 2026-10 安全修正：不論 draft 或 returned 送出一律清空舊簽核足跡（原只清 returned）。
        // 殘留的舊 approved 紀錄會讓後續關卡誤判「此人已審過」而被自動代簽，未經審核即核准。
        var oldRecords = await db.ApprovalRecords
            .Where(r => r.ApplicationType == "overtime" && r.ApplicationId == item.Id)
            .ToListAsync();
        db.ApprovalRecords.RemoveRange(oldRecords);

        var oldOverrides = await db.EscalationOverrides
            .Where(o => o.ApplicationType == "overtime" && o.ApplicationId == item.Id)
            .ToListAsync();
        db.EscalationOverrides.RemoveRange(oldOverrides);

        // 重置指定審核者狀態為 pending
        var rdrsToReset = await db.RequestDesignatedReviewers
            .Where(r => r.RequestType == "overtime" && r.RequestId == item.Id)
            .ToListAsync();
        foreach (var rdr in rdrsToReset)
        {
            rdr.Status     = "pending";
            rdr.ReviewedAt = null;
            rdr.Comment    = null;
        }

        // 加班費快照：在所有核准分支之前算一次，讓「一般送審 / Superadmin 自動核准 / 全自審自動核准」
        // 三個出口都帶著快照。送審中的單也必須寫 —— 簽核台顯示的**分段計酬級距**是由
        // PayableHours + IsHolidayOvertime 導出的，不寫這兩欄，審核者連時數結構都看不到。
        // （2026-09 起簽核台刻意不顯示金額本身，見 OvertimeTaskDetailDto 註解。）
        await OvertimeCompensationService.ApplyAsync(db, shiftSchedule, scheduleProvider, item);

        // Superadmin 無部門歸屬，直接自動核准
        var submitter = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (submitter?.IsSuperAdmin == true)
        {
            item.ApprovalStatus   = "approved";
            item.CurrentStepOrder = 1;
            item.ReviewedAt       = Clock.Now;
            item.ReviewedById     = userId;
            item.ReviewNote       = "系統自動核准（Superadmin）";
            // 已改為 approved：以結算時數（新單為 0）重算加班費快照，覆蓋上面以申請時數算的送簽預估值
            await OvertimeCompensationService.ApplyAsync(db, shiftSchedule, scheduleProvider, item);
            await CompensatoryLotService.ApplyAsync(db, shiftSchedule, scheduleProvider, item);
            // 事後申請：Superadmin 自動核准同樣要把起訖寫入出缺勤（終局核准出口之一）
            await PostHocOvertimeService.ApplyOnApprovalAsync(db, shiftSchedule, scheduleProvider, item, userId);
            await db.SaveChangesAsync();
            var saDto = await reader.GetByIdAsync(item.Id);
            return new OkObjectResult(ApiResponse.Ok(saDto, "Overtime request auto-approved."));
        }

        // 自動關聯簽核流程（依申請人部門挑流程：部門專屬優先，否則退回通用預設）
        if (item.ApprovalItemId is null)
            item.ApprovalItemId = await approvalFlow.ResolveApprovalItemIdAsync("overtime", submitter?.DepartmentId);

        // 正規化各 designee 所屬步驟並驗證每個指定審核步驟皆有審核者
        await DesignatedReviewerHelper.ValidateAndNormalizeAsync(db, "overtime", item.Id, item.ApprovalItemId, userId);
        await db.SaveChangesAsync();

        // 查詢指定審核者清單傳給 ResolveStartingStepAsync（含 ApprovalStepOrder 綁定步驟）
        var designatedReviewers = await DesignatedReviewerHelper.ReadForFlowAsync(db, "overtime", item.Id);

        // 解析審核步驟（含升級審核邏輯）
        var (startStep, autoApproved, escalation) =
            await approvalFlow.ResolveStartingStepAsync(item.ApprovalItemId, userId, "overtime", designatedReviewers);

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

        // 已改為 approved（全自審自動核准）：以結算時數重算加班費快照，覆蓋送簽時以申請時數算的預估值
        if (item.ApprovalStatus == "approved")
            await OvertimeCompensationService.ApplyAsync(db, shiftSchedule, scheduleProvider, item);

        // 補休 lot：只有終局核准（此處為「全自審自動核准」出口）才開，pending 不開 ——
        // 未核准的加班時數還不是已賺得的補休。ApplyAsync 內部自行判斷狀態，故無條件呼叫。
        await CompensatoryLotService.ApplyAsync(db, shiftSchedule, scheduleProvider, item);

        // 事後申請：全自審自動核准（終局核准出口之一）也要寫入出缺勤；非 approved 時為 no-op
        await PostHocOvertimeService.ApplyOnApprovalAsync(db, shiftSchedule, scheduleProvider, item, userId);

        // 升級審核：記錄指派的審核者
        if (escalation is not null)
        {
            db.EscalationOverrides.Add(new EscalationOverride
            {
                ApplicationType  = "overtime",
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
                await notifier.NotifySpecificReviewerAsync("overtime", item.Id, escalation.ReviewerId, userId, escalation.OnBehalfOfUserId is not null);
            else
            {
                // 指定審核步驟（原生 UseApplicantDesignated 或例外指定審核命中）：讀 designee 快照，
                // 與 ResolveStartingStepAsync 的判定同源，確保不會誤走部門/職稱通知
                bool isDesignatedStep = designatedReviewers.Any(r => r.ApprovalStepOrder == startStep);
                if (isDesignatedStep)
                {
                    var firstReviewer = await db.RequestDesignatedReviewers
                        .AsNoTracking()
                        .Where(r => r.RequestType == "overtime" && r.RequestId == item.Id
                                 && r.ApprovalStepOrder == startStep && r.Status == "pending")
                        .OrderBy(r => r.StepOrder)
                        .FirstOrDefaultAsync();
                    if (firstReviewer is not null)
                        await notifier.NotifySpecificReviewerAsync("overtime", item.Id, firstReviewer.ReviewerId, userId, false);
                }
                else
                    await notifier.NotifyReviewersAsync("overtime", item.Id, item.ApprovalItemId, startStep, userId);
            }
        }

        var dto = await reader.GetByIdAsync(item.Id);
        var msg = autoApproved ? "Overtime request auto-approved." : "Overtime request submitted.";
        return new OkObjectResult(ApiResponse.Ok(dto, msg));
    }

    /// <summary>
    /// GET /overtime-requests/estimate?date=&amp;hours= → 加班費即時試算（表單用）。
    /// </summary>
    /// <remarks>
    /// 對象一律取 JWT 的 sub，端點**刻意不接受 employeeId** —— 回傳含時薪，可反推底薪。
    /// 權限沿用 overtime-requests:read（能填加班單的人本來就持有），不另開權限碼。
    /// 比照 GET /leave-requests/working-days 的輕量端點模式：重用 CalendarDayReadService，
    /// 避免把後台行事曆權限強加給申請人。
    /// </remarks>
    public async Task<IActionResult> EstimateAsync(HttpRequest req)
    {
        var userId = await GetUserIdAsync(req);

        if (!DateTime.TryParse(req.Query["date"], out var date))
            return new BadRequestObjectResult(ApiResponse.Fail("請提供有效的加班日期。"));

        if (!decimal.TryParse(req.Query["hours"], out var hours) || hours <= 0)
            return new BadRequestObjectResult(ApiResponse.Fail("請提供有效的加班時數。"));

        hours = Math.Min(hours, 24m);   // 上界防呆

        // 時薪基礎＝全薪（底薪 + 伙食費 + 加班費(免稅)，2026-12）
        var salary = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.BaseSalary, u.MealAllowance, u.OvertimePay })
            .FirstOrDefaultAsync();
        var fullSalary = salary is null ? 0m : FullSalary.Of(salary.BaseSalary, salary.MealAllowance, salary.OvertimePay);

        var estimate = await OvertimePayCalculator.CalculateAsync(
            shiftSchedule, scheduleProvider, fullSalary, userId, date, hours);

        // 同日已有已核准的假日執行活動 → 假日津貼與加班費可能就同一段工時雙重給付，前端顯示警示
        var conflict = await OvertimeCompensationService.HasHolidayTravelConflictAsync(db, userId, date);

        return new OkObjectResult(ApiResponse.Ok(estimate with { HasHolidayTravelConflict = conflict }));
    }

    /// <summary>
    /// GET /overtime-requests/post-hoc-context?date=yyyy-MM-dd → 事後申請資格與預填資料（表單用，僅本人）。
    /// eligible ＝ 今天未超過「加班日後一個工作日」（deadline）∧ 當日有紀錄 ∧ 已親自打下班卡（非系統補卡；非上班日或全天請假日免）∧ 尚無加班打卡。
    /// 對象一律取 JWT sub，不接受 employeeId。regularEnd＝該日正常上班時段終點（預填「實際加班開始」用），非工作日為 null。
    /// </summary>
    public async Task<IActionResult> GetPostHocContextAsync(HttpRequest req)
    {
        var userId = await GetUserIdAsync(req);

        if (!DateTime.TryParse(req.Query["date"], out var date))
            return new BadRequestObjectResult(ApiResponse.Fail("請提供有效的加班日期。"));
        var day = date.Date;

        var (eligible, reason, record, deadline) = await OvertimeRequestGuard.EvaluatePostHocEligibilityAsync(db, calendarReader, shiftSchedule, workdaysFactory, userId, day);

        // 非上班日 RegularWindowFor 回 null，故不必以「有無紀錄」為前提（休假日事後申請可無出缺勤紀錄）
        var dayType    = await shiftSchedule.ResolveDayTypeAsync(userId, day);
        var schedule   = await scheduleProvider.ForAsync(day);
        DateTime? regularEnd = OvertimeSettlement.RegularWindowFor(day, dayType, schedule)?.End;

        return new OkObjectResult(ApiResponse.Ok(new OvertimePostHocContextDto(
            eligible,
            reason,
            record?.ClockOutTime,
            record?.IsClockOutAuto ?? false,
            regularEnd,
            record is not null && (record.OvertimeStartTime is not null || record.OvertimeEndTime is not null),
            deadline)));
    }

    // ── Helper ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// 加班申請 Create / Update / Submit 共用擋件：加班時數超出計酬上限
    /// （四週彈性工時 2026-09 起改為擋件，不分補休或加班費 ——
    /// 工時上限是勞基法規範本身，與員工選擇補休或領加班費無關，不擋等於系統放行違法排班）。
    /// 與切換日無關：ResolveDayContextAsync 內部本就把切換日前的日別收斂回 work / rest_day，
    /// 沿用相同的 4 / 12 小時上限。
    /// </summary>
    private async Task GuardOvertimeHoursAsync(Guid ownerId, DateTime overtimeDate, decimal hours)
    {
        var (dayType, isAssignee) = await OvertimePayCalculator.ResolveDayContextAsync(
            shiftSchedule, scheduleProvider, ownerId, overtimeDate);

        if (OvertimePayCalculator.ExceedsCap(hours, dayType, isAssignee))
            throw AppException.BadRequest(OvertimePayCalculator.CapMessage(dayType, isAssignee));
    }

    /// <summary>
    /// 加班申請送件檢查（Create / Update / Submit 共用，2026-10 防灌工時）：
    /// 補登期限（7 天）→ 同日唯一 → 例假日 → 每月上限 → 每期（三個月）上限。規則細節見 <see cref="OvertimeRequestGuard"/>。
    /// <paramref name="excludeId"/>＝編輯 / 送簽中的單自己（Create 為 null）。
    /// <paramref name="isPostHoc"/>＝事後申請：不套 7 天補登期限，改由 <c>EnsurePostHocAsync</c> 的「加班日後一個工作日」期限把關
    /// （春節等長假後的第一個工作日可能距加班日超過 7 天）。
    /// </summary>
    private async Task GuardSubmissionRulesAsync(Guid ownerId, DateTime overtimeDate, decimal hours, int? excludeId, bool isPostHoc)
    {
        if (!isPostHoc) OvertimeRequestGuard.EnsureBackdate(overtimeDate);
        await OvertimeRequestGuard.EnsureNoDuplicateAsync(db, ownerId, overtimeDate, excludeId);
        // 例假日依法嚴禁出勤，連加班申請都不給提（2026-12 補上送件端；原本只有打加班卡時擋）。
        // 例假日只來自四週彈性工時的個人排班，切換日前不會出現。全天請假的上班日則可照常申請。
        if (!ClockDayPolicy.AllowsOvertimeRequest(await shiftSchedule.ResolveDayTypeAsync(ownerId, overtimeDate.Date)))
            throw AppException.BadRequest(
                $"{overtimeDate:yyyy/MM/dd} 為您排定的例假日，依法嚴禁出勤與加班，不可申請加班。");
        await OvertimeRequestGuard.EnsureMonthlyLimitAsync(db, ownerId, overtimeDate, hours, excludeId);
        await OvertimeRequestGuard.EnsureQuarterlyLimitAsync(db, ownerId, overtimeDate, hours, excludeId);
        // 反向重複給付：同日已列為假日執行活動參與人員者不可申請加班（含補休型）
        await HolidayTravelParticipantGuard.EnsureNoOvertimeConflictAsync(db, calendarReader, ownerId, overtimeDate);
    }

    /// <summary>
    /// 驗證並建立關聯專案明細（Create / Update 共用）。
    /// 規則：至少一列、每列時數 &gt; 0、同單不可重複專案、專案必須存在。
    /// </summary>
    private async Task<List<OvertimeRequestProject>> BuildProjectsAsync(OvertimeProjectRequest[]? rows)
    {
        if (rows is null || rows.Length == 0)
            throw AppException.BadRequest("請至少新增一筆關聯專案。");

        if (rows.Any(r => r.EstimatedHours <= 0))
            throw AppException.BadRequest("每個關聯專案的預估時數必須大於 0。");

        var ids = rows.Select(r => r.ProjectId).ToList();
        if (ids.Distinct().Count() != ids.Count)
            throw AppException.BadRequest("同一張加班申請不可重複選擇相同專案。");

        var existCount = await db.Projects.AsNoTracking().CountAsync(p => ids.Contains(p.Id));
        if (existCount != ids.Count)
            throw AppException.BadRequest("一或多個關聯專案不存在。");

        return rows.Select((r, idx) => new OvertimeRequestProject
        {
            ProjectId      = r.ProjectId,
            EstimatedHours = r.EstimatedHours,
            SortOrder      = idx,
        }).ToList();
    }

    /// <summary>從 JWT Bearer Token 取出 sub claim 作為使用者 GUID</summary>
    private async Task<Guid> GetUserIdAsync(HttpRequest req)
    {
        var principal = await jwtService.ValidateRequestAsync(req);
        var userIdStr = principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(userIdStr, out var userId))
            throw AppException.Unauthorized("Invalid token claims.");
        return userId;
    }
}
