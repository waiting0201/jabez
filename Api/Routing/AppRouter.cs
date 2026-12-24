using Jabez.Api.Common;
using Jabez.Api.Handlers;
using Jabez.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace Jabez.Api.Routing;

/// <summary>
/// 核心路由分派器。
/// 接收 (method, route) → 拆解 segments → C# List Pattern 分派到對應 Handler。
/// </summary>
public sealed class AppRouter(
    ILogger<AppRouter>     logger,
    IJwtService            jwt,
    Data.AppDbContext      db,
    HealthHandler          health,
    AuthHandler            auth,
    UserHandler            users,
    RoleHandler            roles,
    PermissionHandler      perms,
    SettingsHandler        settings,
    DepartmentHandler      depts,
    JobTitleHandler        jobTitles,
    VendorHandler          vendors,
    ApprovalHandler        approvals,
    ProjectHandler         projects,
    PaymentRequestHandler  paymentRequests,
    LeaveRequestHandler    leaveRequests,
    LeaveRevocationHandler leaveRevocations,
    ShiftChangeRequestHandler shiftChanges,
    TravelRequestHandler   travelRequests,
    OvertimeRequestHandler overtimeRequests,
    AttendanceHandler      attendances,
    ShiftScheduleHandler   shiftSchedules,
    ActivityDayHandler     activityDays,
    DisasterDayOffHandler  disasterDays,
    ShiftScheduleReportHandler shiftScheduleReport,
    ShiftScheduleReminderAdminHandler shiftScheduleReminders,
    ApprovalTaskHandler    approvalTasks,
    InsuranceBracketHandler insuranceBrackets,
    PayrollHandler         payroll,
    OvertimeReportHandler  overtimeReport,
    CompensatoryReportHandler compensatoryReport,
    WorkHoursReportHandler workHoursReport,
    PaymentReportHandler   paymentReport,
    ProjectWaterLevelHandler projectWaterLevel,
    InvoiceOcrHandler      invoiceOcr,
    QuoteOcrHandler        quoteOcr,
    PreReviewRequestHandler preReviewRequests,
    AdvanceRequestHandler           advanceRequests,
    WriteOffRequestHandler          writeOffRequests,
    TravelWriteOffRequestHandler    travelWriteOffRequests,
    CalendarDayHandler              calendarDays,
    FileHandler                     files,
    LineHandler                     line,
    GeminiUsageHandler              geminiUsage,
    TravelPaymentRequestHandler     travelPaymentRequests,
    AttendanceReminderAdminHandler  attendanceReminderAdmin,
    AttendanceReminderLogHandler    attendanceReminderLogs,
    PaymentReminderLogHandler       paymentReminderLogs,
    EmployeeProfileHandler          employeeProfile,
    NotificationHandler             notifications)
{
    /// <summary>
    /// 會燒付費額度 / 外部 API 的端點（權限表皆為 null＝登入即可）的每人速率限制。
    /// 規則與數值集中在 <see cref="UserRateLimiter.Limits"/>。
    /// </summary>
    private static void EnforceRateLimit(string method, string[] segments, System.Security.Claims.ClaimsPrincipal principal)
    {
        UserRateLimiter.Rule[]? rules = (method, segments) switch
        {
            ("POST", ["invoice-ocr"]) or ("POST", ["quote-ocr"])
                => [UserRateLimiter.Limits.OcrPerMinute, UserRateLimiter.Limits.OcrPerDay],
            ("GET", ["vendors", "lookup-by-tax-id"])
                => [UserRateLimiter.Limits.GcisPerMinute],
            _ => null,
        };
        if (rules is null) return;

        var key = principal.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        if (string.IsNullOrEmpty(key)) throw AppException.Unauthorized();
        UserRateLimiter.Enforce(key, rules);
    }

    private async Task EnsureSecurityStampAsync(ClaimsPrincipal principal)
    {
        var stampClaim = principal.FindFirst(AuthPolicy.SecurityStampClaim)?.Value;
        if (stampClaim is null) return; // 舊 token（部署前簽發），相容放行

        var sub = principal.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(sub, out var userId) || !Guid.TryParse(stampClaim, out var tokenStamp))
            throw AppException.Unauthorized("Invalid or missing Bearer token.");

        var current = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.SecurityStamp, u.Status })
            .FirstOrDefaultAsync();
        if (current is null || current.Status == "inactive" || current.SecurityStamp != tokenStamp)
            throw AppException.Unauthorized("Session is no longer valid. Please sign in again.");
    }

    public async Task<IActionResult> RouteAsync(HttpRequest req, string route)
    {
        var method   = req.Method.ToUpper();
        var segments = route.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        logger.LogDebug("Router: method={Method} route={Route}", method, route);

        // CORS preflight — 允許所有 OPTIONS
        if (method == "OPTIONS")
            return new OkResult();

        // 驗證 JWT + 權限檢查（公開路由跳過）
        if (!IsPublicRoute(method, segments))
        {
            var principal = await jwt.ValidateRequestAsync(req);
            if (principal is null)
                return new UnauthorizedObjectResult(
                    ApiResponse.Fail("Unauthorized.", "Invalid or missing Bearer token."));

            // 安全戳記 / 帳號狀態驗證：JWT 本身無狀態，停用 / 改密碼 / 換角色 / 改部門職稱後舊 token 仍簽章有效，
            // 故每個請求以 PK 查一次 DB（只取兩個欄位）。token 無 sstamp claim＝部署前簽發的舊 token，放行至自然過期（≤ 60 分）。
            await EnsureSecurityStampAsync(principal);

            // 首次登入強制改密碼：token 帶 pwd_change_required 時，改密碼以外的受保護端點一律 403。
            // 放在所有權限檢查之前 —— 這道門不分角色（Superadmin 之外的人都適用；Superadmin 不會被標記）。
            if (principal.FindFirst(AuthPolicy.PasswordChangeRequiredClaim)?.Value == "true"
                && !IsAllowedWhilePasswordChangeRequired(method, segments))
                throw AppException.Forbidden("首次登入必須先修改密碼，完成後才能使用系統其他功能。");

            // Superadmin-only 路由檢查
            if (IsSuperAdminRoute(method, segments))
                RequireSuperAdmin(principal);

            // 撥款日 / 退款日端點：必須是財務體系部門或 Superadmin（縱深防禦：
            // 即使 Handler 內部的部門檢查被誤刪，路由層仍會擋下）
            if (IsFinanceOrSuperAdminRoute(method, segments))
                RequireFinanceOrSuperAdmin(principal);

            var requiredPermission = GetRequiredPermission(method, segments);
            if (requiredPermission is not null)
                RequirePermission(principal, requiredPermission);

            // 付費 / 外部 API 端點的每人速率限制（OCR → Gemini、統編查詢 → GCIS），以 JWT sub 為鍵，超限回 429
            EnforceRateLimit(method, segments, principal);

            // 把 principal 寫入 HttpContext.User，讓 Handler 透過 IHttpContextAccessor 可取得
            req.HttpContext.User = principal;
        }

        // List Pattern 路由分派（C# 12）
        return (method, segments) switch
        {
            // ── Health ───────────────────────────────────────────────────────
            ("GET",    ["health"])                    => health.Get(),

            // ── Files (Blob 代理) ──────────────────────────────────────────────
            // 頭像為公開路由；簽名檔需 JWT（登入即可，2026-10 起不再公開）；原住民證明屬 HR 敏感資料需 JWT + users:read
            ("GET",    ["files", "signatures", var fileName])        => await files.GetSignatureAsync(fileName),
            ("GET",    ["files", "avatars", var fileName])           => await files.GetAvatarAsync(fileName),
            ("GET",    ["files", "indigenous-proofs", var fileName]) => await files.GetIndigenousProofAsync(fileName),
            ("GET",    ["files", "low-income-proofs", var fileName]) => await files.GetLowIncomeProofAsync(fileName),
            ("GET",    ["files", "disabled-proofs", var fileName])   => await files.GetDisabledProofAsync(fileName),
            ("GET",    ["files", "id-cards", var fileName])          => await files.GetIdCardAsync(fileName),
            ("GET",    ["files", "education-proofs", var fileName])  => await files.GetEducationProofAsync(fileName),
            ("GET",    ["files", "passbooks", var fileName])         => await files.GetPassbookAsync(fileName),
            ("GET",    ["files", "vendor-passbooks", var fileName])  => await files.GetVendorPassbookAsync(fileName),
            ("GET",    ["files", "vendor-id-cards", var fileName])   => await files.GetVendorIdCardAsync(fileName),
            // quotes / request-attachments 的 blob name 含日期子路徑（yyyy/MM/{guid}{ext}），需以 slice pattern 接多段
            ("GET",    ["files", "quotes", .. var quotePath])             => await files.GetQuoteAsync(string.Join("/", quotePath)),
            ("GET",    ["files", "request-attachments", .. var attPath]) => await files.GetRequestAttachmentAsync(string.Join("/", attPath)),
            // 明細憑證（發票 / 收據）：前端平常直接用 blob 原始網址，此代理只供預覽 HEIC 時取 bytes 轉檔（避開 Storage CORS）
            ("GET",    ["files", var itemContainer and ("invoices" or "advance-files" or "write-off-invoices" or "travel-write-off-invoices"), .. var itemPath])
                => await files.GetItemFileAsync(itemContainer, string.Join("/", itemPath)),

            // ── Auth ──────────────────────────────────────────────────────────
            ("POST",   ["auth", "login"])             => await auth.LoginAsync(req),
            ("POST",   ["auth", "refresh"])           => await auth.RefreshAsync(req),
            ("POST",   ["auth", "logout"])            => await auth.LogoutAsync(req),
            ("POST",   ["auth", "change-password"])   => await auth.ChangePasswordAsync(req),

            // ── Users ─────────────────────────────────────────────────────────
            ("GET",    ["users", "lookup"])           => await users.GetLookupAsync(req),
            ("GET",    ["users"])                     => await users.GetAllAsync(req),
            ("POST",   ["users"])                     => await users.CreateAsync(req),
            ("POST",   ["users", var id, "send-credentials"]) => await users.SendCredentialsAsync(req, id),
            // 人事資料卡：必須在 ["users", var id] catch-all 之前
            ("GET",    ["users", var id, "profile"])  => await employeeProfile.GetByUserIdAsync(req, id),
            ("PUT",    ["users", var id, "profile"])  => await employeeProfile.UpsertAsync(req, id),
            ("GET",    ["users", var id, "annual-leave"]) => await users.GetAnnualLeaveAsync(req, id),
            ("GET",    ["users", var id])             => await users.GetByIdAsync(req, id),
            ("PUT",    ["users", var id])             => await users.UpdateAsync(req, id),
            ("PATCH",  ["users", var id])             => await users.UpdateAsync(req, id),
            ("DELETE", ["users", var id])             => await users.DeleteAsync(id),

            // ── Roles ──────────────────────────────────────────────────────────
            ("GET",    ["roles"])                     => await roles.GetAllAsync(),
            ("POST",   ["roles"])                     => await roles.CreateAsync(req),
            ("GET",    ["roles", var id])             => await roles.GetByIdAsync(id),
            ("PUT",    ["roles", var id])             => await roles.UpdateAsync(req, id),
            ("PATCH",  ["roles", var id])             => await roles.UpdateAsync(req, id),
            ("DELETE", ["roles", var id])             => await roles.DeleteAsync(req, id),

            // ── Permissions ────────────────────────────────────────────────────
            ("GET",    ["permissions"])               => await perms.GetAllAsync(),
            ("POST",   ["permissions"])               => await perms.CreateAsync(req),
            ("GET",    ["permissions", var id])       => await perms.GetByIdAsync(id),
            ("PUT",    ["permissions", var id])       => await perms.UpdateAsync(req, id),
            ("PATCH",  ["permissions", var id])       => await perms.UpdateAsync(req, id),
            ("DELETE", ["permissions", var id])       => await perms.DeleteAsync(id),

            // ── Settings ───────────────────────────────────────────────────────
            ("GET",    ["settings"])                  => await settings.GetAsync(),
            ("GET",    ["work-mode"])                 => await settings.GetWorkModeAsync(),
            ("PATCH",  ["settings"])                  => await settings.UpdateAsync(req),

            // ── Departments ────────────────────────────────────────────────────
            ("GET",    ["departments", "lookup"])     => await depts.GetLookupAsync(req),
            ("GET",    ["departments"])               => await depts.GetAllAsync(),
            ("POST",   ["departments"])               => await depts.CreateAsync(req),
            ("GET",    ["departments", var id])       => await depts.GetByIdAsync(id),
            ("PUT",    ["departments", var id])       => await depts.UpdateAsync(req, id),
            ("PATCH",  ["departments", var id])       => await depts.UpdateAsync(req, id),
            ("DELETE", ["departments", var id])       => await depts.DeleteAsync(id),

            // ── Job Titles ─────────────────────────────────────────────────────
            ("GET",    ["job-titles", "lookup"])      => await jobTitles.GetLookupAsync(),
            ("GET",    ["job-titles"])                => await jobTitles.GetAllAsync(),
            ("POST",   ["job-titles"])                => await jobTitles.CreateAsync(req),
            ("GET",    ["job-titles", var id])        => await jobTitles.GetByIdAsync(id),
            ("PUT",    ["job-titles", var id])        => await jobTitles.UpdateAsync(req, id),
            ("PATCH",  ["job-titles", var id])        => await jobTitles.UpdateAsync(req, id),
            ("DELETE", ["job-titles", var id])        => await jobTitles.DeleteAsync(id),

            // ── Vendors（廠商管理）─────────────────────────────────────────
            ("GET",    ["vendors", "lookup"])              => await vendors.GetLookupAsync(),
            ("GET",    ["vendors", "lookup-by-tax-id"])    => await vendors.LookupByTaxIdAsync(req),
            ("GET",    ["vendors"])                   => await vendors.GetAllAsync(req),
            ("POST",   ["vendors"])                   => await vendors.CreateAsync(req),
            ("GET",    ["vendors", var id])           => await vendors.GetByIdAsync(id),
            ("PUT",    ["vendors", var id])           => await vendors.UpdateAsync(req, id),
            ("PATCH",  ["vendors", var id])           => await vendors.UpdateAsync(req, id),
            ("DELETE", ["vendors", var id])           => await vendors.DeleteAsync(id),

            // ── Approval Items ─────────────────────────────────────────────────
            // active：輕量級查詢，免 approvals:read 權限（必須在 var id 模式之前）
            ("GET",    ["approval-items", "active"])  => await approvals.GetActiveByTypeAsync(req),
            ("GET",    ["approval-items"])            => await approvals.GetAllAsync(),
            ("POST",   ["approval-items"])            => await approvals.CreateAsync(req),
            ("GET",    ["approval-items", var id])    => await approvals.GetByIdAsync(id),
            ("PUT",    ["approval-items", var id])    => await approvals.UpdateAsync(req, id),
            ("PATCH",  ["approval-items", var id])    => await approvals.UpdateAsync(req, id),
            ("DELETE", ["approval-items", var id])    => await approvals.DeleteAsync(id),
            // Steps
            ("POST",   ["approval-items", var id, "steps"])                        => await approvals.AddStepAsync(req, id),
            ("PUT",    ["approval-items", var id, "steps", var stepId])            => await approvals.UpdateStepAsync(req, id, stepId),
            ("PATCH",  ["approval-items", var id, "steps", var stepId])            => await approvals.UpdateStepAsync(req, id, stepId),
            ("DELETE", ["approval-items", var id, "steps", var stepId])            => await approvals.DeleteStepAsync(id, stepId),

            // ── Projects ───────────────────────────────────────────────────────
            ("GET",    ["projects", "years"])             => await projects.GetYearsAsync(),
            ("GET",    ["projects", "active"])            => await projects.GetActiveAsync(req),
            ("GET",    ["projects"])                    => await projects.GetAllAsync(req),
            ("POST",   ["projects"])                    => await projects.CreateAsync(req),
            ("GET",    ["projects", var id])            => await projects.GetByIdAsync(req, id),
            ("PUT",    ["projects", var id])            => await projects.UpdateAsync(req, id),
            ("PATCH",  ["projects", var id])            => await projects.UpdateAsync(req, id),
            ("DELETE", ["projects", var id])            => await projects.DeleteAsync(id),

            // ── Invoice OCR ────────────────────────────────────────────────────
            ("POST",   ["invoice-ocr"])                            => await invoiceOcr.RecognizeAsync(req),

            // ── Quote OCR（報價單辨識，登入即可）──────────────────────────────────
            ("POST",   ["quote-ocr"])                              => await quoteOcr.RecognizeAsync(req),

            // ── Pre-Review Requests（預審申請）─────────────────────────────────────
            ("GET",    ["pre-review-requests"])                       => await preReviewRequests.GetAllAsync(req),
            ("POST",   ["pre-review-requests"])                       => await preReviewRequests.CreateAsync(req),
            ("PATCH",  ["pre-review-requests", var id, "submit"])     => await preReviewRequests.SubmitAsync(req, id),
            ("GET",    ["pre-review-requests", var id])               => await preReviewRequests.GetByIdAsync(req, id),
            ("PUT",    ["pre-review-requests", var id])               => await preReviewRequests.UpdateAsync(req, id),
            ("PATCH",  ["pre-review-requests", var id])               => await preReviewRequests.UpdateAsync(req, id),
            ("DELETE", ["pre-review-requests", var id])               => await preReviewRequests.DeleteAsync(req, id),

            // ── Payment Requests ───────────────────────────────────────────────
            ("GET",    ["payment-requests"])                       => await paymentRequests.GetAllAsync(req),
            ("POST",   ["payment-requests"])                       => await paymentRequests.CreateAsync(req),
            ("PATCH",  ["payment-requests", var id, "submit"])        => await paymentRequests.SubmitAsync(req, id),
            ("PATCH",  ["payment-requests", var id, "installments"])  => await paymentRequests.UpsertInstallmentsAsync(req, id),
            ("GET",    ["payment-requests", var id])               => await paymentRequests.GetByIdAsync(req, id),
            ("PUT",    ["payment-requests", var id])               => await paymentRequests.UpdateAsync(req, id),
            ("PATCH",  ["payment-requests", var id])               => await paymentRequests.UpdateAsync(req, id),
            ("DELETE", ["payment-requests", var id])               => await paymentRequests.DeleteAsync(req, id),

            // ── Advance Requests ──────────────────────────────────────────────
            ("GET",    ["advance-requests"])                                    => await advanceRequests.GetAllAsync(req),
            ("POST",   ["advance-requests"])                                   => await advanceRequests.CreateAsync(req),
            ("PATCH",  ["advance-requests", var id, "submit"])                 => await advanceRequests.SubmitAsync(req, id),
            ("POST",   ["advance-requests", var id, "supplements"])            => await advanceRequests.CreateSupplementAsync(req, id),
            ("PATCH",  ["advance-requests", var id, "supplements", var round]) => await advanceRequests.UpdateSupplementAsync(req, id, round),
            ("DELETE", ["advance-requests", var id, "supplements", var round]) => await advanceRequests.DeleteSupplementAsync(req, id, round),
            ("PATCH",  ["advance-requests", var id, "installments"])           => await advanceRequests.UpsertInstallmentsAsync(req, id),
            // linkable-pre-reviews 必須排在 ["advance-requests", var id] 之前，否則會被當成 id 吃掉
            ("GET",    ["advance-requests", "linkable-pre-reviews"])           => await advanceRequests.GetLinkablePreReviewsAsync(req),
            ("GET",    ["advance-requests", var id])                           => await advanceRequests.GetByIdAsync(req, id),
            ("PUT",    ["advance-requests", var id])                           => await advanceRequests.UpdateAsync(req, id),
            ("PATCH",  ["advance-requests", var id])                           => await advanceRequests.UpdateAsync(req, id),
            ("DELETE", ["advance-requests", var id])                           => await advanceRequests.DeleteAsync(req, id),

            // ── Write-Off Requests ──────────────────────────────────────────
            ("GET",    ["write-off-requests", "available-advances"])            => await writeOffRequests.GetAvailableAdvancesAsync(req),
            ("GET",    ["write-off-requests", "by-advance", var advanceId])     => await writeOffRequests.GetByAdvanceAsync(req, advanceId),
            ("GET",    ["write-off-requests"])                                  => await writeOffRequests.GetAllAsync(req),
            ("POST",   ["write-off-requests"])                                 => await writeOffRequests.CreateAsync(req),
            ("PATCH",  ["write-off-requests", var id, "submit"])               => await writeOffRequests.SubmitAsync(req, id),
            ("PATCH",  ["write-off-requests", var id, "installments"])         => await writeOffRequests.UpsertInstallmentsAsync(req, id),
            ("PATCH",  ["write-off-requests", var id, "check-payments"])       => await writeOffRequests.UpdateCheckPaymentsAsync(req, id),
            ("GET",    ["write-off-requests", var id])                         => await writeOffRequests.GetByIdAsync(req, id),
            ("PUT",    ["write-off-requests", var id])                         => await writeOffRequests.UpdateAsync(req, id),
            ("PATCH",  ["write-off-requests", var id])                         => await writeOffRequests.UpdateAsync(req, id),
            ("DELETE", ["write-off-requests", var id])                         => await writeOffRequests.DeleteAsync(req, id),

            // ── Travel Payment Requests ─────────────────────────────────────
            ("GET",    ["travel-payment-requests"])                                    => await travelPaymentRequests.GetAllAsync(req),
            ("POST",   ["travel-payment-requests"])                                    => await travelPaymentRequests.CreateAsync(req),
            ("PATCH",  ["travel-payment-requests", var id, "submit"])                  => await travelPaymentRequests.SubmitAsync(req, id),
            ("PATCH",  ["travel-payment-requests", var id, "installments"])            => await travelPaymentRequests.UpsertInstallmentsAsync(req, id),
            ("GET",    ["travel-payment-requests", var id])                            => await travelPaymentRequests.GetByIdAsync(req, id),
            ("PUT",    ["travel-payment-requests", var id])                            => await travelPaymentRequests.UpdateAsync(req, id),
            ("PATCH",  ["travel-payment-requests", var id])                            => await travelPaymentRequests.UpdateAsync(req, id),
            ("DELETE", ["travel-payment-requests", var id])                            => await travelPaymentRequests.DeleteAsync(req, id),

            // ── Travel Write-Off Requests ───────────────────────────────────
            ("GET",    ["travel-write-off-requests", "available-travels"])      => await travelWriteOffRequests.GetAvailableTravelsAsync(req),
            ("GET",    ["travel-write-off-requests"])                           => await travelWriteOffRequests.GetAllAsync(req),
            ("POST",   ["travel-write-off-requests"])                          => await travelWriteOffRequests.CreateAsync(req),
            ("PATCH",  ["travel-write-off-requests", var id, "submit"])        => await travelWriteOffRequests.SubmitAsync(req, id),
            ("GET",    ["travel-write-off-requests", var id])                  => await travelWriteOffRequests.GetByIdAsync(req, id),
            ("PUT",    ["travel-write-off-requests", var id])                  => await travelWriteOffRequests.UpdateAsync(req, id),
            ("PATCH",  ["travel-write-off-requests", var id])                  => await travelWriteOffRequests.UpdateAsync(req, id),
            ("DELETE", ["travel-write-off-requests", var id])                  => await travelWriteOffRequests.DeleteAsync(req, id),

            // ── Holiday Travel Requests（假日執行活動，共用 TravelRequestHandler）──────
            ("GET",    ["holiday-travel-requests", "count-holidays"])      => await travelRequests.CountHolidaysAsync(req),
            ("GET",    ["holiday-travel-requests"])                        => await travelRequests.GetAllAsync(req, isHolidayTravel: true),
            ("POST",   ["holiday-travel-requests"])                        => await travelRequests.CreateAsync(req, isHolidayTravel: true),
            ("PATCH",  ["holiday-travel-requests", var id, "submit"])      => await travelRequests.SubmitAsync(req, id, isHolidayTravel: true),
            ("PATCH",  ["holiday-travel-requests", var id, "installments"]) => await travelRequests.UpsertInstallmentsAsync(req, id, isHolidayTravel: true),
            ("GET",    ["holiday-travel-requests", var id])                => await travelRequests.GetByIdAsync(req, id, isHolidayTravel: true),
            ("PUT",    ["holiday-travel-requests", var id])                => await travelRequests.UpdateAsync(req, id, isHolidayTravel: true),
            ("PATCH",  ["holiday-travel-requests", var id])                => await travelRequests.UpdateAsync(req, id, isHolidayTravel: true),
            ("DELETE", ["holiday-travel-requests", var id])                => await travelRequests.DeleteAsync(req, id, isHolidayTravel: true),

            // ── Calendar Days（行事曆管理）─────────────────────────────────────────
            ("GET",    ["calendar-days"])                                  => await calendarDays.GetByYearAsync(req),
            ("GET",    ["calendar-days", "double-pay"])                   => await calendarDays.GetDoublePayDaysAsync(req),
            ("GET",    ["calendar-days", "double-pay", "ineligible"])     => await calendarDays.GetDoublePayIneligibleAsync(req),
            ("POST",   ["calendar-days", "double-pay"])                   => await calendarDays.CreateDoublePayDayAsync(req),
            ("PUT",    ["calendar-days", "double-pay", var dpUpdId])      => await calendarDays.UpdateDoublePayDayAsync(dpUpdId, req),
            ("DELETE", ["calendar-days", "double-pay", var dpId])         => await calendarDays.DeleteDoublePayDayAsync(dpId),
            ("POST",   ["calendar-days", "import"])                       => await calendarDays.ImportYearAsync(req),
            ("POST",   ["calendar-days"])                                 => await calendarDays.CreateAsync(req),
            ("PUT",    ["calendar-days", var id])                         => await calendarDays.UpdateAsync(req, id),
            ("PATCH",  ["calendar-days", var id])                         => await calendarDays.UpdateAsync(req, id),
            ("DELETE", ["calendar-days", var id])                         => await calendarDays.DeleteAsync(id),

            // ── Leave Requests ─────────────────────────────────────────────────
            ("GET",    ["leave-requests"])                         => await leaveRequests.GetAllAsync(req),
            ("POST",   ["leave-requests"])                         => await leaveRequests.CreateAsync(req),
            ("GET",    ["leave-requests", "compensatory-hours"])  => await leaveRequests.GetCompensatoryHoursAsync(req),
            ("GET",    ["leave-requests", "annual-quota"])        => await leaveRequests.GetAnnualQuotaAsync(req),
            ("GET",    ["leave-requests", "ceremonial-quota"])    => await leaveRequests.GetCeremonialQuotaAsync(req),
            ("GET",    ["leave-requests", "menstrual-quota"])     => await leaveRequests.GetMenstrualQuotaAsync(req),
            ("GET",    ["leave-requests", "marriage-quota"])      => await leaveRequests.GetMarriageQuotaAsync(req),
            ("GET",    ["leave-requests", "maternity-status"])    => await leaveRequests.GetMaternityStatusAsync(req),
            ("GET",    ["leave-requests", "bereavement-quota"])   => await leaveRequests.GetBereavementQuotaAsync(req),
            ("GET",    ["leave-requests", "senior-executive-eligibility"]) => await leaveRequests.GetSeniorExecutiveEligibilityAsync(req),
            ("GET",    ["leave-requests", "senior-executive-quota"]) => await leaveRequests.GetSeniorExecutiveQuotaAsync(req),
            ("GET",    ["leave-requests", "parental-quota"])      => await leaveRequests.GetParentalQuotaAsync(req),
            ("GET",    ["leave-requests", "working-days"])        => await leaveRequests.GetWorkingDaysAsync(req),
            ("PATCH",  ["leave-requests", var id, "submit"])      => await leaveRequests.SubmitAsync(req, id),
            // 銷假子資源必須排在 ["leave-requests", var id] 之前（List Pattern 由上而下比對）
            ("GET",    ["leave-requests", var id, "revocable-dates"]) => await leaveRevocations.GetRevocableDatesAsync(req, id),
            ("POST",   ["leave-requests", var id, "revocations"])     => await leaveRevocations.CreateAsync(req, id),
            ("GET",    ["leave-requests", var id])                 => await leaveRequests.GetByIdAsync(req, id),
            ("PUT",    ["leave-requests", var id])                 => await leaveRequests.UpdateAsync(req, id),
            ("PATCH",  ["leave-requests", var id])                 => await leaveRequests.UpdateAsync(req, id),
            ("DELETE", ["leave-requests", var id])                 => await leaveRequests.DeleteAsync(req, id),

            // ── Leave Revocations（銷假；沿用 leave-requests:* 權限） ───────────
            // 改班申請（§3.5.2）。⚠ List Pattern 由上而下比對：
            //    changeable-dates / submit 這類三段式必須排在兩段式 ["shift-changes", var id] 之前
            ("GET",    ["shift-changes", "changeable-dates"])      => await shiftChanges.GetChangeableDatesAsync(req),
            ("POST",   ["shift-changes", "preview"])               => await shiftChanges.PreviewAsync(req),
            ("PATCH",  ["shift-changes", var scId, "submit"])      => await shiftChanges.SubmitAsync(req, scId),
            ("GET",    ["shift-changes"])                          => await shiftChanges.GetAllAsync(req),
            ("POST",   ["shift-changes"])                          => await shiftChanges.CreateAsync(req),
            ("GET",    ["shift-changes", var scGetId])             => await shiftChanges.GetByIdAsync(req, scGetId),
            ("PUT",    ["shift-changes", var scPutId])             => await shiftChanges.UpdateAsync(req, scPutId),
            ("PATCH",  ["shift-changes", var scPatchId])           => await shiftChanges.UpdateAsync(req, scPatchId),
            ("DELETE", ["shift-changes", var scDelId])             => await shiftChanges.DeleteAsync(req, scDelId),

            ("GET",    ["leave-revocations"])                      => await leaveRevocations.GetAllAsync(req),
            ("PATCH",  ["leave-revocations", var id, "submit"])    => await leaveRevocations.SubmitAsync(req, id),
            ("GET",    ["leave-revocations", var id])              => await leaveRevocations.GetByIdAsync(req, id),
            ("PUT",    ["leave-revocations", var id])              => await leaveRevocations.UpdateAsync(req, id),
            ("PATCH",  ["leave-revocations", var id])              => await leaveRevocations.UpdateAsync(req, id),
            ("DELETE", ["leave-revocations", var id])              => await leaveRevocations.DeleteAsync(req, id),

            // ── Travel Requests ────────────────────────────────────────────────
            ("GET",    ["travel-requests"])                        => await travelRequests.GetAllAsync(req),
            ("POST",   ["travel-requests"])                        => await travelRequests.CreateAsync(req),
            ("PATCH",  ["travel-requests", var id, "submit"])        => await travelRequests.SubmitAsync(req, id),
            ("PATCH",  ["travel-requests", var id, "installments"])  => await travelRequests.UpsertInstallmentsAsync(req, id),
            ("GET",    ["travel-requests", var id])                => await travelRequests.GetByIdAsync(req, id),
            ("PUT",    ["travel-requests", var id])                => await travelRequests.UpdateAsync(req, id),
            ("PATCH",  ["travel-requests", var id])                => await travelRequests.UpdateAsync(req, id),
            ("DELETE", ["travel-requests", var id])                => await travelRequests.DeleteAsync(req, id),

            // ── Overtime Requests ─────────────────────────────────────────────
            ("GET",    ["overtime-requests"])                      => await overtimeRequests.GetAllAsync(req),
            ("POST",   ["overtime-requests"])                      => await overtimeRequests.CreateAsync(req),
            ("PATCH",  ["overtime-requests", var id, "submit"])   => await overtimeRequests.SubmitAsync(req, id),
            // 注意 List Pattern 順序：estimate 必須排在 {id} catch-all 之前
            ("GET",    ["overtime-requests", "estimate"])          => await overtimeRequests.EstimateAsync(req),
            ("GET",    ["overtime-requests", "post-hoc-context"])  => await overtimeRequests.GetPostHocContextAsync(req),
            ("GET",    ["overtime-requests", var id])              => await overtimeRequests.GetByIdAsync(req, id),
            ("PUT",    ["overtime-requests", var id])              => await overtimeRequests.UpdateAsync(req, id),
            ("PATCH",  ["overtime-requests", var id])              => await overtimeRequests.UpdateAsync(req, id),
            ("DELETE", ["overtime-requests", var id])              => await overtimeRequests.DeleteAsync(req, id),

            // ── Attendances ──────────────────────────────────────────────────
            ("GET",    ["attendances"])                    => await attendances.GetAllAsync(req),
            ("GET",    ["attendances", "today"])           => await attendances.GetTodayAsync(req),
            ("POST",   ["attendances", "clock-challenge"]) => await attendances.IssueChallengeAsync(req),
            ("POST",   ["attendances", "clock-in"])       => await attendances.ClockInAsync(req),
            ("POST",   ["attendances", "clock-out"])      => await attendances.ClockOutAsync(req),
            ("POST",   ["attendances", "overtime-start"]) => await attendances.OvertimeStartAsync(req),
            ("POST",   ["attendances", "overtime-end"])   => await attendances.OvertimeEndAsync(req),
            // 具體路徑須排在 ["attendances", var id] 之前
            ("PUT",    ["attendances", "today", "project-allocations"]) => await attendances.UpdateTodayProjectAllocationsAsync(req),
            ("GET",    ["attendances", "missing-project-allocations"]) => await attendances.GetMissingProjectAllocationsAsync(req),
            ("PUT",    ["attendances", "missing-project-allocations"]) => await attendances.FillMissingProjectAllocationsAsync(req),
            ("POST",   ["attendances", "backfill"])       => await attendances.BackfillAsync(req),
            ("PATCH",  ["attendances", var id, "overtime-recognition"]) => await attendances.RecognizeOvertimeAsync(req, id),
            ("PUT",    ["attendances", var id])           => await attendances.UpdateAsync(req, id),
            ("PATCH",  ["attendances", var id])           => await attendances.UpdateAsync(req, id),

            // 四週彈性工時：個人排班排例／休
            ("GET",    ["shift-schedules"])               => await shiftSchedules.GetMonthAsync(req),
            ("PUT",    ["shift-schedules"])               => await shiftSchedules.SaveMonthAsync(req),
            ("GET",    ["shift-schedules", "adjustments"])         => await shiftSchedules.GetMyAdjustmentsAsync(req),
            ("POST",   ["shift-schedules", "adjustments", "ack"])  => await shiftSchedules.AcknowledgeAdjustmentsAsync(req),

            // 活動日（主管排定；疊加在日別之上的旗標）
            ("POST",   ["shift-schedule-reminders", "run"]) => await shiftScheduleReminders.RunAsync(req),
            ("POST",   ["shift-schedule-reminders", "auto-schedule"]) => await shiftScheduleReminders.AutoScheduleApplyAsync(req),
            ("GET",    ["shift-schedule-reminders", "clock-out-preview"]) => await shiftScheduleReminders.ClockOutPreviewAsync(req),
            ("GET",    ["shift-schedule-reminders", "auto-schedule-preview"]) => await shiftScheduleReminders.AutoSchedulePreviewAsync(req),
            ("GET",    ["activity-days"])                 => await activityDays.GetAllAsync(req),
            ("POST",   ["activity-days"])                 => await activityDays.CreateAsync(req),
            ("PUT",    ["activity-days", var adId])       => await activityDays.UpdateAsync(req, adId),
            ("DELETE", ["activity-days", var adDelId])    => await activityDays.DeleteAsync(req, adDelId),

            // ── 天然災害停班（颱風假）──────────────────────────────────────────
            // 具體路徑（fetch-logs / fetch）須排在 ["disaster-days", var id] 之前
            ("GET",    ["disaster-days"])                          => await disasterDays.GetAllAsync(req),
            ("GET",    ["disaster-days", "fetch-logs"])            => await disasterDays.GetFetchLogsAsync(req),
            ("POST",   ["disaster-days", "fetch"])                 => await disasterDays.FetchAsync(req),
            ("POST",   ["disaster-days"])                          => await disasterDays.CreateAsync(req),
            ("GET",    ["disaster-days", var dId, "affected"])     => await disasterDays.GetAffectedAsync(req, dId),
            ("POST",   ["disaster-days", var dId, "cancel"])       => await disasterDays.CancelAsync(req, dId),
            ("PATCH",  ["disaster-days", var dId])                 => await disasterDays.UpdateAsync(req, dId),
            ("GET",    ["me", "disaster-day-off"])                 => await disasterDays.GetMineAsync(req),

            // ── Insurance Brackets ────────────────────────────────────────────
            ("GET",    ["insurance-brackets"])              => await insuranceBrackets.GetAllAsync(),
            ("GET",    ["insurance-brackets", "lookup"])    => await insuranceBrackets.LookupBySalaryAsync(req),
            ("POST",   ["insurance-brackets"])              => await insuranceBrackets.CreateAsync(req),
            ("GET",    ["insurance-brackets", var id])      => await insuranceBrackets.GetByIdAsync(id),
            ("PUT",    ["insurance-brackets", var id])   => await insuranceBrackets.UpdateAsync(req, id),
            ("PATCH",  ["insurance-brackets", var id])   => await insuranceBrackets.UpdateAsync(req, id),
            ("DELETE", ["insurance-brackets", var id])   => await insuranceBrackets.DeleteAsync(id),

            // ── Payroll ──────────────────────────────────────────────────────────
            ("GET",    ["payroll"])                                   => await payroll.GetMonthlyAsync(req),
            ("POST",   ["payroll", "send-slips"])                    => await payroll.SendSlipsAsync(req),
            ("GET",    ["payroll", var id, "adjustment"])             => await payroll.GetAdjustmentAsync(req, id),
            ("PUT",    ["payroll", var id, "adjustment"])             => await payroll.UpsertAdjustmentAsync(req, id),

            // ── Reports ─────────────────────────────────────────────────────────
            ("GET",    ["reports", "overtime"])                    => await overtimeReport.GetAllAsync(req),
            ("GET",    ["reports", "compensatory"])                => await compensatoryReport.GetAllAsync(req),
            ("GET",    ["reports", "work-hours", "daily"])         => await workHoursReport.GetDailyAsync(req),
            ("GET",    ["reports", "work-hours"])                  => await workHoursReport.GetAllAsync(req),
            // due / export 兩條三段式必須排在兩段式 ["reports","payment"] 之前
            ("GET",    ["reports", "payment", "due"])              => await paymentReport.GetDueAsync(req),
            ("GET",    ["reports", "payment", "export"])           => await paymentReport.GetExportAsync(req),
            ("GET",    ["reports", "payment"])                     => await paymentReport.GetAllAsync(req),
            ("GET",    ["reports", "project-water-level"])         => await projectWaterLevel.GetAllAsync(req),
            ("GET",    ["reports", "shift-schedule"])              => await shiftScheduleReport.GetOverviewAsync(req),

            // ── Approval Tasks ─────────────────────────────────────────────────
            ("GET",    ["approval-tasks"])                                                      => await approvalTasks.GetAllAsync(req),
            ("POST",   ["approval-tasks", "batch-approve"])                                     => await approvalTasks.BatchApproveAsync(req),
            // 預支單關聯的預審單詳情：授權經母單 RequestViewAccess（權限表無 approval-tasks 碼，見 AdvanceRequestHandler.GetLinkedPreReviewAsync）；
            // 5 段路徑不與下方 3 / 4 段 pattern 衝突，仍置於其前以維持「具體優先」
            ("GET",    ["approval-tasks", "advance", var id, "pre-reviews", var preReviewId]) => await advanceRequests.GetLinkedPreReviewAsync(req, id, preReviewId),
            // applicants 必須排在 ["approval-tasks", var id] 之前，否則會被當成 id 吃掉
            ("GET",    ["approval-tasks", "applicants"])                                        => await approvalTasks.GetApplicantsAsync(req),
            ("GET",    ["approval-tasks", var appType, var id]) when ApprovalTaskHandler.ValidAppTypes.Contains(appType)
                                                                                               => await approvalTasks.GetByIdAsync(req, id, appType),
            ("GET",    ["approval-tasks", var id])                                             => await approvalTasks.GetByIdAsync(req, id),
            ("PATCH",  ["approval-tasks", var appType, var id, "review"])                      => await approvalTasks.ReviewAsync(req, appType, id),
            // 作廢（2026-12）：權限 approval-tasks:void 由 Handler 內判定（Superadmin 恆可）
            ("PATCH",  ["approval-tasks", var appType, var id, "void"])                        => await approvalTasks.VoidAsync(req, appType, id),
            ("PATCH",  ["approval-tasks", "write_off", var id, "close"])                       => await approvalTasks.CloseWriteOffAsync(req, id),
            ("PATCH",  ["approval-tasks", "travel_write_off", var id, "close"])                => await approvalTasks.CloseTravelWriteOffAsync(req, id),

            // ── Attendance Reminder（僅 Superadmin 手動觸發，排程由 TimerTrigger 自動執行）──
            ("POST",   ["admin", "attendance-reminder", "run"]) => await attendanceReminderAdmin.RunAsync(req),

            // ── Attendance Reminder Logs（僅 Superadmin 查詢推播紀錄）──
            // 注意 List Pattern 順序：stats / batches/{guid} 必須排在 {id} 之前
            ("GET",    ["admin", "attendance-reminder-logs"])                    => await attendanceReminderLogs.GetPagedAsync(req),
            ("GET",    ["admin", "attendance-reminder-logs", "stats"])           => await attendanceReminderLogs.GetStatsAsync(req),
            ("GET",    ["admin", "attendance-reminder-logs", "batches", var bid]) => await attendanceReminderLogs.GetByBatchIdAsync(req, bid),
            ("GET",    ["admin", "attendance-reminder-logs", var id])            => await attendanceReminderLogs.GetByIdAsync(req, id),

            // ── 撥款提醒：Superadmin 手動觸發 + log 查詢 ─────────────────────────
            ("POST",   ["admin", "payment-reminder", "run"])                     => await paymentReminderLogs.ManualRunAsync(req),
            ("GET",    ["admin", "payment-reminder-logs"])                       => await paymentReminderLogs.GetPagedAsync(req),

            // ── Me（當前使用者聚合資訊）────────────────────────────────────
            // 注意路由次序：具體路徑（notification-counts / user / profile / files）必須在 catch-all 之前
            ("GET",    ["me", "notification-counts"]) => await notifications.GetMyCountsAsync(req),
            // 員工自助唯讀端點（登入即可，不需任何管理權限）
            ("GET",    ["me", "user"])                                    => await users.GetMineAsync(req),
            ("GET",    ["me", "profile"])                                 => await employeeProfile.GetMineAsync(req),
            ("GET",    ["me", "files", var container, var fileName])      => await files.GetMineAsync(req, container, fileName),
            ("GET",    ["me", "payroll"])                                 => await payroll.GetMineAsync(req),
            ("GET",    ["me", "attendances"])                             => await attendances.GetMineAsync(req),
            // 自己的補休餘額：與 /leave-requests/compensatory-hours 同一支（對象恆為 JWT sub），但只需登入、免 leave-requests:read
            ("GET",    ["me", "compensatory-hours"])                      => await leaveRequests.GetCompensatoryHoursAsync(req),
            // 自己的特休（本年度天數 / 已使用）：與 /leave-requests/annual-quota 同一支（對象恆為 JWT sub），只需登入
            ("GET",    ["me", "annual-leave"])                            => await leaveRequests.GetAnnualQuotaAsync(req),

            // ── LINE 綁定 ─────────────────────────────────────────────────────
            ("GET",    ["line", "bind-url"])         => await line.GetBindUrlAsync(req),
            ("POST",   ["line", "bind"])             => await line.BindAsync(req),
            ("POST",   ["line", "unbind"])            => await line.UnbindAsync(req),
            ("GET",    ["line", "binding-status"])    => await line.GetStatusAsync(req),
            ("GET",    ["line", "quota"])             => await line.GetQuotaAsync(req),
            ("GET",    ["gemini", "usage"])           => await geminiUsage.GetUsageAsync(req),

            // ── 404 ────────────────────────────────────────────────────────────
            _ => new NotFoundObjectResult(
                     ApiResponse.Fail(
                         "Endpoint not found.",
                         $"Route '/api/{route}' with method {method} does not exist."))
        };
    }

    /// <summary>公開路由（不需 JWT）</summary>
    private static bool IsPublicRoute(string method, string[] segments) =>
        (method, segments) is
            ("GET",  ["health"]) or
            ("POST", ["auth", "login"]) or
            ("POST", ["auth", "refresh"]) or
            // 登出：Access Token 可能已過期，由 Refresh Token 本身證明身分；一律回 200
            ("POST", ["auth", "logout"]) or
            // 頭像代理：topbar 顯示頭像不帶 Authorization header
            ("GET",  ["files", "avatars", _]);

    /// <summary>
    /// 帶 <c>pwd_change_required</c> claim 的 token 唯一可用的端點：改密碼本身。
    /// refresh / logout 是公開路由、根本不會進到這個檢查，故不必列。
    /// 刻意不放行任何讀取端點 —— 前端全域 guard 會把使用者鎖在改密碼頁，那一頁不需要任何 API 資料。
    /// </summary>
    private static bool IsAllowedWhilePasswordChangeRequired(string method, string[] segments) =>
        (method, segments) is ("POST", ["auth", "change-password"]);

    /// <summary>根據 HTTP method + 路由 segments 決定所需的權限代碼</summary>
    private static string? GetRequiredPermission(string method, string[] segments) =>
        (method, segments) switch
        {
            // Files
            // avatars 為公開路由（由 IsPublicRoute 攔住），此處 null 僅為保險
            // signatures（簽名檔）2026-10 起需登入：檔名＝userId 可推導，公開等於任何人可蒐集全公司簽名；
            // 前端 PDF / 預覽改以帶 Bearer token 的 HttpClient 取 blob。登入即可（簽核者 PDF 要印所有關卡的簽名）
            ("GET", ["files", "signatures", _])         => null,
            ("GET", ["files", "avatars", _])            => null,
            // indigenous-proofs / low-income-proofs / disabled-proofs / id-cards / education-proofs / passbooks 屬 HR 敏感 PII，需 users:read 權限
            ("GET", ["files", "indigenous-proofs", _])  => PermissionCodes.UsersRead,
            ("GET", ["files", "low-income-proofs", _])  => PermissionCodes.UsersRead,
            ("GET", ["files", "disabled-proofs", _])    => PermissionCodes.UsersRead,
            ("GET", ["files", "id-cards", _])           => PermissionCodes.UsersRead,
            ("GET", ["files", "education-proofs", _])   => PermissionCodes.UsersRead,
            ("GET", ["files", "passbooks", _])          => PermissionCodes.UsersRead,
            // vendor-passbooks（存摺封面含匯款帳號）需 vendors:read；檔名為 {vendorId}{ext} 可被列舉，不可僅憑登入放行
            ("GET", ["files", "vendor-passbooks", _])   => PermissionCodes.VendorsRead,
            // vendor-id-cards 屬敏感 PII（個人工作室身分證），需 vendors:read
            ("GET", ["files", "vendor-id-cards", _])    => PermissionCodes.VendorsRead,
            // quotes（報價單）/ request-attachments（整單附件）為一般業務檔案（任何登入者皆可讀，與 vendor-passbooks 同層）
            ("GET", ["files", "quotes", ..])            => null,
            ("GET", ["files", "request-attachments", ..]) => null,
            // 明細憑證四個容器：一般業務檔案（原本即以 blob 原始網址直接顯示），登入即可
            ("GET", ["files", "invoices" or "advance-files" or "write-off-invoices" or "travel-write-off-invoices", ..]) => null,

            // Users（lookup 不需權限，登入即可）
            ("GET",    ["users", "lookup"])               => null,
            // 人事資料卡：GET 需 users:read，PUT 需 users:write
            ("GET",    ["users", _, "profile"])           => PermissionCodes.UsersRead,
            ("PUT",    ["users", _, "profile"])           => PermissionCodes.UsersWrite,
            ("GET",    ["users", ..])                    => PermissionCodes.UsersRead,
            ("POST",   ["users"])                        => PermissionCodes.UsersWrite,
            ("POST",   ["users", _, "send-credentials"]) => PermissionCodes.UsersWrite,
            ("PUT" or "PATCH", ["users", _])             => PermissionCodes.UsersWrite,
            ("DELETE", ["users", _])                     => PermissionCodes.UsersDelete,

            // Roles
            ("GET",    ["roles", ..])                    => PermissionCodes.RolesRead,
            ("POST",   ["roles"])                        => PermissionCodes.RolesWrite,
            ("PUT" or "PATCH", ["roles", _])             => PermissionCodes.RolesWrite,
            ("DELETE", ["roles", _])                     => PermissionCodes.RolesDelete,

            // Permissions — 寫入類與單筆讀取為 Superadmin-only，由 IsSuperAdminRoute 擋。
            // ⚠️ GET ["permissions"]（列表）刻意開放給任何登入者：角色編輯頁（roles:write）要靠它建
            //    權限勾選清單（Admin role-form.ts），鎖起來會讓有 roles:write 的管理員無法編輯角色。
            //    非 Superadmin 看不到「權限管理」模組是由前端 role-form 過濾，不在此處擋。
            ("GET",    ["permissions"])                  => null,

            // Settings
            // 輕量讀取端點：任何登入者，免 settings:read（見 SettingsHandler.GetWorkModeAsync）
            ("GET",    ["work-mode"])                    => null,
            ("GET",    ["settings"])                     => PermissionCodes.SettingsRead,
            ("PATCH",  ["settings"])                     => PermissionCodes.SettingsWrite,

            // Departments
            // lookup 不需權限，登入即可（輕量讀取端點模式，見 backend-design.md §13）
            ("GET",    ["departments", "lookup"])        => null,
            ("GET",    ["departments", ..])              => PermissionCodes.DepartmentsRead,
            ("POST",   ["departments"])                  => PermissionCodes.DepartmentsWrite,
            ("PUT" or "PATCH", ["departments", _])       => PermissionCodes.DepartmentsWrite,
            ("DELETE", ["departments", _])               => PermissionCodes.DepartmentsDelete,

            // Job Titles（lookup 不需權限，登入即可）
            ("GET",    ["job-titles", "lookup"])          => null,
            ("GET",    ["job-titles", ..])               => PermissionCodes.JobTitlesRead,
            ("POST",   ["job-titles"])                   => PermissionCodes.JobTitlesWrite,
            ("PUT" or "PATCH", ["job-titles", _])        => PermissionCodes.JobTitlesWrite,
            ("DELETE", ["job-titles", _])                => PermissionCodes.JobTitlesDelete,

            // Vendors（lookup 與 POST 不需權限：任何登入者皆可使用 quick-add）
            ("GET",    ["vendors", "lookup"])             => null,
            ("GET",    ["vendors", "lookup-by-tax-id"])   => null,
            ("POST",   ["vendors"])                       => null,
            ("GET",    ["vendors", ..])                   => PermissionCodes.VendorsRead,
            ("PUT" or "PATCH", ["vendors", _])            => PermissionCodes.VendorsWrite,
            ("DELETE", ["vendors", _])                    => PermissionCodes.VendorsDelete,

            // Approval Items + Steps
            // active：輕量級查詢，免權限（供申請表單判斷指定審核步驟用，不含敏感設定）
            ("GET",    ["approval-items", "active"])     => null,
            ("GET",    ["approval-items", ..])           => PermissionCodes.ApprovalsRead,
            ("POST",   ["approval-items"])               => PermissionCodes.ApprovalsWrite,
            ("POST",   ["approval-items", _, "steps"])   => PermissionCodes.ApprovalsWrite,
            ("PUT" or "PATCH", ["approval-items", _])    => PermissionCodes.ApprovalsWrite,
            ("PUT" or "PATCH", ["approval-items", _, "steps", _]) => PermissionCodes.ApprovalsWrite,
            ("DELETE", ["approval-items", _])            => PermissionCodes.ApprovalsDelete,
            ("DELETE", ["approval-items", _, "steps", _]) => PermissionCodes.ApprovalsDelete,

            // Projects
            ("GET",    ["projects", "active"])            => null,
            ("GET",    ["projects", ..])                 => PermissionCodes.ProjectsRead,
            ("POST",   ["projects"])                     => PermissionCodes.ProjectsWrite,
            ("PUT" or "PATCH", ["projects", _])          => PermissionCodes.ProjectsWrite,
            ("DELETE", ["projects", _])                  => PermissionCodes.ProjectsDelete,

            // Invoice OCR（登入即可使用，不需特殊權限）
            ("POST",   ["invoice-ocr"])                              => null,

            // Quote OCR（登入即可使用，不需特殊權限）
            ("POST",   ["quote-ocr"])                                => null,

            // Pre-Review Requests（預審申請）
            ("GET",    ["pre-review-requests", ..])          => PermissionCodes.PreReviewRequestsRead,
            ("POST",   ["pre-review-requests"])              => PermissionCodes.PreReviewRequestsWrite,
            ("PUT",    ["pre-review-requests", _])           => PermissionCodes.PreReviewRequestsWrite,
            ("PATCH",  ["pre-review-requests", _, "submit"]) => PermissionCodes.PreReviewRequestsWrite,
            ("PATCH",  ["pre-review-requests", _])           => PermissionCodes.PreReviewRequestsWrite,
            ("DELETE", ["pre-review-requests", _])           => PermissionCodes.PreReviewRequestsDelete,

            // Payment Requests
            ("GET",    ["payment-requests", ..])         => PermissionCodes.PaymentRequestsRead,
            ("POST",   ["payment-requests"])             => PermissionCodes.PaymentRequestsWrite,
            ("PUT",    ["payment-requests", _])          => PermissionCodes.PaymentRequestsWrite,
            ("PATCH",  ["payment-requests", _, "submit"])       => PermissionCodes.PaymentRequestsWrite,
            ("PATCH",  ["payment-requests", _, "installments"]) => PermissionCodes.PaymentRequestsWrite,
            ("PATCH",  ["payment-requests", _])                 => PermissionCodes.PaymentRequestsWrite,
            ("DELETE", ["payment-requests", _])          => PermissionCodes.PaymentRequestsDelete,

            // Advance Requests
            ("GET",    ["advance-requests", ..])         => PermissionCodes.AdvanceRequestsRead,
            ("POST",   ["advance-requests"])             => PermissionCodes.AdvanceRequestsWrite,
            ("PUT",    ["advance-requests", _])          => PermissionCodes.AdvanceRequestsWrite,
            ("PATCH",  ["advance-requests", _, "submit"])       => PermissionCodes.AdvanceRequestsWrite,
            ("PATCH",  ["advance-requests", _, "installments"]) => PermissionCodes.AdvanceRequestsWrite,
            // 追加預支批次：新增 / 編輯 / 放棄皆屬「修改自己的申請單」，一律 Write（DELETE 不用 Delete 權限）
            ("POST",   ["advance-requests", _, "supplements"])     => PermissionCodes.AdvanceRequestsWrite,
            ("PATCH",  ["advance-requests", _, "supplements", _])  => PermissionCodes.AdvanceRequestsWrite,
            ("DELETE", ["advance-requests", _, "supplements", _])  => PermissionCodes.AdvanceRequestsWrite,
            ("PATCH",  ["advance-requests", _])                 => PermissionCodes.AdvanceRequestsWrite,
            ("DELETE", ["advance-requests", _])          => PermissionCodes.AdvanceRequestsDelete,

            // Write-Off Requests
            ("GET",    ["write-off-requests", ..])              => PermissionCodes.WriteOffRequestsRead,
            ("POST",   ["write-off-requests"])                  => PermissionCodes.WriteOffRequestsWrite,
            ("PUT",    ["write-off-requests", _])               => PermissionCodes.WriteOffRequestsWrite,
            ("PATCH",  ["write-off-requests", _, "submit"])     => PermissionCodes.WriteOffRequestsWrite,
            ("PATCH",  ["write-off-requests", _, "installments"])   => PermissionCodes.WriteOffRequestsWrite,
            ("PATCH",  ["write-off-requests", _, "check-payments"]) => PermissionCodes.WriteOffRequestsWrite,
            ("PATCH",  ["write-off-requests", _])               => PermissionCodes.WriteOffRequestsWrite,
            ("DELETE", ["write-off-requests", _])               => PermissionCodes.WriteOffRequestsDelete,

            // Travel Payment Requests
            ("GET",    ["travel-payment-requests", ..])               => PermissionCodes.TravelPaymentRequestsRead,
            ("POST",   ["travel-payment-requests"])                   => PermissionCodes.TravelPaymentRequestsWrite,
            ("PUT",    ["travel-payment-requests", _])                => PermissionCodes.TravelPaymentRequestsWrite,
            ("PATCH",  ["travel-payment-requests", _, "submit"])      => PermissionCodes.TravelPaymentRequestsWrite,
            ("PATCH",  ["travel-payment-requests", _, "installments"]) => PermissionCodes.TravelPaymentRequestsWrite,
            ("PATCH",  ["travel-payment-requests", _])                => PermissionCodes.TravelPaymentRequestsWrite,
            ("DELETE", ["travel-payment-requests", _])                => PermissionCodes.TravelPaymentRequestsDelete,

            // Travel Write-Off Requests
            ("GET",    ["travel-write-off-requests", ..])            => PermissionCodes.TravelWriteOffRequestsRead,
            ("POST",   ["travel-write-off-requests"])                => PermissionCodes.TravelWriteOffRequestsWrite,
            ("PUT",    ["travel-write-off-requests", _])             => PermissionCodes.TravelWriteOffRequestsWrite,
            ("PATCH",  ["travel-write-off-requests", _, "submit"])   => PermissionCodes.TravelWriteOffRequestsWrite,
            ("PATCH",  ["travel-write-off-requests", _])             => PermissionCodes.TravelWriteOffRequestsWrite,
            ("DELETE", ["travel-write-off-requests", _])             => PermissionCodes.TravelWriteOffRequestsDelete,

            // Holiday Travel Requests
            ("GET",    ["holiday-travel-requests", ..])            => PermissionCodes.HolidayTravelRequestsRead,
            ("POST",   ["holiday-travel-requests"])                => PermissionCodes.HolidayTravelRequestsWrite,
            ("PUT",    ["holiday-travel-requests", _])             => PermissionCodes.HolidayTravelRequestsWrite,
            ("PATCH",  ["holiday-travel-requests", _, "submit"])   => PermissionCodes.HolidayTravelRequestsWrite,
            ("PATCH",  ["holiday-travel-requests", _, "installments"]) => PermissionCodes.HolidayTravelRequestsWrite,
            ("PATCH",  ["holiday-travel-requests", _])             => PermissionCodes.HolidayTravelRequestsWrite,
            ("DELETE", ["holiday-travel-requests", _])             => PermissionCodes.HolidayTravelRequestsDelete,

            // Calendar Days
            ("GET",    ["calendar-days", ..])                      => PermissionCodes.CalendarDaysRead,
            ("POST",   ["calendar-days", "import"])                => PermissionCodes.CalendarDaysWrite,
            ("POST",   ["calendar-days", "double-pay"])            => PermissionCodes.CalendarDaysWrite,
            ("PUT",    ["calendar-days", "double-pay", _])         => PermissionCodes.CalendarDaysWrite,
            ("DELETE", ["calendar-days", "double-pay", _])         => PermissionCodes.CalendarDaysDelete,
            ("POST",   ["calendar-days"])                          => PermissionCodes.CalendarDaysWrite,
            ("PUT",    ["calendar-days", _])                       => PermissionCodes.CalendarDaysWrite,
            ("PATCH",  ["calendar-days", _])                       => PermissionCodes.CalendarDaysWrite,
            ("DELETE", ["calendar-days", _])                       => PermissionCodes.CalendarDaysDelete,

            // Leave Requests
            ("GET",    ["leave-requests", ..])           => PermissionCodes.LeaveRequestsRead,
            ("POST",   ["leave-requests"])               => PermissionCodes.LeaveRequestsWrite,
            ("PUT",    ["leave-requests", _])            => PermissionCodes.LeaveRequestsWrite,
            ("PATCH",  ["leave-requests", _, "submit"])  => PermissionCodes.LeaveRequestsWrite,
            ("PATCH",  ["leave-requests", _])            => PermissionCodes.LeaveRequestsWrite,
            ("DELETE", ["leave-requests", _])            => PermissionCodes.LeaveRequestsDelete,
            // 銷假是請假的一部分，沿用同一組權限碼（不新增權限，既有角色免重設）
            // 注意：GET ["leave-requests", ..] 已涵蓋 revocable-dates；POST 子資源不在 ["leave-requests"] 單段內，須另列
            ("POST",   ["leave-requests", _, "revocations"]) => PermissionCodes.LeaveRequestsWrite,
            // 改班申請沿用排班權限碼（比照銷假沿用 leave-requests:*）——
            // 不新增權限碼，既有角色不必重新指派、也不必再上一支 migration
            ("GET",    ["shift-changes", ..])            => PermissionCodes.ShiftScheduleRead,
            ("POST",   ["shift-changes", ..])            => PermissionCodes.ShiftScheduleWrite,
            ("PUT",    ["shift-changes", ..])            => PermissionCodes.ShiftScheduleWrite,
            ("PATCH",  ["shift-changes", ..])            => PermissionCodes.ShiftScheduleWrite,
            ("DELETE", ["shift-changes", _])             => PermissionCodes.ShiftScheduleWrite,
            ("GET",    ["leave-revocations", ..])        => PermissionCodes.LeaveRequestsRead,
            ("POST",   ["leave-revocations", ..])        => PermissionCodes.LeaveRequestsWrite,
            ("PUT",    ["leave-revocations", ..])        => PermissionCodes.LeaveRequestsWrite,
            ("PATCH",  ["leave-revocations", ..])        => PermissionCodes.LeaveRequestsWrite,
            ("DELETE", ["leave-revocations", _])         => PermissionCodes.LeaveRequestsDelete,

            // Travel Requests
            ("GET",    ["travel-requests", ..])          => PermissionCodes.TravelRequestsRead,
            ("POST",   ["travel-requests"])              => PermissionCodes.TravelRequestsWrite,
            ("PUT",    ["travel-requests", _])           => PermissionCodes.TravelRequestsWrite,
            ("PATCH",  ["travel-requests", _, "submit"]) => PermissionCodes.TravelRequestsWrite,
            ("PATCH",  ["travel-requests", _, "installments"]) => PermissionCodes.TravelRequestsWrite,
            ("PATCH",  ["travel-requests", _])           => PermissionCodes.TravelRequestsWrite,
            ("DELETE", ["travel-requests", _])           => PermissionCodes.TravelRequestsDelete,

            // Overtime Requests
            ("GET",    ["overtime-requests", ..])        => PermissionCodes.OvertimeRequestsRead,
            ("POST",   ["overtime-requests"])             => PermissionCodes.OvertimeRequestsWrite,
            ("PUT",    ["overtime-requests", _])          => PermissionCodes.OvertimeRequestsWrite,
            ("PATCH",  ["overtime-requests", _, "submit"]) => PermissionCodes.OvertimeRequestsWrite,
            ("PATCH",  ["overtime-requests", _])          => PermissionCodes.OvertimeRequestsWrite,
            ("DELETE", ["overtime-requests", _])          => PermissionCodes.OvertimeRequestsDelete,

            // Attendances — 2026-08 起納入權限管理（原本一律 null＝登入即可）。
            // 兩組權限刻意分離：attendances:* 是「員工對自己」、reports-attendance:* 是「管理者對別人」。
            ("GET",    ["attendances", "today"])          => PermissionCodes.AttendancesRead,
            // 員工看自己的出缺勤（對象取 JWT sub，無法查別人）：能進打卡頁者即可，不需 reports-attendance:read
            ("GET",    ["me", "attendances"])             => PermissionCodes.AttendancesRead,
            ("POST",   ["attendances", "clock-challenge"]) => PermissionCodes.AttendancesWrite,
            ("POST",   ["attendances", "clock-in"])       => PermissionCodes.AttendancesWrite,
            ("POST",   ["attendances", "clock-out"])      => PermissionCodes.AttendancesWrite,
            ("POST",   ["attendances", "overtime-start"]) => PermissionCodes.AttendancesWrite,
            ("POST",   ["attendances", "overtime-end"])   => PermissionCodes.AttendancesWrite,
            // 管理端出缺勤報表：列表沿用既有 reports-attendance:read，人工修改需 reports-attendance:write
            ("GET",    ["attendances"])                   => PermissionCodes.ReportsAttendanceRead,
            ("PUT",    ["attendances", "today", "project-allocations"]) => PermissionCodes.AttendancesWrite,
            // 系統補下班卡日的佔比補填：員工對自己（Handler 內限本人紀錄）
            ("GET",    ["attendances", "missing-project-allocations"]) => PermissionCodes.AttendancesRead,
            ("PUT",    ["attendances", "missing-project-allocations"]) => PermissionCodes.AttendancesWrite,
            ("PUT" or "PATCH", ["attendances", _])        => PermissionCodes.ReportsAttendanceWrite,
            // 加班超時認定：與出缺勤修改同一權限（Handler 內另套不可處理自己 / 職級 / 部門 scope）
            ("PATCH",  ["attendances", _, "overtime-recognition"]) => PermissionCodes.ReportsAttendanceWrite,
            // 缺勤補登：管理者替別人建立打卡紀錄，與出缺勤修改同一權限（須排在下方 POST 萬用規則之前）
            ("POST",   ["attendances", "backfill"])       => PermissionCodes.ReportsAttendanceWrite,
            // 未列舉的 attendances 子路由一律套較嚴的預設（新增端點時務必回來明確對應）
            ("GET",    ["attendances", ..])               => PermissionCodes.ReportsAttendanceRead,
            ("POST",   ["attendances", ..])               => PermissionCodes.AttendancesWrite,

            // 四週彈性工時：個人排班。看別人的班表另在 Handler 內以 view-all / 部門 scope 把關
            ("GET",    ["shift-schedules"])               => PermissionCodes.ShiftScheduleRead,
            ("PUT",    ["shift-schedules"])               => PermissionCodes.ShiftScheduleWrite,
            ("GET",    ["shift-schedules", ..])           => PermissionCodes.ShiftScheduleRead,
            // 活動日覆蓋班表的通知「我知道了」：只動本人的已讀戳記，與讀取同級
            ("POST",   ["shift-schedules", "adjustments", "ack"]) => PermissionCodes.ShiftScheduleRead,

            // 活動日：讀給全員（排班月曆要顯示），寫限持有 activity-days:write 者，
            // 可排定的部門範圍另在 Handler 內以 ProjectAccessScope 把關
            // Superadmin 手動觸發（Handler 內另驗 is_superadmin）
            ("POST",   ["shift-schedule-reminders", ..])  => null,
            ("GET",    ["shift-schedule-reminders", ..])   => null,
            ("GET",    ["activity-days", ..])             => PermissionCodes.ActivityDaysRead,
            ("POST" or "PUT" or "DELETE", ["activity-days", ..]) => PermissionCodes.ActivityDaysWrite,

            // 天然災害停班（颱風假）：手動抓取為 Superadmin-only（IsSuperAdminRoute），
            // 輕量端點 /me/disaster-day-off 登入即可（打卡頁提示用，員工不需 disaster-days:read）
            ("POST",   ["disaster-days", "fetch"])          => null,
            ("GET",    ["me", "disaster-day-off"])          => null,
            ("GET",    ["disaster-days", ..])               => PermissionCodes.DisasterDaysRead,
            ("POST" or "PATCH", ["disaster-days", ..])      => PermissionCodes.DisasterDaysWrite,

            // Insurance Brackets
            ("GET",    ["insurance-brackets", ..])              => PermissionCodes.InsuranceBracketsRead,
            ("POST",   ["insurance-brackets"])                  => PermissionCodes.InsuranceBracketsWrite,
            ("PUT" or "PATCH", ["insurance-brackets", _])       => PermissionCodes.InsuranceBracketsWrite,
            ("DELETE", ["insurance-brackets", _])               => PermissionCodes.InsuranceBracketsDelete,

            // Payroll
            ("GET",    ["payroll"])                           => PermissionCodes.PayrollRead,
            ("POST",   ["payroll", "send-slips"])             => PermissionCodes.PayrollWrite,
            ("GET",    ["payroll", _, "adjustment"])          => PermissionCodes.PayrollRead,
            ("PUT",    ["payroll", _, "adjustment"])          => PermissionCodes.PayrollWrite,

            // Reports
            ("GET",    ["reports", "overtime"])                    => PermissionCodes.ReportsOvertimeRead,
            // 加班補休時數總表：沿用加班紀錄的權限碼（金額欄另由 Handler 依 reports-overtime:amount 抹除）
            ("GET",    ["reports", "compensatory"])                => PermissionCodes.ReportsOvertimeRead,
            ("GET",    ["reports", "work-hours", "daily"])         => PermissionCodes.ReportsWorkHoursRead,
            ("GET",    ["reports", "work-hours"])                  => PermissionCodes.ReportsWorkHoursRead,
            ("GET",    ["reports", "payment", "due"])              => PermissionCodes.ReportsPaymentRead,
            ("GET",    ["reports", "payment", "export"])           => PermissionCodes.ReportsPaymentRead,
            ("GET",    ["reports", "payment"])                     => PermissionCodes.ReportsPaymentRead,
            ("GET",    ["reports", "project-water-level"])         => PermissionCodes.ReportsProjectWaterLevelRead,
            ("GET",    ["reports", "shift-schedule"])              => PermissionCodes.ReportsShiftScheduleRead,

            // Approval Tasks — 指定審核者不需要全域審核權限，改由 Handler 內部依步驟類型判斷
            // GET: 任何已登入使用者可查詢（SQL 已依職稱/指定審核過濾）
            // PATCH review: ReviewAsync 內部對非 UseApplicantDesignated 步驟仍要求 ApprovalTasksWrite

            // LINE — bind / unbind / binding-status 為個人帳號操作，登入即可；quota 屬機敏營運資訊，需 line-quota:read
            ("GET",    ["line", "quota"])                => PermissionCodes.LineQuotaRead,
            // Gemini 使用量與 LINE 推播用量同一張卡片區、同一批人看（打卡頁）
            ("GET",    ["gemini", "usage"])              => PermissionCodes.LineQuotaRead,

            _ => null
        };

    /// <summary>判斷是否為 Superadmin-only 路由</summary>
    private static bool IsSuperAdminRoute(string method, string[] segments) =>
        (method, segments) is
            // 權限主檔異動 + 單筆讀取（權限編輯頁專用）。
            // ⚠️ GET ["permissions"]（列表）刻意不納入 —— 角色編輯頁需要全清單建 checkbox，
            //    詳見 GetRequiredPermission 的 Permissions 段落註解。
            ("POST",   ["permissions"]) or
            ("PUT",    ["permissions", _]) or
            ("PATCH",  ["permissions", _]) or
            ("DELETE", ["permissions", _]) or
            ("GET",    ["permissions", _]) or
            ("POST", ["admin", "attendance-reminder", "run"]) or
            ("GET",  ["admin", "attendance-reminder-logs", ..]) or
            ("POST", ["disaster-days", "fetch"]) or
            ("POST", ["admin", "payment-reminder", "run"]) or
            ("GET",  ["admin", "payment-reminder-logs", ..]);

    /// <summary>
    /// 撥款日 / 退款日 / 結案 等只允許財務體系部門（AC/FIN/Jabez HQ/CEO）或 Superadmin 操作的路由清單。
    /// Handler 內部仍保留同樣的檢查作為縱深防禦。
    /// </summary>
    private static bool IsFinanceOrSuperAdminRoute(string method, string[] segments) =>
        (method, segments) is
            ("PATCH", ["payment-requests",         _, "installments"]) or
            ("PATCH", ["advance-requests",         _, "installments"]) or
            ("PATCH", ["travel-requests",          _, "installments"]) or
            ("PATCH", ["travel-payment-requests",  _, "installments"]) or
            ("PATCH", ["holiday-travel-requests",  _, "installments"]) or
            ("PATCH", ["write-off-requests",       _, "installments"]) or
            ("PATCH", ["write-off-requests",       _, "check-payments"]);

    /// <summary>檢查是否為 Superadmin，否則拋出 403</summary>
    private static void RequireSuperAdmin(ClaimsPrincipal principal)
    {
        if (principal.FindFirst("is_superadmin")?.Value != "true")
            throw AppException.Forbidden("此功能僅限 Superadmin 使用。");
    }

    /// <summary>檢查是否為財務體系部門（AC/FIN/Jabez HQ/CEO）或 Superadmin，否則拋出 403</summary>
    private static void RequireFinanceOrSuperAdmin(ClaimsPrincipal principal)
    {
        if (principal.FindFirst("is_superadmin")?.Value == "true") return;

        var deptCode = principal.FindFirst("department_code")?.Value;
        if (!string.IsNullOrEmpty(deptCode) && DepartmentCodes.FinancialAndAbove.Contains(deptCode))
            return;

        throw AppException.Forbidden("此操作僅限財務體系部門（會計部 / 行政財務部 / 雅比斯總公司管理部 / 總監室）或 Superadmin 使用。");
    }

    /// <summary>檢查 JWT claims 是否包含指定權限。Superadmin 自動通過。</summary>
    private static void RequirePermission(ClaimsPrincipal principal, string permissionCode)
    {
        // Superadmin 擁有所有權限
        if (principal.FindFirst("is_superadmin")?.Value == "true")
            return;

        var permissions = principal.FindAll("permissions").Select(c => c.Value);
        if (!permissions.Contains(permissionCode))
            throw AppException.Forbidden($"缺少所需權限：{permissionCode}");
    }
}
