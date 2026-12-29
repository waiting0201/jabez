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

public sealed class TravelWriteOffRequestHandler(
    AppDbContext db,
    ITravelWriteOffRequestReadService reader,
    IBlobStorageService blob,
    IJwtService jwtService,
    IApprovalNotificationService notifier,
    IApprovalFlowService approvalFlow)
{
    private const string ContainerName = "travel-write-off-invoices";
    private const string RequestType   = "travel_write_off";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>出差沖銷明細 multipart JSON 的內部結構</summary>
    private sealed record TravelWriteOffItemMetadata(
        string    Category,
        int       SeqNo,
        string    ItemName,
        decimal   UnitPrice,
        string    Quantity,
        decimal   TotalPrice,
        string?   Note,
        string?   InvoiceNo,
        string?   FileName,
        string?   FileUrl,
        int       FileIndex,
        int       SortOrder,
        DateTime? InvoiceDate = null,
        string?   BuyerTaxId = null,
        string?   NoBuyerTaxIdReason = null);

    // ── 可沖銷的出差申請清單（已核准或財務已通過、未結案）────────────────────────────

    public async Task<IActionResult> GetAvailableTravelsAsync(HttpRequest req)
    {
        var userId = await GetUserIdAsync(req);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        bool isSuperAdmin = user?.IsSuperAdmin == true;
        var nowMinute = ProjectAccountingClose.NowMinute;

        var list = await db.TravelRequests
            .AsNoTracking()
            .Include(t => t.Project)
            .WhereWriteOffable(db)
            .Where(t => !t.IsClosed
                     // 假日執行活動共用 TravelRequests 表但不走沖銷（無預支金額），不列入
                     && !t.IsHolidayTravel
                     && (isSuperAdmin || t.EmployeeId == userId)
                     // 專案已過關帳時間→ 不列入可沖銷清單（Common/ProjectAccountingClose）
                     && (t.Project == null || t.Project.AccountingCloseDate == null || t.Project.AccountingCloseDate >= nowMinute))
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new
            {
                t.Id,
                t.Destination,
                t.StartDate,
                t.EndDate,
                t.Purpose,
                ProjectCode = t.Project != null ? t.Project.Code : "",
                t.GrandTotal,
                t.IsHolidayTravel,
                PendingApproval = t.ApprovalStatus != "approved",
                WrittenOffTotal = db.TravelWriteOffRecords
                    .Where(w => w.TravelRequestId == t.Id && w.ApprovalStatus != "rejected" && w.ApprovalStatus != ApprovalVoidRules.Status)
                    .Sum(w => (decimal?)w.GrandTotal) ?? 0m,
            })
            .ToListAsync();

        return new OkObjectResult(ApiResponse.Ok(list));
    }

    // ── 列表（分頁）────────────────────────────────────────────────────────────

    public async Task<IActionResult> GetAllAsync(HttpRequest req)
    {
        var userId = await GetUserIdAsync(req);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        Guid? filterUserId = user?.IsSuperAdmin == true ? null : userId;

        int page     = int.TryParse(req.Query["page"],     out var p)  ? Math.Max(1, p)         : 1;
        int pageSize = int.TryParse(req.Query["pageSize"], out var ps) ? Math.Clamp(ps, 1, 100) : 20;

        var result = await reader.GetPagedAsync(page, pageSize, filterUserId, ClosedListFilter.Parse(req.Query["closed"]));
        return new OkObjectResult(ApiResponse.Ok(result));
    }

    // ── 單筆查詢 ────────────────────────────────────────────────────────────

    public async Task<IActionResult> GetByIdAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel write-off request ID format."));

        // 申請人以外，簽核關係人也要讀得到（簽核詳情頁的列印 PDF 走本端點取原料），判準見 RequestViewAccess
        var submittedById = await db.TravelWriteOffRecords.AsNoTracking()
            .Where(x => x.Id == intId).Select(x => (Guid?)x.SubmittedById).FirstOrDefaultAsync();
        if (submittedById is null)
            return new NotFoundObjectResult(ApiResponse.Fail("Travel write-off request not found."));

        var principal = await jwtService.ValidateRequestAsync(req);
        if (!await RequestViewAccess.CanViewAsync(db, principal, userId, "travel_write_off", intId, submittedById == userId,
                RequestViewAccess.StepReviewerProbe(db, approvalFlow, "travel_write_off", intId, userId)))
            return new NotFoundObjectResult(ApiResponse.Fail("Travel write-off request not found."));

        var item = await reader.GetByIdAsync(intId);
        return new OkObjectResult(ApiResponse.Ok(item));
    }

    // ── 新增（multipart/form-data，支援發票檔案上傳）──────────────────────

    public async Task<IActionResult> CreateAsync(HttpRequest req)
    {
        var submittedById = await GetUserIdAsync(req);

        var form = await req.ReadFormAsync();
        var travelRequestIdStr      = form["travelRequestId"].ToString();
        var itemsJson               = form["items"].ToString();
        var note                    = form["note"].ToString();
        var designatedReviewersJson = form["designatedReviewers"].ToString();

        if (!int.TryParse(travelRequestIdStr, out var travelRequestId))
            return new BadRequestObjectResult(ApiResponse.Fail("travelRequestId 欄位為必填且須為整數。"));

        // 驗證出差申請存在、可沖銷（已核准或財務已通過）、未結案
        var submitter = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == submittedById);
        var tr = await db.TravelRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == travelRequestId
                && (submitter != null && submitter.IsSuperAdmin || x.EmployeeId == submittedById))
            ?? throw AppException.NotFound("TravelRequest");

        if (tr.IsHolidayTravel)
            throw AppException.BadRequest("假日執行活動不需沖銷，請選擇出差預支申請。");

        await WriteOffParentGate.EnsureTravelWriteOffableAsync(db, tr.Id);
        await ProjectAccountingClose.EnsureOpenAsync(db, tr.ProjectId);   // 專案取自母出差單

        if (tr.IsClosed)
            throw AppException.BadRequest("此出差申請已結案，無法再沖銷。");

        // 解析沖銷明細
        if (string.IsNullOrWhiteSpace(itemsJson))
            return new BadRequestObjectResult(ApiResponse.Fail("items 欄位為必填。"));

        var items = JsonSerializer.Deserialize<TravelWriteOffItemMetadata[]>(itemsJson, JsonOpts);
        if (items is null || items.Length == 0)
            return new BadRequestObjectResult(ApiResponse.Fail("At least one write-off item is required."));

        // 年份合理性（擋民國年誤植）
        RequestDateGuard.EnsureEach(items, i => i.InvoiceDate, "發票日期");
        // 買方統編（2026-12）：正規化後寫入，空白 / 非公司統編僅前端警示不擋件（Common/InvoiceBuyerTaxIdGuard，2026-12-08）
        var buyerTaxIds = InvoiceBuyerTaxIdGuard.EnsureEach(items, i => i.InvoiceNo, i => i.BuyerTaxId, i => i.NoBuyerTaxIdReason);
        items = items.Zip(buyerTaxIds, (i, b) => i with { BuyerTaxId = b.BuyerTaxId, NoBuyerTaxIdReason = b.NoBuyerTaxIdReason }).ToArray();
        // 金額合理性（2026-10 安全稽核）：不可為負數
        AmountGuard.EnsureItems(items,
            i => new AmountGuard.ItemAmounts(i.UnitPrice, i.TotalPrice),
            "出差沖銷費用明細");

        // 解析指定審核者
        DesignatedReviewerRequest[]? designatedReviewers = null;
        if (!string.IsNullOrEmpty(designatedReviewersJson))
            designatedReviewers = JsonSerializer.Deserialize<DesignatedReviewerRequest[]>(designatedReviewersJson, JsonOpts);

        // 指定審核者存在性驗證
        if (designatedReviewers is { Length: > 0 })
        {
            var reviewerIds = designatedReviewers.Select(r => r.ReviewerId).Distinct().ToList();
            var existCount = await db.Users.AsNoTracking().CountAsync(u => reviewerIds.Contains(u.Id));
            if (existCount != reviewerIds.Count)
                return new BadRequestObjectResult(ApiResponse.Fail("一或多位指定審核者不存在。"));
        }

        var grandTotal = items.Sum(i => i.TotalPrice);

        // 發票號碼唯一性（批次內去重 + 跨四張明細表）
        await ValidateInvoiceUniquenessAsync(items, excludeTravelWriteOffRecordId: null);

        // 取得下一個沖銷編號（WriteOffNo：本出差申請的第幾次沖銷）
        var lastNo = await db.TravelWriteOffRecords
            .Where(w => w.TravelRequestId == travelRequestId)
            .OrderByDescending(w => w.WriteOffNo)
            .Select(w => w.WriteOffNo)
            .FirstOrDefaultAsync();

        var today = Clock.Now;

        // 上傳檔案至 Blob Storage，組裝沖銷明細
        var files              = form.Files.GetFiles("files");
        var travelWriteOffItems = await BuildTravelWriteOffItemsAsync(items, files);

        var wo = new TravelWriteOffRecord
        {
            TravelRequestId = travelRequestId,
            WriteOffNo      = lastNo + 1,
            GrandTotal      = grandTotal,
            Note            = note,
            SubmittedById   = submittedById,
            ApprovalStatus  = "draft",
            CurrentStepOrder = 1,
            CreatedAt       = today,
        };
        wo.Items = travelWriteOffItems;

        db.TravelWriteOffRecords.Add(wo);
        await db.SaveChangesAsync();

        // 儲存指定審核者
        if (designatedReviewers is { Length: > 0 })
        {
            db.RequestDesignatedReviewers.AddRange(
                DesignatedReviewerHelper.BuildEntities(RequestType, wo.Id, designatedReviewers));
            await db.SaveChangesAsync();
        }

        var dto = await reader.GetByIdAsync(wo.Id);
        return new ObjectResult(ApiResponse.Ok(dto, "Travel write-off request created.")) { StatusCode = 201 };
    }

    // ── 更新草稿（multipart/form-data）──────────────────────────────────────

    public async Task<IActionResult> UpdateAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel write-off request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var wo = currentUser?.IsSuperAdmin == true
            ? await db.TravelWriteOffRecords.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == intId)
            : await db.TravelWriteOffRecords.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == intId && x.SubmittedById == userId);
        if (wo is null) throw AppException.NotFound("TravelWriteOffRecord");

        if (wo.ApprovalStatus != "draft" && wo.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned travel write-off requests can be edited.");
        await WriteOffParentGate.EnsureTravelWriteOffableAsync(db, wo.TravelRequestId);
        await ProjectAccountingClose.EnsureTravelOpenAsync(db, wo.TravelRequestId);

        var form      = await req.ReadFormAsync();
        var note      = form["note"].ToString();
        var itemsJson = form["items"].ToString();
        var designatedReviewersJson = form["designatedReviewers"].ToString();

        // 備注欄位（提供時才更新）
        if (form.ContainsKey("note"))
            wo.Note = string.IsNullOrWhiteSpace(note) ? null : note;

        // 指定審核者整組替換（提供時才更新）
        if (!string.IsNullOrEmpty(designatedReviewersJson))
        {
            var updateDesignatedReviewers = JsonSerializer.Deserialize<DesignatedReviewerRequest[]>(designatedReviewersJson, JsonOpts);
            if (updateDesignatedReviewers is not null)
            {
                if (updateDesignatedReviewers.Length > 0)
                {
                    var reviewerIds = updateDesignatedReviewers.Select(r => r.ReviewerId).Distinct().ToList();
                    var existCount = await db.Users.AsNoTracking().CountAsync(u => reviewerIds.Contains(u.Id));
                    if (existCount != reviewerIds.Count)
                        return new BadRequestObjectResult(ApiResponse.Fail("一或多位指定審核者不存在。"));
                }

                var old = await db.RequestDesignatedReviewers
                    .Where(r => r.RequestType == RequestType && r.RequestId == intId)
                    .ToListAsync();
                db.RequestDesignatedReviewers.RemoveRange(old);

                if (updateDesignatedReviewers.Length > 0)
                {
                    db.RequestDesignatedReviewers.AddRange(
                        DesignatedReviewerHelper.BuildEntities(RequestType, intId, updateDesignatedReviewers));
                }
            }
        }

        // 更新沖銷明細（提供時才更新）
        if (!string.IsNullOrWhiteSpace(itemsJson))
        {
            var items = JsonSerializer.Deserialize<TravelWriteOffItemMetadata[]>(itemsJson, JsonOpts);
            if (items is null || items.Length == 0)
                return new BadRequestObjectResult(ApiResponse.Fail("At least one write-off item is required."));

            // 年份合理性（擋民國年誤植，比照 CreateAsync）
            RequestDateGuard.EnsureEach(items, i => i.InvoiceDate, "發票日期");
            // 買方統編（2026-12）：正規化後寫入，空白 / 非公司統編僅前端警示不擋件（Common/InvoiceBuyerTaxIdGuard，2026-12-08）
            var buyerTaxIds = InvoiceBuyerTaxIdGuard.EnsureEach(items, i => i.InvoiceNo, i => i.BuyerTaxId, i => i.NoBuyerTaxIdReason);
            items = items.Zip(buyerTaxIds, (i, b) => i with { BuyerTaxId = b.BuyerTaxId, NoBuyerTaxIdReason = b.NoBuyerTaxIdReason }).ToArray();
            // 金額合理性（2026-10 安全稽核）：不可為負數
            AmountGuard.EnsureItems(items,
                i => new AmountGuard.ItemAmounts(i.UnitPrice, i.TotalPrice),
                "出差沖銷費用明細");

            // 發票唯一性驗證（排除本筆記錄自身的明細）
            await ValidateInvoiceUniquenessAsync(items, excludeTravelWriteOffRecordId: intId);

            var newGrandTotal = items.Sum(i => i.TotalPrice);

            // 收集舊 FileUrl（比對後刪除不再使用的 blob）
            var oldFileUrls = wo.Items
                .Where(i => !string.IsNullOrEmpty(i.FileUrl))
                .Select(i => i.FileUrl!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // 上傳新檔案、保留既有 URL
            var files                = form.Files.GetFiles("files");
            var newWriteOffItems     = new List<TravelWriteOffItem>();
            var newFileUrls          = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (item, idx) in items.Select((v, i) => (v, i)))
            {
                string? fileUrl = AttachmentProcessor.KeepExistingUrl(item.FileUrl, oldFileUrls); // 保留既有 URL：僅限本單 DB 既有值
                if (item.FileIndex >= 0 && item.FileIndex < files.Count)
                {
                    var file = files[item.FileIndex];
                    fileUrl = await AttachmentProcessor.UploadItemFileAsync(file, blob, ContainerName);
                }
                if (!string.IsNullOrEmpty(fileUrl))
                    newFileUrls.Add(fileUrl);

                newWriteOffItems.Add(new TravelWriteOffItem
                {
                    TravelWriteOffRecordId = intId,
                    Category               = item.Category,
                    SeqNo                  = item.SeqNo,
                    ItemName               = item.ItemName,
                    UnitPrice              = item.UnitPrice,
                    Quantity               = item.Quantity,
                    TotalPrice             = item.TotalPrice,
                    Note                   = item.Note,
                    InvoiceNo              = item.InvoiceNo,
                    FileName               = item.FileName,
                    FileUrl                = fileUrl,
                    InvoiceDate            = item.InvoiceDate,
                    BuyerTaxId             = item.BuyerTaxId,
                    NoBuyerTaxIdReason     = item.NoBuyerTaxIdReason,
                    SortOrder              = item.SortOrder > 0 ? item.SortOrder : idx,
                });
            }

            db.TravelWriteOffItems.RemoveRange(wo.Items);
            wo.Items      = newWriteOffItems;
            wo.GrandTotal = newGrandTotal;

            await db.SaveChangesAsync();

            // 刪除不再使用的舊 blob
            var removedUrls = oldFileUrls.Except(newFileUrls);
            foreach (var url in removedUrls)
            {
                var blobName = blob.ExtractBlobName(url, ContainerName);
                if (blobName is not null)
                    await blob.DeleteAsync(ContainerName, blobName);
            }
        }
        else
        {
            await db.SaveChangesAsync();
        }

        var dto = await reader.GetByIdAsync(wo.Id);
        return new OkObjectResult(ApiResponse.Ok(dto, "Travel write-off request updated."));
    }

    // ── 刪除（僅草稿）────────────────────────────────────────────────────────

    public async Task<IActionResult> DeleteAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel write-off request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var wo = currentUser?.IsSuperAdmin == true
            ? await db.TravelWriteOffRecords.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == intId)
            : await db.TravelWriteOffRecords.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == intId && x.SubmittedById == userId);
        if (wo is null) throw AppException.NotFound("TravelWriteOffRecord");

        if (wo.ApprovalStatus != "draft" && wo.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned travel write-off requests can be deleted.");

        // 收集要刪除的 blob
        var blobNames = wo.Items
            .Select(i => blob.ExtractBlobName(i.FileUrl, ContainerName))
            .Where(n => n is not null)
            .ToList();

        // 一併清除此申請單的審核流程足跡（多型關聯無 FK，須手動刪除，否則殘留列會擋住使用者刪除）
        db.ApprovalRecords.RemoveRange(
            await db.ApprovalRecords.Where(r => r.ApplicationType == RequestType && r.ApplicationId == wo.Id).ToListAsync());
        db.ApprovalReturnLogs.RemoveRange(
            await db.ApprovalReturnLogs.Where(r => r.ApplicationType == RequestType && r.ApplicationId == wo.Id).ToListAsync());
        db.EscalationOverrides.RemoveRange(
            await db.EscalationOverrides.Where(o => o.ApplicationType == RequestType && o.ApplicationId == wo.Id).ToListAsync());
        db.RequestDesignatedReviewers.RemoveRange(
            await db.RequestDesignatedReviewers.Where(r => r.RequestType == RequestType && r.RequestId == wo.Id).ToListAsync());

        db.TravelWriteOffRecords.Remove(wo);
        await db.SaveChangesAsync();

        // 刪除 blob files（在 DB 刪除後才清理，避免孤兒資料）
        foreach (var name in blobNames)
            await blob.DeleteAsync(ContainerName, name!);

        return new OkObjectResult(ApiResponse.Ok($"Travel write-off request '{id}' deleted."));
    }

    // ── 送出申請（draft/returned → pending）──────────────────────────────────

    public async Task<IActionResult> SubmitAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid travel write-off request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var wo = currentUser?.IsSuperAdmin == true
            ? await db.TravelWriteOffRecords.FirstOrDefaultAsync(x => x.Id == intId)
            : await db.TravelWriteOffRecords.FirstOrDefaultAsync(x => x.Id == intId && x.SubmittedById == userId);
        if (wo is null) throw AppException.NotFound("TravelWriteOffRecord");

        if (wo.ApprovalStatus != "draft" && wo.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned travel write-off requests can be submitted.");
        // 母單可能在存草稿之後被退回 / 拒絕
        await WriteOffParentGate.EnsureTravelWriteOffableAsync(db, wo.TravelRequestId);
        await ProjectAccountingClose.EnsureTravelOpenAsync(db, wo.TravelRequestId);
        // 母單未核准時沖銷單只能進簽核流程，不可走下方任何一條自動核准
        var parentApproved = await db.TravelRequests.AsNoTracking()
            .AnyAsync(t => t.Id == wo.TravelRequestId && t.ApprovalStatus == "approved");

        // 送簽時才取號：單號日期＝送簽日，草稿不佔號。
        // 退回（returned）重送時已有單號，不可重新配號，否則已流通的單號會被改掉。
        if (string.IsNullOrEmpty(wo.RequestNo))
            wo.RequestNo = await RequestNoGenerator.NextAsync(
                db.TravelWriteOffRecords.Select(x => x.RequestNo), "TWO-", Clock.Now);

        // 送簽日期只在首次送簽寫入：退回（returned）重送不改，與單號規則一致。
        wo.SubmittedAt ??= Clock.Now;

        // 退回重送：清除舊審核記錄，重置指定審核者狀態
        // 2026-10 安全修正：不論 draft 或 returned 送出一律清空舊簽核足跡（原只清 returned）。
        // 殘留的舊 approved 紀錄會讓後續關卡誤判「此人已審過」而被自動代簽，未經審核即核准。
        var oldRecords = await db.ApprovalRecords
            .Where(r => r.ApplicationType == RequestType && r.ApplicationId == wo.Id)
            .ToListAsync();
        db.ApprovalRecords.RemoveRange(oldRecords);

        var oldOverrides = await db.EscalationOverrides
            .Where(o => o.ApplicationType == RequestType && o.ApplicationId == wo.Id)
            .ToListAsync();
        db.EscalationOverrides.RemoveRange(oldOverrides);

        // 重置指定審核者狀態為 pending
        var rdrsToReset = await db.RequestDesignatedReviewers
            .Where(r => r.RequestType == RequestType && r.RequestId == wo.Id)
            .ToListAsync();
        foreach (var rdr in rdrsToReset)
        {
            rdr.Status     = "pending";
            rdr.ReviewedAt = null;
            rdr.Comment    = null;
        }

        var submitter = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);

        // 自動關聯簽核流程（依申請人部門挑流程：部門專屬優先，否則退回通用預設）
        if (wo.ApprovalItemId is null)
            wo.ApprovalItemId = await approvalFlow.ResolveApprovalItemIdAsync(RequestType, submitter?.DepartmentId);

        // Superadmin 無部門歸屬，直接自動核准
        if (submitter?.IsSuperAdmin == true)
        {
            WriteOffParentGate.EnsureCanFinalize(parentApproved, "出差預支單");
            wo.ApprovalStatus    = "approved";
            wo.CurrentStepOrder  = 1;
            wo.ReviewedAt        = Clock.Now;
            wo.ReviewedById      = userId;
            wo.ReviewNote        = "系統自動核准（Superadmin）";
            await db.SaveChangesAsync();
            var saDto = await reader.GetByIdAsync(wo.Id);
            return new OkObjectResult(ApiResponse.Ok(saDto, "Travel write-off request auto-approved."));
        }

        // 正規化各 designee 所屬步驟並驗證每個指定審核步驟皆有審核者
        await DesignatedReviewerHelper.ValidateAndNormalizeAsync(db, RequestType, wo.Id, wo.ApprovalItemId, userId);
        await db.SaveChangesAsync();

        // 查詢指定審核者清單傳給 ResolveStartingStepAsync（含 ApprovalStepOrder 綁定步驟）
        var designatedReviewers = await DesignatedReviewerHelper.ReadForFlowAsync(db, RequestType, wo.Id);

        // 自審跳過邏輯（與請款、預支、沖銷一致，自審不升級）；
        // 上層級關卡在同部門找不到更高階者時，改由上層部門主管接手（escalation）
        var (startStep, autoApproved, escalation) = await approvalFlow.ResolveStartingStepAsync(
            wo.ApprovalItemId, userId, RequestType, designatedReviewers);

        if (autoApproved)
        {
            WriteOffParentGate.EnsureCanFinalize(parentApproved, "出差預支單");
            wo.ApprovalStatus    = "approved";
            wo.CurrentStepOrder  = startStep;
            wo.ReviewedAt        = Clock.Now;
            wo.ReviewedById      = userId;
            wo.ReviewNote        = "系統自動核准（所有審核步驟皆為申請人本人）";
        }
        else
        {
            wo.ApprovalStatus    = "pending";
            wo.CurrentStepOrder  = startStep;
        }

        // 升級審核：上層級步驟在同部門找不到更高階審核者，改由上層部門主管接手
        if (escalation is not null)
        {
            db.EscalationOverrides.Add(new EscalationOverride
            {
                ApplicationType  = RequestType,
                ApplicationId    = wo.Id,
                StepOrder        = startStep,
                ReviewerId       = escalation.ReviewerId,
                OnBehalfOfUserId = escalation.OnBehalfOfUserId,
                CreatedAt        = Clock.Now,
            });
        }

        await db.SaveChangesAsync();

        // 通知審核者：指定審核步驟通知第一位指定審核者，否則通知符合條件的審核者
        if (!autoApproved && wo.SubmittedById.HasValue)
        {
            // 指定審核步驟（原生 UseApplicantDesignated 或例外指定審核命中）：讀 designee 快照，
            // 與 ResolveStartingStepAsync 的判定同源，確保不會誤走部門/職稱通知
            bool isDesignatedStep = designatedReviewers.Any(r => r.ApprovalStepOrder == startStep);

            if (escalation is not null)
                await notifier.NotifySpecificReviewerAsync(RequestType, wo.Id, escalation.ReviewerId,
                    wo.SubmittedById.Value, escalation.OnBehalfOfUserId is not null);
            else if (isDesignatedStep)
            {
                var firstReviewer = await db.RequestDesignatedReviewers
                    .AsNoTracking()
                    .Where(r => r.RequestType == RequestType && r.RequestId == wo.Id
                             && r.ApprovalStepOrder == startStep && r.Status == "pending")
                    .OrderBy(r => r.StepOrder)
                    .FirstOrDefaultAsync();
                if (firstReviewer is not null)
                    await notifier.NotifySpecificReviewerAsync(RequestType, wo.Id, firstReviewer.ReviewerId, wo.SubmittedById.Value, false);
            }
            else
                await notifier.NotifyReviewersAsync(RequestType, wo.Id, wo.ApprovalItemId, startStep, wo.SubmittedById.Value);
        }

        var dto = await reader.GetByIdAsync(wo.Id);
        var msg = autoApproved ? "Travel write-off request auto-approved." : "Travel write-off request submitted.";
        return new OkObjectResult(ApiResponse.Ok(dto, msg));
    }

    // ── Private Helpers ──────────────────────────────────────────────────────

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
    /// 驗證發票號碼唯一性：轉呼叫共用單一真相 <see cref="InvoiceUniquenessChecker"/>
    /// （批次內去重 + 跨請款 / 預支沖銷 / 出差沖銷 / 出差請款四張明細表，排除已拒絕的單）。
    /// excludeTravelWriteOffRecordId：更新時傳入自身 ID 以排除自身明細。
    /// </summary>
    private Task ValidateInvoiceUniquenessAsync(
        TravelWriteOffItemMetadata[] items,
        int? excludeTravelWriteOffRecordId)
        => InvoiceUniquenessChecker.EnsureUniqueAsync(
            db,
            items.Select(i => i.InvoiceNo),
            excludeTravelWriteOffRecordId is { } id
                ? (InvoiceUniquenessChecker.InvoiceSource.TravelWriteOff, id)
                : null);

    /// <summary>
    /// 依 multipart metadata 與上傳檔案清單，組裝 TravelWriteOffItem 清單並上傳至 Blob Storage。
    /// </summary>
    private async Task<List<TravelWriteOffItem>> BuildTravelWriteOffItemsAsync(
        TravelWriteOffItemMetadata[] items,
        IReadOnlyList<IFormFile> files)
    {
        var result = new List<TravelWriteOffItem>(items.Length);

        foreach (var (item, idx) in items.Select((v, i) => (v, i)))
        {
            string? fileUrl = null;

            if (item.FileIndex >= 0 && item.FileIndex < files.Count)
            {
                var file = files[item.FileIndex];
                fileUrl = await AttachmentProcessor.UploadItemFileAsync(file, blob, ContainerName);
            }

            result.Add(new TravelWriteOffItem
            {
                Category               = item.Category,
                SeqNo                  = item.SeqNo,
                ItemName               = item.ItemName,
                UnitPrice              = item.UnitPrice,
                Quantity               = item.Quantity,
                TotalPrice             = item.TotalPrice,
                Note                   = item.Note,
                InvoiceNo              = item.InvoiceNo,
                FileName               = item.FileName,
                FileUrl                = fileUrl,
                InvoiceDate            = item.InvoiceDate,
                BuyerTaxId             = item.BuyerTaxId,
                NoBuyerTaxIdReason     = item.NoBuyerTaxIdReason,
                SortOrder              = item.SortOrder > 0 ? item.SortOrder : idx,
            });
        }

        return result;
    }
}
