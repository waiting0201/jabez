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

public sealed class WriteOffRequestHandler(
    AppDbContext db,
    IWriteOffRequestReadService reader,
    IAdvanceRequestReadService advanceReader,
    IBlobStorageService blob,
    IJwtService jwtService,
    IApprovalNotificationService notifier,
    IApprovalFlowService approvalFlow)
{
    private const string ContainerName = "write-off-invoices";
    private const string RequestType   = "write_off";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>沖銷明細 multipart JSON 的內部結構</summary>
    private sealed record WriteOffItemMetadata(
        string    Category,
        int       SeqNo,
        string    ItemName,
        decimal   UnitPrice,
        string    Quantity,
        decimal   TotalPrice,
        decimal   CashAmount,
        decimal   CheckAmount,
        string?   Note,
        string?   InvoiceNo,
        string?   FileName,
        string?   FileUrl,
        int       FileIndex,
        int       SortOrder,
        DateTime? InvoiceDate = null,
        string?   BuyerTaxId = null,
        string?   NoBuyerTaxIdReason = null);

    // ── 可沖銷的預支申請清單（已核准，或簽核中但財務已通過；見 WriteOffParentGate）───────────────────────────────

    public async Task<IActionResult> GetAvailableAdvancesAsync(HttpRequest req)
    {
        var userId = await GetUserIdAsync(req);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        bool isSuperAdmin = user?.IsSuperAdmin == true;
        var nowMinute = ProjectAccountingClose.NowMinute;

        var heads = await db.AdvanceRequests
            .AsNoTracking()
            .Include(a => a.Project)
            .WhereWriteOffable(db)
            .Where(a => !a.IsClosed
                     && (isSuperAdmin || a.SubmittedById == userId)
                     // 專案已過關帳時間→ 不列入可沖銷清單（Common/ProjectAccountingClose）
                     && (a.Project == null || a.Project.AccountingCloseDate == null || a.Project.AccountingCloseDate >= nowMinute))
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.Id,
                a.RequestNo,
                ProjectCode = a.Project != null ? a.Project.Code : "",
                a.ActivityName,
                a.AdvanceDate,
                a.AdvanceNeededDate,
                a.CashTotal,
                a.CheckTotal,
                a.GrandTotal,
                PendingApproval = a.ApprovalStatus != "approved",
                // 已沖銷金額只認「已核准」，與詳情頁 / 差額撥款（WriteOffRefundCalculator）同一基準，
                // 避免同一張預支單在表單頁與詳情頁顯示不同餘額
                WrittenOffTotal = db.WriteOffRecords
                    .Where(w => w.AdvanceRequestId == a.Id && w.ApprovalStatus == "approved")
                    .Sum(w => (decimal?)w.GrandTotal) ?? 0m,
                // 草稿 / 簽核中的沖銷金額另外帶出，供表單提示「另有 N 元沖銷中」，防止重複沖同一批費用
                PendingWriteOffTotal = db.WriteOffRecords
                    .Where(w => w.AdvanceRequestId == a.Id
                             && (w.ApprovalStatus == "draft" || w.ApprovalStatus == "pending" || w.ApprovalStatus == "returned"))
                    .Sum(w => (decimal?)w.GrandTotal) ?? 0m,
            })
            .ToListAsync();

        // 一次撈回全部明細與追加批次（不逐單查詢，避免 N+1）
        var ids = heads.Select(h => h.Id).ToList();

        var itemLookup = (await db.AdvanceRequestItems
                .AsNoTracking()
                .Where(i => ids.Contains(i.AdvanceRequestId))
                .OrderBy(i => i.RoundNo).ThenBy(i => i.SortOrder).ThenBy(i => i.Id)
                .ToListAsync())
            .ToLookup(i => i.AdvanceRequestId,
                      i => new AdvanceRequestItemDto(
                          i.Id, i.Category, i.SeqNo, i.ItemName, i.UnitPrice, i.Quantity,
                          i.TotalPrice, i.CashAmount, i.CheckAmount, i.Note, i.SortOrder,
                          i.FileName, i.FileUrl, i.RoundNo));

        var supLookup = (await db.AdvanceRequestSupplements
                .AsNoTracking()
                .Where(s => ids.Contains(s.AdvanceRequestId))
                .OrderBy(s => s.RoundNo)
                .Select(s => new { s.AdvanceRequestId, s.RoundNo, s.AdvanceDate, s.AdvanceNeededDate, s.Reason })
                .ToListAsync())
            .ToLookup(s => s.AdvanceRequestId);

        // 既有沖銷歷程（含是否過財務 + 前次沖銷明細）：Dapper 批次一次撈回，與沖銷詳情共用 SQL
        var historyByAdvance = await reader.GetHistoryForAdvancesAsync(ids);

        var list = heads.Select(h =>
        {
            var items = itemLookup[h.Id].ToArray();
            return new AvailableAdvanceDto(
                // 只撈已核准 / 簽核中的預支單，必定已於送簽時取號
                h.Id, h.RequestNo!, h.ProjectCode, h.ActivityName, h.AdvanceDate,
                h.CashTotal, h.CheckTotal, h.GrandTotal, h.WrittenOffTotal, h.PendingWriteOffTotal,
                // 批次組裝規則與 GET /advance-requests/{id} 共用同一份實作
                AdvanceRequestReadService.BuildRounds(h.AdvanceDate, h.AdvanceNeededDate, supLookup[h.Id], items),
                items,
                historyByAdvance.GetValueOrDefault(h.Id, []),
                h.PendingApproval);
        }).ToList();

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
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid write-off request ID format."));

        // 申請人以外，簽核關係人也要讀得到（簽核詳情頁的列印 PDF 走本端點取原料），判準見 RequestViewAccess
        var submittedById = await db.WriteOffRecords.AsNoTracking()
            .Where(x => x.Id == intId).Select(x => (Guid?)x.SubmittedById).FirstOrDefaultAsync();
        if (submittedById is null)
            return new NotFoundObjectResult(ApiResponse.Fail("Write-off request not found."));

        var principal = await jwtService.ValidateRequestAsync(req);
        if (!await RequestViewAccess.CanViewAsync(db, principal, userId, "write_off", intId, submittedById == userId,
                RequestViewAccess.StepReviewerProbe(db, approvalFlow, "write_off", intId, userId)))
            return new NotFoundObjectResult(ApiResponse.Fail("Write-off request not found."));

        var item = await reader.GetByIdAsync(intId);
        return new OkObjectResult(ApiResponse.Ok(item));
    }

    // ── 依預支單彙總檢視（預支單完整資訊 + 該單全部沖銷單）──────────────────

    public async Task<IActionResult> GetByAdvanceAsync(HttpRequest req, string advanceId)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(advanceId, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid advance request ID format."));

        var advance = await advanceReader.GetByIdAsync(intId);
        if (advance is null)
            return new NotFoundObjectResult(ApiResponse.Fail("Advance request not found."));

        // 可見性比照單筆沖銷：預支單申請人、或該預支單底下任一沖銷單的申請人 / 審核者 / 指定審核者
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user?.IsSuperAdmin != true)
        {
            var writeOffIds = await db.WriteOffRecords.AsNoTracking()
                .Where(w => w.AdvanceRequestId == intId)
                .Select(w => w.Id)
                .ToListAsync();

            bool isAdvanceSubmitter = await db.AdvanceRequests.AsNoTracking()
                .AnyAsync(a => a.Id == intId && a.SubmittedById == userId);
            bool isSubmitter = await db.WriteOffRecords.AsNoTracking()
                .AnyAsync(w => w.AdvanceRequestId == intId && w.SubmittedById == userId);
            bool hasReviewed = await db.ApprovalRecords.AsNoTracking()
                .AnyAsync(ar => ar.ApplicationType == RequestType && writeOffIds.Contains(ar.ApplicationId) && ar.ReviewedById == userId);
            bool isDesignated = await db.RequestDesignatedReviewers.AsNoTracking()
                .AnyAsync(r => r.RequestType == RequestType && writeOffIds.Contains(r.RequestId) && r.ReviewerId == userId);

            if (!isAdvanceSubmitter && !isSubmitter && !hasReviewed && !isDesignated)
                return new NotFoundObjectResult(ApiResponse.Fail("Advance request not found."));
        }

        var writeOffs = await reader.GetByAdvanceIdAsync(intId);
        return new OkObjectResult(ApiResponse.Ok(new AdvanceWriteOffOverviewDto(advance, writeOffs)));
    }

    // ── 新增（multipart/form-data，支援發票檔案上傳）──────────────────────

    public async Task<IActionResult> CreateAsync(HttpRequest req)
    {
        var submittedById = await GetUserIdAsync(req);

        var form = await req.ReadFormAsync();
        var advanceRequestIdStr = form["advanceRequestId"].ToString();
        var itemsJson           = form["items"].ToString();
        var note                = form["note"].ToString();
        var designatedReviewersJson = form["designatedReviewers"].ToString();

        if (!int.TryParse(advanceRequestIdStr, out var advanceRequestId))
            return new BadRequestObjectResult(ApiResponse.Fail("advanceRequestId 欄位為必填且須為整數。"));

        // 驗證預支申請存在、可沖銷（已核准或財務已通過）、未結案
        // 可沖銷者＝預支單申請人本人，或 Superadmin（與 GetAvailableAdvancesAsync 的下拉清單範圍一致，
        // 否則 Superadmin 選得到別人的預支單卻在送出時吃 404）
        var isSuperAdmin = await db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == submittedById && u.IsSuperAdmin);
        var ar = await db.AdvanceRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == advanceRequestId
                                   && (isSuperAdmin || x.SubmittedById == submittedById))
            ?? throw AppException.NotFound("AdvanceRequest");

        await EnsureAdvanceWriteOffableAsync(ar);
        await ProjectAccountingClose.EnsureOpenAsync(db, ar.ProjectId);   // 專案取自母預支單

        // 解析沖銷明細（可為 0 列：純匯回預支餘額時不填明細，於下方繳回驗證後檢查「至少擇一」）
        if (string.IsNullOrWhiteSpace(itemsJson))
            return new BadRequestObjectResult(ApiResponse.Fail("items 欄位為必填。"));

        var items = JsonSerializer.Deserialize<WriteOffItemMetadata[]>(itemsJson, JsonOpts);
        if (items is null)
            return new BadRequestObjectResult(ApiResponse.Fail("items 欄位格式不正確。"));

        // 年份合理性（擋民國年誤植）
        RequestDateGuard.EnsureEach(items, i => i.InvoiceDate, "發票日期");
        // 買方統編（2026-12）：正規化後寫入，空白 / 非公司統編僅前端警示不擋件（Common/InvoiceBuyerTaxIdGuard，2026-12-08）
        var buyerTaxIds = InvoiceBuyerTaxIdGuard.EnsureEach(items, i => i.InvoiceNo, i => i.BuyerTaxId, i => i.NoBuyerTaxIdReason);
        items = items.Zip(buyerTaxIds, (i, b) => i with { BuyerTaxId = b.BuyerTaxId, NoBuyerTaxIdReason = b.NoBuyerTaxIdReason }).ToArray();

        // 金額合理性（2026-10 安全稽核）：不可為負數，且總價 = 現金 + 支票
        AmountGuard.EnsureItems(items,
            i => new AmountGuard.ItemAmounts(i.UnitPrice, i.TotalPrice, i.CashAmount, i.CheckAmount),
            "沖銷費用明細", requireCashPlusCheck: true);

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
        await ValidateInvoiceUniquenessAsync(items, excludeWriteOffRecordId: null);

        // 取得下一個沖銷編號（WriteOffNo：本預支單的第幾次沖銷）
        var lastNo = await db.WriteOffRecords
            .Where(w => w.AdvanceRequestId == advanceRequestId)
            .OrderByDescending(w => w.WriteOffNo)
            .Select(w => w.WriteOffNo)
            .FirstOrDefaultAsync();

        var today = Clock.Now;

        // 上傳檔案至 Blob Storage，組裝沖銷明細
        var files         = form.Files.GetFiles("files");
        var writeOffItems = await BuildWriteOffItemsAsync(items, files);

        var wo = new WriteOffRecord
        {
            AdvanceRequestId = advanceRequestId,
            WriteOffNo       = lastNo + 1,
            CashTotal        = items.Sum(i => i.CashAmount),
            CheckTotal       = items.Sum(i => i.CheckAmount),
            GrandTotal       = grandTotal,
            Note             = note,
            SubmittedById    = submittedById,
            ApprovalStatus   = "draft",
            CurrentStepOrder = 1,
            CreatedAt        = today,
        };
        wo.Items = writeOffItems;

        // 整單批次附件（照片 / PDF）
        var attachmentsJson = form["attachments"].ToString();
        if (!string.IsNullOrEmpty(attachmentsJson))
        {
            var attMetas    = JsonSerializer.Deserialize<AttachmentProcessor.AttachmentMetadata[]>(attachmentsJson, JsonOpts) ?? [];
            var attFiles    = form.Files.GetFiles("attachmentFiles");
            var resolvedAtt = await AttachmentProcessor.ResolveAsync(attMetas, attFiles, blob, AttachmentProcessor.NoOwnedUrls);
            wo.Attachments  = resolvedAtt.Select((a, i) => new WriteOffAttachment
            {
                FileName  = a.FileName,
                FileUrl   = a.FileUrl,
                SortOrder = i,
            }).ToList();
        }

        // 同仁繳回預支餘額（新單沒有舊憑證可刪）
        await ApplyReturnedCashAsync(wo, form);
        EnsureItemsOrReturned(items.Length > 0, wo);

        db.WriteOffRecords.Add(wo);
        await db.SaveChangesAsync();

        // 儲存指定審核者
        if (designatedReviewers is { Length: > 0 })
        {
            db.RequestDesignatedReviewers.AddRange(
                DesignatedReviewerHelper.BuildEntities(RequestType, wo.Id, designatedReviewers));
            await db.SaveChangesAsync();
        }

        var dto = await reader.GetByIdAsync(wo.Id);
        return new ObjectResult(ApiResponse.Ok(dto, "Write-off request created.")) { StatusCode = 201 };
    }

    // ── 更新草稿（multipart/form-data）──────────────────────────────────────

    public async Task<IActionResult> UpdateAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid write-off request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var wo = currentUser?.IsSuperAdmin == true
            ? await db.WriteOffRecords.Include(x => x.Items).Include(x => x.Attachments).FirstOrDefaultAsync(x => x.Id == intId)
            : await db.WriteOffRecords.Include(x => x.Items).Include(x => x.Attachments).FirstOrDefaultAsync(x => x.Id == intId && x.SubmittedById == userId);
        if (wo is null) throw AppException.NotFound("WriteOffRecord");

        if (wo.ApprovalStatus != "draft" && wo.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned write-off requests can be edited.");
        // 2026-10 安全修正：財務已填撥款日（PaidAt）的單據即使被退回，也不可再修改 / 刪除（已撥款是事實，不可被抹除；Superadmin 亦同）
        if (await db.WriteOffInstallments.AsNoTracking().AnyAsync(i => i.WriteOffRecordId == wo.Id && i.PaidAt != null))
            throw AppException.BadRequest("此申請單已有撥款紀錄，不可修改或刪除，請洽財務。");

        // 沖銷草稿可能是在預支追加之前建立的，編輯時需重新確認來源預支單仍可沖銷
        await EnsureAdvanceWriteOffableAsync(wo.AdvanceRequestId);

        var form    = await req.ReadFormAsync();
        var note    = form["note"].ToString();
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

        // 整單批次附件整組替換（提供 attachments 欄位才更新；blob 待主交易存檔後再清理）
        var removedAttachmentBlobs = new List<string>();
        if (form.ContainsKey("attachments"))
        {
            var attMetas    = JsonSerializer.Deserialize<AttachmentProcessor.AttachmentMetadata[]>(form["attachments"].ToString(), JsonOpts) ?? [];
            var attFiles    = form.Files.GetFiles("attachmentFiles");
            var oldAttUrls  = wo.Attachments.Where(a => !string.IsNullOrEmpty(a.FileUrl)).Select(a => a.FileUrl!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var resolvedAtt = await AttachmentProcessor.ResolveAsync(attMetas, attFiles, blob, oldAttUrls);
            var newAttUrls  = resolvedAtt.Where(a => !string.IsNullOrEmpty(a.FileUrl)).Select(a => a.FileUrl!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            db.WriteOffAttachments.RemoveRange(wo.Attachments);
            wo.Attachments = resolvedAtt.Select((a, i) => new WriteOffAttachment
            {
                FileName  = a.FileName,
                FileUrl   = a.FileUrl,
                SortOrder = i,
            }).ToList();
            removedAttachmentBlobs = oldAttUrls.Except(newAttUrls).ToList();
        }

        // 同仁繳回的舊憑證 blob（主交易存檔後才清理）
        string? replacedReturnedProofUrl = null;

        // 更新沖銷明細（提供時才更新）
        if (!string.IsNullOrWhiteSpace(itemsJson))
        {
            var items = JsonSerializer.Deserialize<WriteOffItemMetadata[]>(itemsJson, JsonOpts);
            if (items is null)
                return new BadRequestObjectResult(ApiResponse.Fail("items 欄位格式不正確。"));

            // 年份合理性（擋民國年誤植，比照 CreateAsync）
            RequestDateGuard.EnsureEach(items, i => i.InvoiceDate, "發票日期");
            // 買方統編（2026-12）：正規化後寫入，空白 / 非公司統編僅前端警示不擋件（Common/InvoiceBuyerTaxIdGuard，2026-12-08）
            var buyerTaxIds = InvoiceBuyerTaxIdGuard.EnsureEach(items, i => i.InvoiceNo, i => i.BuyerTaxId, i => i.NoBuyerTaxIdReason);
            items = items.Zip(buyerTaxIds, (i, b) => i with { BuyerTaxId = b.BuyerTaxId, NoBuyerTaxIdReason = b.NoBuyerTaxIdReason }).ToArray();

            // 金額合理性（2026-10 安全稽核）：不可為負數，且總價 = 現金 + 支票
            AmountGuard.EnsureItems(items,
                i => new AmountGuard.ItemAmounts(i.UnitPrice, i.TotalPrice, i.CashAmount, i.CheckAmount),
                "沖銷費用明細", requireCashPlusCheck: true);

            // 發票唯一性驗證（排除本筆記錄自身的明細）
            await ValidateInvoiceUniquenessAsync(items, excludeWriteOffRecordId: intId);

            var newGrandTotal = items.Sum(i => i.TotalPrice);

            // 收集舊 FileUrl（比對後刪除不再使用的 blob）
            var oldFileUrls = wo.Items
                .Where(i => !string.IsNullOrEmpty(i.FileUrl))
                .Select(i => i.FileUrl!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // 上傳新檔案、保留既有 URL
            var files         = form.Files.GetFiles("files");
            var newWriteOffItems = new List<WriteOffItem>();
            var newFileUrls   = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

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

                newWriteOffItems.Add(new WriteOffItem
                {
                    WriteOffRecordId = intId,
                    Category         = item.Category,
                    SeqNo            = item.SeqNo,
                    ItemName         = item.ItemName,
                    UnitPrice        = item.UnitPrice,
                    Quantity         = item.Quantity,
                    TotalPrice       = item.TotalPrice,
                    CashAmount       = item.CashAmount,
                    CheckAmount      = item.CheckAmount,
                    Note             = item.Note,
                    InvoiceNo        = item.InvoiceNo,
                    FileName         = item.FileName,
                    FileUrl          = fileUrl,
                    InvoiceDate      = item.InvoiceDate,
                    BuyerTaxId       = item.BuyerTaxId,
                    NoBuyerTaxIdReason = item.NoBuyerTaxIdReason,
                    SortOrder        = item.SortOrder > 0 ? item.SortOrder : idx,
                });
            }

            db.WriteOffItems.RemoveRange(wo.Items);
            wo.Items      = newWriteOffItems;
            wo.CashTotal  = items.Sum(i => i.CashAmount);
            wo.CheckTotal = items.Sum(i => i.CheckAmount);
            wo.GrandTotal = newGrandTotal;

            // 繳回金額上限依「本次核銷」計算，須在 GrandTotal 更新之後才驗
            replacedReturnedProofUrl = await ApplyReturnedCashAsync(wo, form);
            EnsureItemsOrReturned(items.Length > 0, wo);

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
            replacedReturnedProofUrl = await ApplyReturnedCashAsync(wo, form);
            EnsureItemsOrReturned(await db.WriteOffItems.AnyAsync(i => i.WriteOffRecordId == wo.Id), wo);
            await db.SaveChangesAsync();
        }

        // 刪除被換掉 / 移除的繳回憑證 blob
        if (!string.IsNullOrEmpty(replacedReturnedProofUrl))
        {
            var proofBlob = blob.ExtractBlobName(replacedReturnedProofUrl, ContainerName);
            if (proofBlob is not null)
                await blob.DeleteAsync(ContainerName, proofBlob);
        }

        // 刪除不再使用的附件 blob（主交易存檔後才清理，避免孤兒資料）
        foreach (var url in removedAttachmentBlobs)
        {
            var blobName = blob.ExtractBlobName(url, AttachmentProcessor.ContainerName);
            if (blobName is not null)
                await blob.DeleteAsync(AttachmentProcessor.ContainerName, blobName);
        }

        var dto = await reader.GetByIdAsync(wo.Id);
        return new OkObjectResult(ApiResponse.Ok(dto, "Write-off request updated."));
    }

    // ── 刪除（僅草稿）────────────────────────────────────────────────────────

    public async Task<IActionResult> DeleteAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid write-off request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var wo = currentUser?.IsSuperAdmin == true
            ? await db.WriteOffRecords.Include(x => x.Items).Include(x => x.Attachments).FirstOrDefaultAsync(x => x.Id == intId)
            : await db.WriteOffRecords.Include(x => x.Items).Include(x => x.Attachments).FirstOrDefaultAsync(x => x.Id == intId && x.SubmittedById == userId);
        if (wo is null) throw AppException.NotFound("WriteOffRecord");

        if (wo.ApprovalStatus != "draft" && wo.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned write-off requests can be deleted.");
        // 2026-10 安全修正：財務已填撥款日（PaidAt）的單據即使被退回，也不可再修改 / 刪除（已撥款是事實，不可被抹除；Superadmin 亦同）
        if (await db.WriteOffInstallments.AsNoTracking().AnyAsync(i => i.WriteOffRecordId == wo.Id && i.PaidAt != null))
            throw AppException.BadRequest("此申請單已有撥款紀錄，不可修改或刪除，請洽財務。");

        // 收集要刪除的 blob（沖銷明細發票 + 整單附件）
        var blobNames = wo.Items
            .Select(i => blob.ExtractBlobName(i.FileUrl, ContainerName))
            .Where(n => n is not null)
            .ToList();
        var attachmentBlobNames = wo.Attachments
            .Select(a => blob.ExtractBlobName(a.FileUrl, AttachmentProcessor.ContainerName))
            .Where(n => n is not null)
            .ToList();
        // 同仁繳回憑證（write-off-invoices 容器）
        var returnedProofBlob = blob.ExtractBlobName(wo.ReturnedProofUrl, ContainerName);

        // 一併清除此申請單的審核流程足跡（多型關聯無 FK，須手動刪除，否則殘留列會擋住使用者刪除）
        db.ApprovalRecords.RemoveRange(
            await db.ApprovalRecords.Where(r => r.ApplicationType == RequestType && r.ApplicationId == wo.Id).ToListAsync());
        db.ApprovalReturnLogs.RemoveRange(
            await db.ApprovalReturnLogs.Where(r => r.ApplicationType == RequestType && r.ApplicationId == wo.Id).ToListAsync());
        db.EscalationOverrides.RemoveRange(
            await db.EscalationOverrides.Where(o => o.ApplicationType == RequestType && o.ApplicationId == wo.Id).ToListAsync());
        db.RequestDesignatedReviewers.RemoveRange(
            await db.RequestDesignatedReviewers.Where(r => r.RequestType == RequestType && r.RequestId == wo.Id).ToListAsync());

        db.WriteOffRecords.Remove(wo);
        await db.SaveChangesAsync();

        // 刪除 blob files（在 DB 刪除後才清理，避免孤兒資料）
        foreach (var name in blobNames)
            await blob.DeleteAsync(ContainerName, name!);
        foreach (var name in attachmentBlobNames)
            await blob.DeleteAsync(AttachmentProcessor.ContainerName, name!);
        if (returnedProofBlob is not null)
            await blob.DeleteAsync(ContainerName, returnedProofBlob);

        return new OkObjectResult(ApiResponse.Ok($"Write-off request '{id}' deleted."));
    }

    // ── 送出申請（draft/returned → pending）──────────────────────────────────

    public async Task<IActionResult> SubmitAsync(HttpRequest req, string id)
    {
        var userId = await GetUserIdAsync(req);

        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid write-off request ID format."));

        var currentUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var wo = currentUser?.IsSuperAdmin == true
            ? await db.WriteOffRecords.FirstOrDefaultAsync(x => x.Id == intId)
            : await db.WriteOffRecords.FirstOrDefaultAsync(x => x.Id == intId && x.SubmittedById == userId);
        if (wo is null) throw AppException.NotFound("WriteOffRecord");

        if (wo.ApprovalStatus != "draft" && wo.ApprovalStatus != "returned")
            throw AppException.BadRequest("Only draft or returned write-off requests can be submitted.");

        // 送簽時才取號：單號日期＝送簽日，草稿不佔號。
        // 退回（returned）重送時已有單號，不可重新配號，否則已流通的單號會被改掉。
        if (string.IsNullOrEmpty(wo.RequestNo))
            wo.RequestNo = await RequestNoGenerator.NextAsync(
                db.WriteOffRecords.Select(x => x.RequestNo), "WO-", Clock.Now);

        // 送簽日期只在首次送簽寫入：退回（returned）重送不改，與單號規則一致。
        wo.SubmittedAt ??= Clock.Now;

        // 送簽當下重新確認來源預支單仍可沖銷（可能在存草稿之後被退回 / 拒絕，或又送了追加）
        await EnsureAdvanceWriteOffableAsync(wo.AdvanceRequestId);
        // 母單未核准時沖銷單只能進簽核流程，不可走下方任何一條自動核准
        var parentApproved = await db.AdvanceRequests.AsNoTracking()
            .AnyAsync(a => a.Id == wo.AdvanceRequestId && a.ApprovalStatus == "approved");

        // 費用明細與同仁繳回至少擇一（防既有草稿繞過表單檢查）
        EnsureItemsOrReturned(await db.WriteOffItems.AnyAsync(i => i.WriteOffRecordId == wo.Id), wo);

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
            WriteOffParentGate.EnsureCanFinalize(parentApproved, "預支單");
            wo.ApprovalStatus   = "approved";
            wo.CurrentStepOrder = 1;
            wo.ReviewedAt       = Clock.Now;
            wo.ReviewedById     = userId;
            wo.ReviewNote       = "系統自動核准（Superadmin）";
            await db.SaveChangesAsync();
            var saDto = await reader.GetByIdAsync(wo.Id);
            return new OkObjectResult(ApiResponse.Ok(saDto, "Write-off request auto-approved."));
        }

        // 正規化各 designee 所屬步驟並驗證每個指定審核步驟皆有審核者
        await DesignatedReviewerHelper.ValidateAndNormalizeAsync(db, RequestType, wo.Id, wo.ApprovalItemId, userId);
        await db.SaveChangesAsync();

        // 查詢指定審核者清單傳給 ResolveStartingStepAsync（含 ApprovalStepOrder 綁定步驟）
        var designatedReviewers = await DesignatedReviewerHelper.ReadForFlowAsync(db, RequestType, wo.Id);

        // 自審跳過邏輯（與請款、預支一致，自審不升級）；
        // 上層級關卡在同部門找不到更高階者時，改由上層部門主管接手（escalation）
        var (startStep, autoApproved, escalation) = await approvalFlow.ResolveStartingStepAsync(
            wo.ApprovalItemId, userId, RequestType, designatedReviewers);

        if (autoApproved)
        {
            WriteOffParentGate.EnsureCanFinalize(parentApproved, "預支單");
            wo.ApprovalStatus   = "approved";
            wo.CurrentStepOrder = startStep;
            wo.ReviewedAt       = Clock.Now;
            wo.ReviewedById     = userId;
            wo.ReviewNote       = "系統自動核准（所有審核步驟皆為申請人本人）";
        }
        else
        {
            wo.ApprovalStatus   = "pending";
            wo.CurrentStepOrder = startStep;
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
        var msg = autoApproved ? "Write-off request auto-approved." : "Write-off request submitted.";
        return new OkObjectResult(ApiResponse.Ok(dto, msg));
    }

    // ── 差額撥款分期 ─────────────────────────────────────────────────────────

    /// <summary>
    /// 已核准的沖銷單設定 / 修改差額撥款明細（僅財務體系部門或 Superadmin）。
    /// 應撥總額 = 本次沖銷造成的超支增額（<see cref="WriteOffRefundCalculator"/>），未超支則不可設定。
    /// 核准「當下」的寫入走 PATCH /approval-tasks/write_off/{id}/review，兩者共用 InstallmentUpsertService。
    /// </summary>
    public async Task<IActionResult> UpsertInstallmentsAsync(HttpRequest req, string id)
    {
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid ID format."));

        var userId = await GetUserIdAsync(req);

        var user = await db.Users.AsNoTracking().Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return new UnauthorizedObjectResult(ApiResponse.Fail("User not found."));
        if (!user.IsSuperAdmin && !DepartmentCodes.FinancialAndAbove.Contains(user.Department?.Code ?? ""))
            throw AppException.Forbidden("僅財務體系部門或 Superadmin 可設定撥款明細。");

        var wo = await db.WriteOffRecords
                         .Include(w => w.Installments)
                         .FirstOrDefaultAsync(w => w.Id == intId)
                 ?? throw AppException.NotFound("WriteOffRecord");

        // 2026-11-09 業務決議：財務為最終撥款環節，可操作全部單據的撥款明細（含自己送出的），
        // 撤銷 2026-10「申請人不可操作自己單據」的限制。進入權限仍限財務部門 / Superadmin（見上方）。

        if (wo.ApprovalStatus != "approved")
            return new BadRequestObjectResult(ApiResponse.Fail("只有已核准的沖銷申請可以設定撥款明細。"));

        var refundDue = await WriteOffRefundCalculator.CalculateAsync(db, wo);
        if (refundDue <= 0)
            return new BadRequestObjectResult(ApiResponse.Fail("本次沖銷的現金未超過預支現金，無需撥款。"));

        var body = await req.ReadFromJsonAsync<UpsertInstallmentsRequest>(JsonOpts);
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        // 共用 validate + diff（不 SaveChanges）
        var newlyPaid = InstallmentUpsertService.Apply(
            db, wo.Installments, body.Installments, refundDue, userId,
            () => new WriteOffInstallment { WriteOffRecordId = wo.Id });

        await db.SaveChangesAsync();

        if (wo.SubmittedById.HasValue)
            foreach (var np in newlyPaid)
                await notifier.NotifyApplicantPaidAsync(
                    RequestType, wo.Id, wo.SubmittedById.Value, np.Amount, np.PaidAt,
                    installmentNo: np.InstallmentNo, totalInstallments: np.TotalInstallments);

        return new OkObjectResult(ApiResponse.Ok(
            new { wo.Id, InstallmentCount = body.Installments.Count },
            $"已更新 {body.Installments.Count} 筆撥款明細。"));
    }

    // ── 支票已支付註記 ───────────────────────────────────────────────────────

    /// <summary>
    /// 勾選 / 取消沖銷明細的「支票金額已支付」（僅財務管理部 <see cref="DepartmentCodes.FinanceStep"/> 或 Superadmin，
    /// 與撥款日 / 撥款明細 / 結案的判定範圍一致，刻意不含總監室 / 會計室）。
    /// 支票由公司直接付給廠商，不走撥款分期，僅以此旗標註記已付出。
    /// </summary>
    public async Task<IActionResult> UpdateCheckPaymentsAsync(HttpRequest req, string id)
    {
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid ID format."));

        var userId = await GetUserIdAsync(req);

        var user = await db.Users.AsNoTracking().Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return new UnauthorizedObjectResult(ApiResponse.Fail("User not found."));
        if (!user.IsSuperAdmin && !DepartmentCodes.FinanceStep.Contains(user.Department?.Code ?? ""))
            throw AppException.Forbidden("僅財務管理部或 Superadmin 可註記支票支付狀態。");

        var wo = await db.WriteOffRecords
                         .Include(w => w.Items)
                         .FirstOrDefaultAsync(w => w.Id == intId)
                 ?? throw AppException.NotFound("WriteOffRecord");

        // 2026-11-09 業務決議：財務為最終撥款環節，可操作全部單據的支票支付註記（含自己送出的），
        // 撤銷 2026-10「申請人不可操作自己單據」的限制。進入權限仍限財務部門 / Superadmin（見上方）。

        if (wo.ApprovalStatus is not ("pending" or "approved"))
            return new BadRequestObjectResult(ApiResponse.Fail("只有待審核或已核准的沖銷申請可以註記支票支付狀態。"));

        var body = await req.ReadFromJsonAsync<UpdateCheckPaymentsRequest>(JsonOpts);
        if (body is null || body.Items.Length == 0)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        foreach (var input in body.Items)
        {
            var item = wo.Items.FirstOrDefault(i => i.Id == input.ItemId)
                       ?? throw AppException.BadRequest($"找不到沖銷明細 Id={input.ItemId}。");

            if (input.CheckPaid && item.CheckAmount <= 0)
                throw AppException.BadRequest($"第 {item.SeqNo} 筆明細沒有支票金額，無法註記已支付。");

            item.CheckPaid     = input.CheckPaid;
            item.CheckPaidAt   = input.CheckPaid ? Clock.Now : null;
            item.CheckPaidById = input.CheckPaid ? userId : null;
        }

        await db.SaveChangesAsync();

        var paidCount = wo.Items.Count(i => i.CheckPaid);
        return new OkObjectResult(ApiResponse.Ok(
            new { wo.Id, PaidCount = paidCount },
            $"已更新支票支付狀態（已支付 {paidCount} 筆）。"));
    }

    // ── Private Helpers ──────────────────────────────────────────────────────

    /// <summary>
    /// 費用明細與「同仁繳回預支餘額」至少擇一（2026-10）：純匯回餘額時可不填明細（GrandTotal = 0），
    /// 不必為了送出而硬塞一筆假發票，否則實際費用核銷金額會錯。須在 ApplyReturnedCashAsync 之後呼叫。
    /// </summary>
    private static void EnsureItemsOrReturned(bool hasItems, WriteOffRecord wo)
    {
        if (!hasItems && (wo.ReturnedAmount ?? 0) <= 0)
            throw AppException.BadRequest("請至少填寫一筆費用明細，或填寫同仁匯回預支餘額。");
    }

    /// <summary>來源預支單是否可沖銷：已核准或財務已通過（<see cref="WriteOffParentGate"/>），且未結案。</summary>
    private async Task EnsureAdvanceWriteOffableAsync(AdvanceRequest ar)
    {
        await WriteOffParentGate.EnsureAdvanceWriteOffableAsync(db, ar);

        if (ar.IsClosed)
            throw AppException.BadRequest("此預支申請已結案，無法再沖銷。");
    }

    private async Task EnsureAdvanceWriteOffableAsync(int advanceRequestId)
    {
        var ar = await db.AdvanceRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == advanceRequestId)
                 ?? throw AppException.NotFound("AdvanceRequest");
        await EnsureAdvanceWriteOffableAsync(ar);
        // 母預支單的專案已過關帳時間 → 不可再修改 / 送出沖銷（Common/ProjectAccountingClose）
        await ProjectAccountingClose.EnsureOpenAsync(db, ar.ProjectId);
    }

    /// <summary>從 JWT Bearer Token 取出 sub claim 作為使用者 GUID</summary>
    /// <summary>
    /// 套用「同仁繳回預支餘額」multipart 欄位（returnedAmount / returnedAt / returnedProofFile / removeReturnedProof）。
    /// 只在表單帶有 returnedAmount key 時才動作（Update 不帶＝不變更）；空字串或 0 視為「無繳回」並清空四欄。
    /// 繳回金額不計入 GrandTotal（RefundDue、專案水位不受影響），只用於摘要的「尚未結清金額」。
    /// 上限 ＝ 現金側結餘（現金預支 − 現金核銷 − 他單已核准繳回；2026-11-23 起只看現金、不與月結互抵，
    /// 月結短支 / 超支皆不影響同仁應繳回）。
    /// 回傳被換掉 / 移除的舊憑證 URL，由呼叫端在主交易存檔後刪 blob；無須清理則回 null。
    /// 驗證全部通過後才上傳新檔，避免驗證失敗留下孤兒 blob。
    /// </summary>
    private async Task<string?> ApplyReturnedCashAsync(WriteOffRecord wo, IFormCollection form)
    {
        if (!form.ContainsKey("returnedAmount")) return null;

        var oldProofUrl = wo.ReturnedProofUrl;
        var amountStr   = form["returnedAmount"].ToString().Trim();

        decimal? amount = null;
        if (amountStr.Length > 0)
        {
            if (!decimal.TryParse(amountStr, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                throw AppException.BadRequest("繳回金額格式不正確。");
            if (parsed < 0)
                throw AppException.BadRequest("繳回金額不可為負數。");
            if (parsed > 0) amount = parsed;
        }

        // 無繳回：四欄一併清空
        if (amount is null)
        {
            wo.ReturnedAmount = null;
            wo.ReturnedAt = null;
            wo.ReturnedProofFileName = null;
            wo.ReturnedProofUrl = null;
            return oldProofUrl;
        }

        // 繳回日期
        var returnedAtStr = form["returnedAt"].ToString().Trim();
        if (returnedAtStr.Length == 0)
            throw AppException.BadRequest("請填寫繳回日期。");
        if (!DateTime.TryParseExact(returnedAtStr, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var returnedAt))
            throw AppException.BadRequest("繳回日期格式不正確（須為 yyyy-MM-dd）。");
        RequestDateGuard.Ensure(returnedAt, "繳回日期");

        // 憑證：新檔案，或保留既有（未被要求移除）
        var proofFile = form.Files.GetFile("returnedProofFile");
        var removeProof = string.Equals(form["removeReturnedProof"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
        var keepsExisting = proofFile is null && !removeProof && !string.IsNullOrEmpty(oldProofUrl);
        if (proofFile is null && !keepsExisting)
            throw AppException.BadRequest("請上傳繳回憑證（匯款單或收據照片）。");

        // 上限：同一預支單其他已核准沖銷的核銷與繳回
        var adv = await db.AdvanceRequests.AsNoTracking()
            .Where(a => a.Id == wo.AdvanceRequestId)
            .Select(a => new { a.GrandTotal, a.CheckTotal })
            .FirstOrDefaultAsync();
        var others = await db.WriteOffRecords.AsNoTracking()
            .Where(w => w.AdvanceRequestId == wo.AdvanceRequestId && w.ApprovalStatus == "approved" && w.Id != wo.Id)
            .Select(w => new { w.GrandTotal, w.CheckTotal, w.ReturnedAmount })
            .ToListAsync();
        var otherReturned = others.Sum(o => o.ReturnedAmount ?? 0m);
        var totalDiff = (adv?.GrandTotal ?? 0m) - others.Sum(o => o.GrandTotal) - wo.GrandTotal - otherReturned;
        var cashDiff  = totalDiff - ((adv?.CheckTotal ?? 0m) - others.Sum(o => o.CheckTotal) - wo.CheckTotal);
        var max = Math.Max(0m, cashDiff);
        if (amount > max)
            throw AppException.BadRequest(
                $"繳回金額不可超過現金尚未結清金額 {max:N0} 元（現金預支 − 已核准現金核銷 − 本次現金核銷 − 已核准繳回；月結由公司直接支付廠商，不需繳回）。");

        wo.ReturnedAmount = amount;
        wo.ReturnedAt     = returnedAt;

        if (proofFile is not null)
        {
            var newUrl = await AttachmentProcessor.UploadItemFileAsync(proofFile, blob, ContainerName);
            var name = Path.GetFileName(proofFile.FileName ?? "");
            wo.ReturnedProofFileName = name.Length > 255 ? name[..255] : (name.Length == 0 ? null : name);
            wo.ReturnedProofUrl = newUrl;
            return oldProofUrl;   // 換檔：舊憑證存檔後刪除
        }

        return null;              // 保留既有憑證
    }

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
    /// excludeWriteOffRecordId：更新時傳入自身 ID 以排除自身明細。
    /// </summary>
    private Task ValidateInvoiceUniquenessAsync(
        WriteOffItemMetadata[] items,
        int? excludeWriteOffRecordId)
        => InvoiceUniquenessChecker.EnsureUniqueAsync(
            db,
            items.Select(i => i.InvoiceNo),
            excludeWriteOffRecordId is { } id
                ? (InvoiceUniquenessChecker.InvoiceSource.WriteOff, id)
                : null);

    /// <summary>
    /// 依 multipart metadata 與上傳檔案清單，組裝 WriteOffItem 清單並上傳至 Blob Storage。
    /// </summary>
    private async Task<List<WriteOffItem>> BuildWriteOffItemsAsync(
        WriteOffItemMetadata[] items,
        IReadOnlyList<IFormFile> files)
    {
        var result = new List<WriteOffItem>(items.Length);

        foreach (var (item, idx) in items.Select((v, i) => (v, i)))
        {
            string? fileUrl = null;

            if (item.FileIndex >= 0 && item.FileIndex < files.Count)
            {
                var file = files[item.FileIndex];
                fileUrl = await AttachmentProcessor.UploadItemFileAsync(file, blob, ContainerName);
            }

            result.Add(new WriteOffItem
            {
                Category    = item.Category,
                SeqNo       = item.SeqNo,
                ItemName    = item.ItemName,
                UnitPrice   = item.UnitPrice,
                Quantity    = item.Quantity,
                TotalPrice  = item.TotalPrice,
                CashAmount  = item.CashAmount,
                CheckAmount = item.CheckAmount,
                Note        = item.Note,
                InvoiceNo   = item.InvoiceNo,
                FileName    = item.FileName,
                FileUrl     = fileUrl,
                InvoiceDate = item.InvoiceDate,
                BuyerTaxId  = item.BuyerTaxId,
                NoBuyerTaxIdReason = item.NoBuyerTaxIdReason,
                SortOrder   = item.SortOrder > 0 ? item.SortOrder : idx,
            });
        }

        return result;
    }
}
