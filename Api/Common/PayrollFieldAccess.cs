using System.Security.Claims;
using Jabez.Api.Models.Dtos;

namespace Jabez.Api.Common;

/// <summary>
/// 員工管理的「薪資欄位級權限」單一真相。
///
/// 進得了員工管理（users:read）不等於看得到薪資：底薪 / 2 種加給 / 勞健保覆寫 / 勞退自提率，
/// 以及人事資料卡的薪資調整歷史，另需 users:salary-read（2026-10 起獨立權限碼，不再借用「人事薪資」模組的 payroll:read）。
/// 規範見 docs/backend-design.md「欄位級權限（Handler 內判定的例外）」。
///
/// ⚠ 日後在 User 新增任何薪資欄位，必須同時加進 <see cref="Mask"/>，
/// 並同步前端 user-form.ts 的 SALARY_CONTROLS（漏改＝外洩）。
/// </summary>
public static class PayrollFieldAccess
{
    /// <summary>是否可看薪資欄位：Superadmin 全通過，否則需持有 users:salary-read。</summary>
    public static bool CanSeeSalary(ClaimsPrincipal user)
    {
        if (string.Equals(user.FindFirst("is_superadmin")?.Value, "true", StringComparison.OrdinalIgnoreCase))
            return true;
        return user.FindAll("permissions").Any(c => c.Value == PermissionCodes.UsersSalaryRead);
    }

    /// <summary>
    /// 是否可修改「自己的」薪資（Tab1 薪資欄 / Tab2 薪資調整歷史）：Superadmin 全通過，
    /// 否則須同時持 users:salary-read 與例外碼 users:salary-self-write。
    /// 預設不可 —— 否則持 users:write 者可替自己調薪（2026-10 安全修補第二輪）；例外碼只開給需自行輸入本人薪資的 HR。
    /// 僅在「操作對象＝自己」時才需要判斷；改別人的薪資只看 <see cref="CanSeeSalary"/>。
    /// </summary>
    public static bool CanEditOwnSalary(ClaimsPrincipal user)
    {
        if (string.Equals(user.FindFirst("is_superadmin")?.Value, "true", StringComparison.OrdinalIgnoreCase))
            return true;
        return CanSeeSalary(user)
            && user.FindAll("permissions").Any(c => c.Value == PermissionCodes.UsersSalarySelfWrite);
    }

    /// <summary>
    /// 抹除 UserDto 的 8 個薪資欄位（回 null 而非 403，前端據此隱藏即可）。
    /// SendPaySlip（布林旗標）與 CompensatoryOpeningHours（時數）不含金額，刻意保留。
    /// </summary>
    public static UserDto Mask(UserDto u) => u with
    {
        BaseSalary                      = null,
        MealAllowance                   = null,
        OvertimePay                     = null,
        OtherAllowance                  = null,
        AdjustmentDifference            = null,
        // 勞健保覆寫金額與勞退自提率能反推投保級距 / 底薪區間，一併抹除
        HealthInsuranceOverride         = null,
        LaborInsuranceOverride          = null,
        LaborPensionSelfContributionRate = null,
    };

    /// <summary>無薪資權限時清除人事資料卡的薪資調整歷史（含 TotalAmount，整張表為薪資原料）。</summary>
    public static EmployeeProfileDetailDto Mask(EmployeeProfileDetailDto p) => p with
    {
        SalaryAdjustmentRecords = [],
    };
}
