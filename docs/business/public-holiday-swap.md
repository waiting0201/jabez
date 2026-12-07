# 國定假日調移（技術規劃）

> **狀態：規劃中、尚未實作**（2026-12-05 規劃，同日第二輪補：範圍基準 / 先休後上 / 再調移 / 頁面與顯示時機 / 例休關係；程式零異動）。
> 客戶說明版見 [public-holiday-swap-client.md](public-holiday-swap-client.md)（⚠ 兩份需人工同步）。
> 前置：四週彈性工時已切換（`SystemSetting.FlexibleWorkStartDate` 非 null）才有意義，未切換時本功能完全不出現。

## 1. 需求來源

客戶〈國定假日出勤及調移管理辦法〉（2026-12-05 提供）：被主管排入**國定假日活動日預定人力**的同仁，
於個人排班頁就該國定假日擇一給付方式：

| 選項 | 內容 | 系統現況 |
|---|---|---|
| A. 加發一日薪資 | 維持國定假日屬性，前 8 小時加發 1 日日薪、第 9 小時起走平日級距 | **現行制度**（[flexible-work-hours.md §6.3.1](flexible-work-hours.md)），預設值、不落資料 |
| B. 國定假日調移 | 與一個「空白正常工作日」一對一對調：**就該員而言**原國定假日變一般上班日（1 倍、超過 8 小時走平日級距、不加發日薪），對調日變國定假日（全薪放假；若被叫回出勤，依 §39 加發日薪） | **新增** |

辦法另有：須事前（國定假日到來前）設定；明確指定對調日；不得與例假／休假／其他國定假日重疊；
選舉罷免投票日不得調移；對調日到來前離職，須補發該日國定假日加倍工資；
對調日在尚未開放排班的月份時，該月開放後須自動鎖定該日（辦法第四.3 點註）。

## 2. 已確認決議（2026-12-05 使用者）

| # | 議題 | 決議 |
|---|---|---|
| 1 | 是否走簽核 | **同仁自行設定即生效**，不走簽核；主管於出勤排休總覽表可見 |
| 2 | 對調日範圍 | **〔操作日隔天, 原始國定假日＋6 個月〕**，以國定假日為基準、可早於或晚於；再調移時基準仍為**最初**的國定假日（2026-12-05 第二輪討論改，原為「今天起 6 個月」）。不採「往前＋往後共計 6 個月」：早規劃者範圍反而變小、每人不同難說明；往前段受活動日約 3 個月前排定所限，自然有界 |
| 3 | 活動日刪除 / 改期 / 移出預定人力 | 依日期分三種（§5.4）：兩日皆未到 → **自動取消**；對調日已休、國定假日未到（先休後上）→ **已解除出勤**（兩日皆為國定假日、公司吸收一天）；國定假日已過 → 不處理 |
| 4 | 對調日前離職的補發 | **併入離職當月**既有「國定假日出勤天數 / 加倍工資」欄位，不新增欄位（Excel `rawNumberCols` 不位移） |
| — | 選舉投票日 | 存於 `DoublePayDays`，本來就不是國定假日格 → 不會出現調移選項，辦法第 5 點自然成立；另擋「對調日選在 `DoublePayDay`」 |
| — | 變更截止 | 今天 ≥ min(HolidayDate, SubstituteDate) 起不得變更 / 取消（任一天已到即鎖定） |
| 5 | 再調移 | **允許**（法規可行）：對調日成為該員國定假日後，被排入該日活動即可再選 A / B；鏈式規則見 §5.5 |
| 6 | 頁面 | 同仁全部在**個人排班**頁完成；主管用既有活動日管理（加提示）與出勤排休總覽表；**人事不可代設定**（待客戶確認，若要則另增管理入口） |
| 7 | 選項顯示時機 | **不受排班開放期限制**：國定假日未到且仍為預定人力即顯示（活動日可能於班表截止後才排定）；個人排班頁頂端加「國定假日給付提示卡」（待選擇 / 已調移）＋ 被排入時鈴鐺提醒 |
| 8 | 與例休規範 | 對調日比照國定假日，不佔例休配額、只增加休息；**僅原國定假日變上班日那一側**可能違反連續 12 天 / 28 天 8 休 → 設定時以 validator 檢查並擋 |

> 以上 1–8 仍待客戶確認（客戶版 v1.1 §七）。

## 3. 核心問題：系統沒有「per-user 國定假日」

國定假日目前**全公司一份**：`PublicHolidayRule.IsPublicHoliday`（`CalendarDay.IsHoliday` 且 `Description` 非空，
`Api/Common/WorkDayType.cs`），且在每條路徑上都**優先於個人排班**。調移的本質是引入
「per-user 國定假日覆寫」，並讓所有判定點吃同一份。

判定點分兩類（2026-12-05 盤點）：

**A. 走共用解析器 `ShiftScheduleReadService.ResolveRangeForUsersAsync`**（改一處即全部生效）：
打卡鎖定 `ClockRules.ClockDayPolicy` / `AttendanceHandler.ResolveClockContextAsync`、
加班日別與級距 `OvertimePayCalculator.ResolveDayContextAsync`（及 `OvertimeRequestHandler` / `OvertimeCompensationService` /
`CompensatoryLotService` / `OvertimeSettlementService` / `CompensatoryReportHandler`）、`OvertimeRequestGuard`、
請假工作日 `EmployeeWorkdays`（`EmployeeWorkdaysFactory`）、出缺勤合併 `AttendanceLeaveMerger`（應出勤 / 缺勤列）、
新制打卡提醒 `AttendanceReminderService.RunFlexibleAsync`。

**B. 自行讀全公司版 `ShiftScheduleMap.LoadPublicHolidaysAsync` / `BuildMonthDayTypes`**（需逐一改用 per-user 版）：
`ShiftScheduleHandler`（GET / PUT）、`ShiftScheduleConstraintService.LoadAdjacentDaysAsync`、
`ShiftChangeRequestService` / `ShiftChangeRequestHandler`、`AutoShiftScheduleService`（原全公司共用一份 → 每人一份）、
`ShiftScheduleReportHandler`、`ActivityScheduleOverrideService`、`ActivityDayHandler`（重檢）。
`ShiftScheduleHandler` 的新進員工寬限期（以公司行事曆算工作天）**刻意維持全公司版**。

**C. 自寫 SQL**：`PayrollReadService.publicHolidayWorkSql`（國定假日出勤加倍工資）。

不需改：切換日前的舊制路徑（`WorkCalendarHelper`、舊制提醒 `IsNonWorkdayAsync`、`NextCompanyWorkingDayAsync`）——
調移只存在於切換日之後。假日執行活動津貼（`GetHolidayDatesAsync`）與國定假日判準無關。

## 4. 資料模型

新表 `PublicHolidaySwap`（比照 `DisasterDayOff` 走獨立表）：

| 欄位 | 型別 | 說明 |
|---|---|---|
| Id | int | |
| UserId | Guid | FK → Users，NoAction；**須加入 `UserHandler.DeleteAsync` 孤兒清洗清單** |
| HolidayDate | date | 被調走的國定假日 |
| SubstituteDate | date | 對調日（變成該員的國定假日） |
| ActivityDayId | int? | 取得資格的活動日，SetNull |
| HolidayNameSnapshot | nvarchar | 例：國慶日 |
| OriginalHolidayDate | date | 鏈的起點（再調移時沿用最初國定假日），決定可選範圍上限與顯示名稱 |
| PreviousSwapId | int? | 再調移時指向前一筆（被調走的 HolidayDate ＝ 前一筆的 SubstituteDate） |
| Status | nvarchar(20) | `active` / `released`（已解除出勤：兩日皆為國定假日）/ `cancelled` |
| CreatedAt / CancelledAt | datetime | `Clock.Now` |
| CancelReason | nvarchar(20)? | `user`（改回選項 A）/ `activity_changed`（系統取消） |
| CancelAcknowledgedAt | datetime? | 系統取消時的鈴鐺已讀 |

索引：filtered unique `(UserId, HolidayDate) WHERE Status='active'`、`(UserId, SubstituteDate) WHERE Status='active'`。
Migration `AddPublicHolidaySwap`；不新增權限碼（沿用 `shift-schedule:read/write`）。

**不寫 `CalendarDay`**：年度匯入整年 RemoveRange 重建、且全公司共用。
**不寫 `ShiftScheduleDays`**：`WorkDayTypes.Normalize` 會把 `public_holiday` 打回 `work`、PUT 會丟棄國定假日格、
`ShiftScheduleReadService` 會忽略落在國定假日上的列。

## 5. 後端設計

### 5.1 per-user 國定假日單一真相
- `Api/Common/PublicHolidaySwapRule.cs`（純函式）：`ApplyForUser(globalHolidays, swaps)`，以**集合運算**表達、鏈式調移亦成立：
  個人國定假日 ＝（公司國定假日 ∪ active 調移的 SubstituteDate ∪ released 調移的 HolidayDate 與 SubstituteDate）− active 調移的 HolidayDate。
  名稱一律「國定假日調移（原 {OriginalHolidayDate} {名稱}）」。前提：§5.5 規則 1（一個日子只能被一筆調移使用一次），否則集合會扣錯。
- `Services/Dapper/PublicHolidaySwapReadService`：`GetActiveForUsersAsync(userIds, from, to)`，一次 SQL 撈 HolidayDate 或 SubstituteDate 落在區間的 active 調移。
- `ShiftScheduleMap`：新增 per-user 載入（`LoadPublicHolidaysForUsersAsync`），§3 B 類全部改用。
- `ShiftScheduleReadService.ResolveRangeForUsersAsync`：`IsPublicHoliday(d)`（三處）改 per-user，調移與排班列同趟批次載入。
  ⚠ **被調走的原國定假日必須解析為 `work`**，不可落到 `_weekendByYear` 變 `rest_day`（週末型國定假日亦同）。

### 5.2 薪資 `publicHolidayWorkSql`
- `PublicHolidays` CTE 改為 per-(EmployeeId, Date)，與 §5.1 同一集合式（不需遞迴 CTE）；`Worked` 兩段 JOIN 加比對 EmployeeId。
- 新增 UNION（離職結算）：`ResignDate` 落在本薪資月份、active 調移 `HolidayDate <= ResignDate < SubstituteDate`、
  且 HolidayDate 當日有上班打卡 → 以 HolidayDate 為鍵（UNION 去重，不會與正常段重複）。
- ⚠ 已知限制（既有、本次不改）：員工查詢有 `Status='active'`，已停用的離職者可能整份算不到。

### 5.3 API（路由加在 `AppRouter`，`shift-schedule:read/write`）
- `GET /shift-schedules/holiday-swaps/candidates?holidayDate=` —— 資格：已切換、**該員個人**國定假日（含對調日 → 再調移）、本人是當日活動日預定人力、今天 < HolidayDate、非 DoublePayDay。
  候選日：[明天, OriginalHolidayDate＋6 個月] 內該員解析為 `work`，排除國定假日 / DoublePayDay / 本人活動日預定人力日 /
  簽核中・已核准請假日（`ShiftScheduleConstraintService.LoadLockedDatesAsync`）/ 進行中改班申請佔用日
  （`ShiftChangeRequestService.OccupiedDatesAsync`）/ 曾被任一筆 active・released 調移使用過的日子（兩種角色）/ 原國定假日本身。
  **檢核方向**：對調日只增加休息，不會違規；只需檢查 HolidayDate 變 `work` 那一側（連續 12 天、28 天 8 休），兩月合併後跑 validator。
- `PUT /shift-schedules/holiday-swaps` `{ holidayDate, option: 'pay'|'swap', substituteDate? }` ——
  `pay` 取消既有調移；`swap` 新增或改日。重驗資格與候選，並將調移套用到兩個受影響月份後跑
  `ShiftScheduleValidator`，有擋存原因即 400（例：原國定假日變上班日後連續上班 > 12 天）。
- 鈴鐺：`GET /shift-schedules/adjustments` 併回系統取消 / 解除且未讀的調移（DTO 加 `kind`），`/ack` 同步清除；
  另加「待選擇給付方式」（被排入國定假日活動、尚未過期、尚未調移者，不需已讀欄，選定或過期即消失）。
- `GET /shift-schedules/holiday-swaps` —— 本人全部未到期項目（待選擇 / 已調移），供頁首提示卡，不分月份。

### 5.4 連動
- `ActivityDayHandler` 改期 / 移除預定人力 / 刪除，對應的 active 調移依日期處理（鏈式時**從鏈尾往前**逐筆套用）：
  | 情形 | 處理 |
  |---|---|
  | 今天 < HolidayDate 且今天 < SubstituteDate | `cancelled / activity_changed`，兩日恢復 |
  | SubstituteDate ≤ 今天 < HolidayDate（先休後上） | `released`：兩日皆為國定假日（公司吸收一天；客戶若選「照常上班 / 自行請假」則改為維持 active） |
  | 今天 ≥ HolidayDate | 不處理 |
- 活動日管理：預定人力名單對「當天為該員個人國定假日（含對調日）」者加提示，避免主管不知情地觸發加倍工資。
- 個人排班 PUT / 改班申請：對調日依 per-user map 成為國定假日格（唯讀、丟棄、不佔配額）；原國定假日成為一般日（可排例休）。
  → 辦法第四.3 點「對調日所在月份開放後自動鎖定」由此自然達成。
- `ShiftScheduleDayDto` 加 `holidaySwap { role: 'original'|'substitute', pairDate }`、`swapEligible`。
- 出勤排休總覽表：對調日格標「調」、原國定假日標上班日＋註記，Excel 加註。

### 5.5 再調移（鏈式）規則
1. 一個日子只能被一筆調移使用一次（HolidayDate 或 SubstituteDate 皆算），否則 §5.1 集合式會扣錯。
2. 已有下一筆（被 `PreviousSwapId` 指向）的調移不可單獨改日 / 取消，須先撤銷鏈尾。
3. 活動異動從鏈尾往前處理（§5.4）。
4. 範圍上限一律 OriginalHolidayDate＋6 個月，避免無限延後。
5. 離職結算不需特別處理：只有「HolidayDate ≤ ResignDate < SubstituteDate」的那一筆會命中，恰補一天。

## 6. 前端設計
- **選項顯示不受排班開放期限制**（`swapEligible` 由後端依「未到期＋預定人力」判定，與 `ShiftScheduleWindow` 無關）。
- 個人排班頁頂端「國定假日給付提示卡」（與「班表因活動日調整」卡同位置）：待選擇（點擊跳月並開 modal）/ 已調移清單。
- `shift-month-calendar`：`swapEligible` 的國定假日格加「給付選項」鈕（比照「請假」鈕 `data-*` 委派點擊，新 output `swapClick`）；
  對調日格＝國定假日色＋「調」，原國定假日格＝上班日＋「已調移至 M/D」；圖例補項。
- 新 `holiday-swap-modal`（NgbModal）：兩 radio（加發一日薪資 / 國定假日調移）→ 選 B 顯示 6 個月精簡月格、只候選日可點 →
  確認說明（事前約定、原日變上班日、對調日全薪放假）；`saving` in-flight 鎖。
- 個人排班頁：成功後重載；「班表因活動日調整」卡與鈴鐺「班表異動」列出系統取消的調移。

## 7. 實作時須同步的文件
flexible-work-hours.md（新增 §6.3.4 指向本檔）、flexible-work-hours-client.md、payroll-formula.md、
api-routes.md、database-schema.md、backend-design.md（新判定點不得讀全公司版國定假日）、frontend-design.md、CLAUDE.md。

## 8. 驗證清單
1. `dotnet build`、`ng build`；migration 套在本機 staging 複本（勿連 `JabezDb`）。
2. 國定假日活動日排入 A → A 設調移至下月某上班日：兩月月曆正確；原日可正常打上下班卡、加班估算平日級距且不扣前 8 小時；
   對調日打卡鎖定、不列缺勤；請假於對調日不計工作日；薪資原日不計加倍工資，對調日被排活動並出勤則計入。
   再調移：對調日再被排活動 → 再調至第三日，三日日別正確、範圍上限仍以原國定假日計；中間那筆不可單獨取消。
   先休後上：對調日已過後移除預定人力 → 狀態 released、原國定假日不列缺勤、無加倍工資。
   選項顯示：班表開放期外（如 11/26 看 12 月）仍可設定；頁首提示卡列出待選擇項目。
3. 邊界：非候選日 400；國定假日（或對調日）當天起不可變更；連續上班 > 12 天被擋；移除預定人力 → 自動取消＋鈴鐺；
   ResignDate 介於兩日之間 → 離職當月國定假日天數 +1；切換日 null 時完全不出現。
