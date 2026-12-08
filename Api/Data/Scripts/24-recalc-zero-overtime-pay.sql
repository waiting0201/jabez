/*
================================================================================
 重算「已核准、加班費為 0」的加班單金額快照（以現行全薪計算；首例：郭美秀 2026-09-26 / 09-27）
================================================================================

 背景
 ----
 加班費金額是**核准當下寫入的快照**（OvertimeCompensationService.ApplyAsync），之後不會自動重算。
 2026-12 前時薪＝底薪 ÷ 240，核准當下員工未設定底薪者，快照寫成 0（刻意寫 0 而非 NULL，
 以區分「算過但是 0」與「沒算過」）。2026-12 改為時薪＝全薪 ÷ 240（全薪＝底薪＋伙食費＋加班費(免稅)，
 Common/FullSalary.cs），但已核准的快照不追溯；而舊單（SettledHours 為 NULL）結算入口
 OvertimeSettlementService.SyncFromPunchesAsync 一開始就略過，故這些 0 元快照**永遠不會再更新**。

 範圍（2026-12-08 業務決議：已發的不動）
 ----
 只處理 OvertimePayAmount = 0 的單 —— 金額為 0 代表當初實際沒有發出加班費；
 **已有金額的單（已依舊公式發放）一律不動**，即使以全薪重算會不同。

 計算方式（等同 OvertimePayCalculator.Calculate，但沿用快照的時數與日別）
 --------
   時薪       ＝ ROUND(全薪 ÷ 240, 2)，全薪取**現行** Users 欄位
   計酬時數   ＝ 快照 PayableHours（核准當下已截斷至日別上限、國定假日已扣前 8 小時）
   日別       ＝ 快照 OvertimeDayType ?? (IsHolidayOvertime ? rest_day : work)（同 SnapshotDayType）
   級距       ＝ 休假日 / 例假日：≤2h ×1.34、2–8h ×1.67、8–12h ×2.67
                其他（上班日 / 國定假日）：≤2h ×1.34、2–4h ×1.67
   金額       ＝ 各段 時薪 × 倍率 × 時數 加總後四捨五入到元（只在總額捨入一次）
 只更新 OvertimePayAmount 與 HourlyRateSnapshot；PayableHours / 日別快照不動。

 ⚠ 薪資為即時重算：更新後該單「加班日次月」的薪資月份會出現這筆加班費。
   若該月薪資已發放，差額須由人事另行補發（系統不會自動產生補發紀錄）。

 不處理（列在報表供人工判斷）
 ------
   現行全薪仍為 0（請先到員工管理補薪資再重跑）/ 快照 PayableHours 為 NULL 或 0 / 日別快照為 NULL

 用法
 ----
 整份包在一個 transaction 裡，@Commit = 0 為空跑（跑完 ROLLBACK）；確認後改 1。
 冪等：更新後金額 > 0，重跑不會再被選中。@Name 留 NULL＝全公司。
================================================================================
*/

SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;

DECLARE @Commit bit           = 0;                  -- ← 空跑用 0；確認後改成 1 才會真正寫入
DECLARE @Name   nvarchar(100) = NULL;               -- 只處理某位員工時填姓名；NULL＝全部

BEGIN TRANSACTION;

-- ---------------------------------------------------------------------------
-- A) 候選：已核准、加班費型、金額為 0
-- ---------------------------------------------------------------------------
DECLARE @Rows TABLE (
    Id           int PRIMARY KEY,
    RequestNo    nvarchar(50),
    EmployeeName nvarchar(100),
    OvertimeDate date,
    Hours        decimal(5,1),
    DayType      nvarchar(20),
    FullSalary   decimal(18,2),
    NewRate      decimal(18,2),
    NewAmount    decimal(18,2),
    Skip         nvarchar(100)
);

INSERT INTO @Rows (Id, RequestNo, EmployeeName, OvertimeDate, Hours, DayType, FullSalary)
SELECT o.Id, o.RequestNo, u.Name, CAST(o.OvertimeDate AS date), o.PayableHours,
       COALESCE(o.OvertimeDayType,
                CASE o.IsHolidayOvertime WHEN 1 THEN 'rest_day' WHEN 0 THEN 'work' END),
       ISNULL(u.BaseSalary, 0) + ISNULL(u.MealAllowance, 0) + ISNULL(u.OvertimePay, 0)
FROM OvertimeRequests o
JOIN Users u ON u.Id = o.EmployeeId
WHERE o.ApprovalStatus    = 'approved'
  AND o.CompensationType  = 'pay'
  AND o.OvertimePayAmount = 0
  AND (@Name IS NULL OR u.Name = @Name);

UPDATE @Rows SET Skip =
    CASE WHEN FullSalary <= 0              THEN N'現行全薪仍為 0，請先補薪資'
         WHEN Hours IS NULL OR Hours <= 0  THEN N'快照計酬時數為 0 / NULL'
         WHEN DayType IS NULL              THEN N'日別快照為 NULL'
    END;

-- ---------------------------------------------------------------------------
-- B) 計算
-- ---------------------------------------------------------------------------
UPDATE r SET
    NewRate   = x.Rate,
    NewAmount = ROUND(x.Rate * (
                    1.34 * CASE WHEN r.Hours < 2 THEN r.Hours ELSE 2 END
                  + 1.67 * CASE WHEN r.Hours <= 2 THEN 0
                                WHEN r.Hours < x.Mid THEN r.Hours - 2 ELSE x.Mid - 2 END
                  + 2.67 * CASE WHEN x.IsHoliday = 1 AND r.Hours > 8
                                THEN (CASE WHEN r.Hours < 12 THEN r.Hours ELSE 12 END) - 8 ELSE 0 END
                ), 0)
FROM @Rows r
CROSS APPLY (SELECT ROUND(r.FullSalary / 240.0, 2) AS Rate,
                    CASE WHEN r.DayType IN ('rest_day', 'statutory_off') THEN 1 ELSE 0 END AS IsHoliday,
                    CASE WHEN r.DayType IN ('rest_day', 'statutory_off') THEN 8 ELSE 4 END AS Mid) x
WHERE r.Skip IS NULL;

-- ---------------------------------------------------------------------------
-- C) 報表
-- ---------------------------------------------------------------------------
PRINT N'=== 將更新 ===';
SELECT RequestNo, EmployeeName, OvertimeDate, DayType, Hours AS PayableHours,
       FullSalary, NewRate AS HourlyRate, 0 AS OldAmount, NewAmount,
       DATEADD(MONTH, 1, DATEFROMPARTS(YEAR(OvertimeDate), MONTH(OvertimeDate), 1)) AS PayrollMonth
FROM @Rows WHERE Skip IS NULL ORDER BY OvertimeDate, EmployeeName;

PRINT N'=== 略過（需人工處理） ===';
SELECT RequestNo, EmployeeName, OvertimeDate, DayType, Hours, FullSalary, Skip
FROM @Rows WHERE Skip IS NOT NULL ORDER BY OvertimeDate, EmployeeName;

-- ---------------------------------------------------------------------------
-- D) 寫入
-- ---------------------------------------------------------------------------
UPDATE o SET
    o.OvertimePayAmount  = r.NewAmount,
    o.HourlyRateSnapshot = r.NewRate
FROM OvertimeRequests o
JOIN @Rows r ON r.Id = o.Id
WHERE r.Skip IS NULL
  AND o.OvertimePayAmount = 0;          -- 再確認一次，避免與線上核准併發

PRINT N'更新筆數：' + CAST(@@ROWCOUNT AS nvarchar(10));

IF @Commit = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT N'>>> 已 COMMIT。';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT N'>>> 空跑完成（已 ROLLBACK）。確認無誤後將 @Commit 改為 1 再執行。';
END
