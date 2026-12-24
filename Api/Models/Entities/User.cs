using Jabez.Api.Common;

namespace Jabez.Api.Models.Entities;

public class User
{
    public Guid     Id           { get; set; }
    public string   Name         { get; set; } = string.Empty;
    public string   Email        { get; set; } = string.Empty;
    public string   PasswordHash { get; set; } = string.Empty;
    public string?  Avatar              { get; set; }
    public decimal  AvatarPositionX     { get; set; } = 50m;   // 頭像 X 位置（0-100%），預設 50 = 置中
    public decimal  AvatarPositionY     { get; set; } = 50m;   // 頭像 Y 位置（0-100%），預設 50 = 置中
    public decimal  AvatarScale         { get; set; } = 1m;    // 頭像縮放倍率（1.0-3.0），預設 1.0 = 無縮放
    public string?  SignatureUrl        { get; set; }
    public string?  IndigenousProofUrl  { get; set; }   // 原住民身份證明文件（圖或 PDF）
    public string    Status       { get; set; } = "active"; // "active" | "inactive"
    public DateTime  CreatedAt    { get; set; } = Clock.Now;
    public DateTime  UpdatedAt    { get; set; } = Clock.Now;

    // Employee fields
    public int?      DepartmentId { get; set; }
    public int?      JobTitleId   { get; set; }
    public DateTime? HireDate     { get; set; }
    public DateTime? ResignDate   { get; set; }
    public decimal?  BaseSalary      { get; set; }
    public decimal?  MealAllowance   { get; set; }   // 伙食費
    public decimal?  OvertimePay     { get; set; }   // 加班費

    // 加給（與 BaseSalary / MealAllowance 同：來自最新生效 SalaryAdjustmentRecord 自動同步，也可在基本資料手動編輯）
    // 2026-08 移除職務加給 / 主管加給 / 外派加給，僅保留以下兩項。
    // DB 欄位（Users.PositionAllowance / DutyAllowance / OverseasAllowance）刻意保留作歷史封存，未產 DROP migration。
    public decimal?  OtherAllowance       { get; set; }   // 其他加給
    public decimal?  AdjustmentDifference { get; set; }   // 代扣代付款（識別字沿用 AdjustmentDifference，未改欄位名）
    public bool      SendPaySlip     { get; set; }   // 是否寄送薪資表
    // 薪資明細（畫面 / PDF / 薪資信）是否列出「加班費(免稅)」這一行。
    // **只控制顯示**：OvertimePay 不論勾選與否都照常計入實領（2026-11-05 業務決議）
    public bool      ShowOvertimePay { get; set; } = true;

    // 期初補休時數：系統上線前（115/1~6/30）以紙本累計、匯入系統的補休時數；
    // 設定於 116/6/30 前未休完即歸零（到期日為固定常數，見 Common/CompensatoryBalance.OpeningExpiry）
    public decimal   CompensatoryOpeningHours { get; set; } = 0m;

    // 排班制員工（賣店 / 營業所）：六日與國定假日照常營業，對其而言皆為工作日。
    // true 時 WorkCalendarHelper / LeaveDayExpander 一律不扣假日（不查行事曆），
    // 使其能正常請六日的假；連帶影響打卡「休假日免下班卡」與週末打卡提醒。
    public bool      IsShiftWorker { get; set; } = false;

    // 無中華民國投票權（如外籍人士，2026-12）：任何加倍工資日（選舉 / 公投投票日）一律不加發。
    // 外籍身分不會因選舉而異，故標在人身上、設定一次，而非每個加倍工資日各設除外名單。
    public bool      HasNoVotingRight { get; set; } = false;

    // 自訂上下班時段（賣店等，"HH:mm"；兩者皆 null ＝ 公司預設時段）。
    // **僅四週彈性工時切換後生效**：決定上下班 LINE 提醒時點、上班打卡開放 / 準時界線、
    // 應下班時間與正常下班帶，推導規則單一真相為 ClockProfile（Common/ClockRules.cs）。
    public string?   CustomWorkStartTime { get; set; }
    public string?   CustomWorkEndTime   { get; set; }

    /// <summary>
    /// 個人工作地縣市代碼（<see cref="Common.TaiwanCounties"/>），覆寫所屬部門的 Department.County。
    /// null ＝ 沿用部門（含祖先部門）設定。天然災害停班（颱風假）依此套用。
    /// </summary>
    public string?   WorkCounty      { get; set; }

    public Guid?     AgentUserId     { get; set; }
    public DateTime? Birthday        { get; set; }
    public bool      IsIndigenous    { get; set; }   // 是否為原住民（影響歲時祭儀假申請）

    // 低收入 / 身心障礙身份（與原住民相同的條件式上傳模式）
    public bool   IsLowIncome         { get; set; } = false;
    public string? LowIncomeProofUrl  { get; set; }   // 低收入戶證明文件（圖或 PDF）
    public bool   IsDisabled          { get; set; } = false;
    public string? DisabledProofUrl   { get; set; }   // 身心障礙手冊 / 證明（圖或 PDF）

    // 健保 / 勞保金額手動覆寫（null = 走 lookup 級距表）
    public decimal? HealthInsuranceOverride { get; set; }
    public decimal? LaborInsuranceOverride  { get; set; }

    // 勞退自提率（%，員工自願提撥；null = 0%，非覆寫、無 lookup，直接乘底薪算扣款）
    public decimal? LaborPensionSelfContributionRate { get; set; }

    // 超管旗標：不受角色/權限異動影響，永遠擁有全系統存取權
    public bool IsSuperAdmin { get; set; } = false;

    // 安全戳記：寫進 access token 的 sstamp claim，AppRouter 每個請求比對 DB 現值。
    // 停用 / 改密碼 / 換角色 / 改部門 / 改職稱時由 RefreshTokenRevoker 換新，使舊 access token 立即失效。
    // 刻意不給 NewGuid 初始值：HasData 種子資料會因此每次建模都產生不同值（migration 噪音）。
    public Guid SecurityStamp { get; set; }

    // 首次登入須修改密碼
    public bool MustChangePassword { get; set; } = false;

    // LINE 綁定
    public string?   LineUserId  { get; set; }   // LINE platform userId (U 開頭 33 字元)
    public DateTime? LineLinkedAt { get; set; }   // 綁定時間

    /// <summary>
    /// 管理者於人員管理點「寄出帳號通知」的時間（<c>POST /users/{id}/send-credentials</c>）。
    ///
    /// 用途：四週彈性工時「當月到職者的排班寬限期」起算點 —— 自此起 3 個**工作天**可自由排定當月班表
    /// （工作天以公司行事曆 CalendarDay 判定、排除國定假日與六日，故日曆跨度可能超過 3 天）。
    ///
    /// ⚠ 既有欄位一個都不能挪用：<c>UpdatedAt</c> 任何編輯都會動、
    /// <c>MustChangePassword</c> 是布林且首次登入即被清掉、<c>HireDate</c> 是到職日不是通知寄出日。
    /// </summary>
    public DateTime? CredentialsSentAt { get; set; }

    // Navigation
    public ICollection<UserRole>     UserRoles     { get; set; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
    public Department?               Department    { get; set; }
    public JobTitle?                 JobTitle      { get; set; }
    public User?                     Agent         { get; set; }
}
