# 打卡提醒（TimerTrigger + LINE 推播）

> ⚠️ **本檔描述的是現行制度（每日 08:00–17:00、午休 12:00–13:00）。**
> 公司已確認導入《勞基法》§30-1「四週彈性工時」（09:00–18:00、午休 12:30–13:30、個人排例假／休假日），
> 規格見 [flexible-work-hours.md](flexible-work-hours.md) —— **程式已全部實作，但制度尚未切換**
> （`SystemSetting.FlexibleWorkStartDate` 為 null 時行為與本檔完全一致）。


> ### 📌 四週彈性工時的提醒改版**已實作、但預設不生效**（2026-09-22）
>
> `SystemSetting.FlexibleWorkStartDate` 為 `null` 時，本檔描述的現行流程完全不變。
> 切換後 `AttendanceReminderService.RunAsync` 改走 `RunFlexibleAsync`，三種提醒**各自獨立判斷、彼此不互相擋**：
>
> | 提醒 | 時點 | 去重方式 |
> |---|---|---|
> | 上班提醒 | 08:58（固定）；**設有自訂上下班時段者不在此批** | 沿用整批 `batchStart` 閘 |
> | **自訂時段上班提醒**（2026-09-30） | **個人上班時刻 − 2 分**（例 08:28 / 08:58） | **每人每日每類型一次**（足跡槽 `customClockIn`） |
> | 半天假交接 | 12:55（固定，上午假／下午假各一則） | 沿用整批閘，**各佔一槽**（槽名寫在 `ReminderType`） |
> | **下班提醒** | **實際上班打卡 ＋ 9 小時 − 2 分（每人不同）**；自訂時段者為**個人下班時刻 − 2 分** | **每人每日每類型一次** |
>
> 「每人每日每類型一次」的去重（`GetAlreadyPushedUserIdsAsync`）**成功與失敗皆算**（2026-09-30 修正）：
> 原本只計成功，未加好友 / 封鎖等失敗者會在 30 分鐘窗內每分鐘被重推一次、寫滿失敗紀錄。
>
> ### 📌 自訂上下班時段（賣店等，2026-09-30，**僅新制生效**）
>
> 員工資料「員工資訊」勾選**自訂上下班時間**並填上班 S／下班 E（`User.CustomWorkStartTime / CustomWorkEndTime`，"HH:mm"），
> 推導規則單一真相為 `ClockProfile`（[Api/Common/ClockRules.cs](../../Api/Common/ClockRules.cs)），打卡判定一併套用，見
> [attendance-clock-rules.md](attendance-clock-rules.md#自訂上下班時段賣店等)。提醒部分：
>
> - 上班提醒：S − 2 分（`GetCustomClockInRecipientsAsync`，排除「請假覆蓋 S」**以及當日有上午半天假**者 ——
>   補休上午固定存 09:00–13:00，08:30 上班者在 08:30 時尚未被假覆蓋，不排除會在人還在休假時推提醒；
>   上午半天假判準：假最晚 09:00 開始、13:00 前結束，中段小時假照常提醒）
> - 下班提醒：E − 2 分（不隨實際上班打卡浮動，上午請假亦同；請到下班者改為假開始 − 2 分）
> - **下班提醒時點一律取 `ClockDayRule.ExpectedClockOut` − 2 分**（2026-12-16，一般同仁與自訂者相同）：依當日請假調整，
>   例 09:00–11:00 事假、11:00 到 → 17:58；15:00–18:00 事假 → 14:58。假從 13:00 起請到下班者 12:55 已推過「準備休假」，不再重複推
> - **補休等半天假比照一般同仁新制**：上午假收 12:55「上午假將屆」、下午假收 12:55「準備休假」
> - 時段範圍限制：S ∈ 07:00–12:00、E ∈ 15:00–22:00（`UserHandler` 擋存，2026-11-02 由 07:30–09:30 / 16:30–18:30 放寬）—— 提醒只在 cron（`0 */1 23,0-13 * * *`＝台北 07:00–21:59）內執行，超出就永遠收不到；上班須早於 13:00 半天假交接
> - **舊制（切換日前）完全不受影響**：自訂時段者照公司時段收提醒
> - `GET /shift-schedule-reminders/clock-out-preview` 回應另含 `customClockInRows`（自訂者的上班提醒時點）
>
> ### ⚠️ 為什麼下班提醒非改架構不可
>
> 舊制的冪等閘 key 是「台北日期 ＋ `TargetTimeTaipei`（全公司同一個 HH:mm）」且在**整批層級**
> （`batchStart` 先寫、再查收件人）。下班時點變成每人不同之後，
> **第一個人推播寫下的 `batchStart` 會把其餘時點的人整批擋死** —— 那些人整天收不到提醒，
> 而且紀錄上看起來一切正常（有 batchStart、有 success），完全不會有人發現。
>
> 另外，舊制收件人 SQL 只用 `NOT EXISTS` 判「今天有沒有打卡」，**沒把 `ClockInTime` 的值撈出來**；
> 新制要算個人時點，非有這個值不可（`GetClockOutCandidatesAsync`）。
>
> ### ⚠️ 手動觸發一律預設乾跑
>
> `POST /shift-schedule-reminders/run?kind=…` **預設只回收件人名單、不發送**，
> 要真的推播必須明確帶 `&send=true`。理由：這支端點的作用就是對外發 LINE，
> 誤觸會讓真實同仁收到看不懂的通知，而 **LINE 不支援撤回已送出的推播**。
> 另有唯讀的 `GET /shift-schedule-reminders/clock-out-preview?at=HH:mm`，
> 可在不發送的前提下驗證「誰會被推、誰因去重被跳過」。
>
> ⚠️ **本機 `local.settings.json` 內的 LINE token 是真的會送出訊息的**，測試前務必確認。

## 功能範圍

- 每日上班前 2 分鐘、下班前 2 分鐘各一次，自動推播 LINE Flex Message 提醒員工打卡
- 無需前端介入：員工即使未登入系統，只要已綁定 LINE 即可收到
- 排程由 `AttendanceReminderFunction` TimerTrigger 觸發；cron 由 app setting `AttendanceReminderCron` 控制

## 觸發邏輯

1. Cron `%AttendanceReminderCron%`（UTC）進入 Function；預設 `0 */1 23,0-1,8-10 * * *`，僅在 7-9 Taipei（= UTC 23,0,1）與 16-18 Taipei（= UTC 8,9,10）時段每分鐘觸發
2. `IsPastDue=true` **不 return**，只記 `LogWarning` 後照常執行（見下方「時間窗 + 冪等」）
3. 透過 `Clock.Now`（台北時區）取得當前時間
4. 判斷是否落在**提醒時間窗**內：`[WorkStartTime − 2min, +30min)` → `clockIn`、`[WorkEndTime − 2min, +30min)` → `clockOut`（2026-09-09 由 10 分放寬為 30 分）；都未命中直接 return
5. **公司休假日只提醒排班制員工**（`User.IsShiftWorker = true`，賣店 / 營業所照常營業）：
   收件人查詢加 `AND u.IsShiftWorker = 1`；系統中一個排班制員工都沒有時維持整批 return
   （cron 跨午夜時 day-of-week 無法在單一表達式中正確涵蓋週一至週五，故由 Service 端統一過濾）。
   休假日判定走 `WorkCalendarHelper.IsHolidayAsync`（與打卡「休假日免下班卡」同一判準）：
   **公司行事曆 `CalendarDay.IsHoliday=1` 優先**（含國定假日、彈性休假日、六日），該年度未匯入行事曆時退回六日。
   ⚠ 2026-09 之前只看六日、平日不看行事曆，正式站中秋節（9/25）、教師節（9/28）照樣對全員推播，故改為看行事曆。
   連帶要求：**每年須匯入次年行事曆**，未匯入的年度國定假日會退回照推
6. **冪等閘**：查 `AttendanceReminderLogs` 今天這一槽（以 `TargetTimeTaipei` 區分上/下班）是否已有 `batchStart`，有就 return
7. 命中 → 先寫 `batchStart` → Dapper 查詢對象 → LINE 推播

### 時間窗 + 冪等（2026-08 重構，重要）

原本第 4 步是「`Clock.Now` 的 `HH:mm` 字串**精確等於** `WorkStartTime − 2min`」，加上 Function 端 `IsPastDue` 直接 return。這個組合對延遲零容忍，正式站因此出過兩類事故：

| 症狀 | 實際紀錄 | 原因 |
|---|---|---|
| **整天不發** | 2026-07-06、2026-08-06 的上班提醒 batchStart 為 0 筆 | Flex Consumption 冷啟動讓 08:58 的 tick 延後執行，`HH:mm` 已跳到 08:59 → 不命中；或被 `IsPastDue` 直接跳過 |
| **重複推播** | 2026-07-13 / 07-17 / 07-27 同一槽兩個 BatchId（08:58 與 08:59） | 同一個 occurrence 被兩個實例各跑一次，兩者相隔約 60 秒 |
| **整批不發（窗仍不夠長）** | 2026-09-08 的下班提醒無任何 `TargetTime=18:00` 的 batchStart，全體員工都沒收到 | 17:58–18:07 這 10 分鐘內一次 tick 都沒觸發到；同一時段有 9 人正常打下班卡，證明 App 是活的，純粹是排程漏 tick |

修正方式是把「準時」的責任從平台移到程式：

- **時間窗**（`WindowMinutes = 30`）吸收冷啟動延遲 —— 窗內任何一次 tick 都算命中。窗的尾端（09:28 / 18:28 Taipei）仍落在 cron 涵蓋的時段（台北 7-9 / 16-18 時）內，**放寬窗長不必動 cron**
  - 2026-09-09 由 10 → 30。放寬是安全的：收件人 SQL 本來就排除「今日已打該類型卡」的人，**晚發只會發給還沒打卡的人**，語意從「再 N 分鐘上班」自然轉為「你還沒打卡」
  - 配套：Flex Message 的「剩餘時間」改由 `AttendanceReminderService` 以推播當下的實際時間差算出（不再固定帶 `LeadMinutes`），目標時刻已過時文案改為「已過 N 分鐘」，避免 09:25 推播卻寫「再 2 分鐘上班」
  - 這仍是「賭 30 分鐘內有一次 tick」。要根治得讓 host 不 scale-to-zero（Flex Consumption 加 1 個 Always Ready 執行個體，約 US$20–30/月），成本評估後決定先走免費方案
- **`batchStart` 冪等閘**收斂成一天一槽一次 —— 窗內後續的 tick、以及同 occurrence 的第二個實例都會看到已存在的 `batchStart` 而 return
- 因為有冪等閘，`IsPastDue` 補跑變成安全操作，不再提前 return
- 手動觸發（`ForceRunAsync`）同樣寫 `batchStart`，所以當天手動推過之後排程不會再重複打擾員工
- 冪等查詢失敗一律當作「還沒發過」→ 寧可重複推播，也不要因為 log 表出狀況而整天不發

## 對象過濾條件（Dapper SQL）

- `User.LineUserId` 不為 null 且不為空字串
- `User.IsSuperAdmin = 0`
- `User.Status = 'active'`
- 未離職（`ResignDate` 為 null 或 ≥ 今日；離職當日＝最後上班日）
- **持有 `attendances:write`**（2026-09 新增）：約聘 / 外聘等未開通打卡權限的角色本來就不打卡，**不推上下班提醒**；上班、下班（舊制與新制）、半天假交接通知四支查詢共用 `AttendanceReminderReadService.ClockPermissionFilter`。判準與出缺勤報表的缺勤母體（`ListClockingEmployeesAsync`）、登入自動補卡一致。**申請 / 簽核的 LINE 通知不受影響**，照常推送。要讓某類人員不收提醒，到角色管理取消該角色的 `attendances:write` 即可，不需另設勾選框
- **非請假中**：今日不落在任何 `LeaveRequest.ApprovalStatus='approved'` 範圍內
- **未打卡**：上班提醒排除今日 `AttendanceRecord.ClockInTime` 已有值者；下班提醒排除 `ClockOutTime` 已有值者

## 手動觸發（除錯）

`POST /admin/attendance-reminder/run?type=clockIn|clockOut`（僅 Superadmin）
繞過時點檢查，強制對符合條件員工推播；其餘過濾條件保留（含「休假日只推排班制員工」，與自動排程同一規則）。回傳 `{ type, recipientCount, pushedCount, failureCount, batchId }`。

## 推播紀錄持久化

每次排程命中時點 / 手動觸發都會寫入 `AttendanceReminderLogs` 資料表，供前端「打卡提醒紀錄」頁查詢：

- **BatchId 串聯**：每次 `RunAsync` 開頭產生一個 `Guid`，同一次 tick 的所有紀錄共用。
- **batchStart 紀錄**：每次推播前先寫一筆 `Status='batchStart' / UserId=null`，即使 0 對象也能驗證排程有跑、命中時點。**寫入時機必須早於收件人查詢**（2026-08 調整）——它同時是冪等閘的依據，也讓「收件人 SQL 炸掉」與「排程根本沒觸發」在紀錄上可以區分；人數於查詢完成後以 UPDATE 補回 `UserNameSnapshot='recipientCount=N'`。收件人查詢若丟例外，會補一筆 `Status='failure' / ErrorCategory='system_error'`（`ErrorMessage` 前綴「收件人查詢失敗：」）。
- **逐筆推播紀錄**：對每位推播對象寫一筆 success/failure，含 `LineUserIdSnapshot / UserNameSnapshot`（歷史快照，員工解綁/離職後仍可查）、`HttpStatusCode`、`DurationMs`、`ErrorCategory`（`not_friend / token_invalid / rate_limited / network_error / unknown / system_error`）、`ErrorMessage`（截斷至 500 字）。
- **Dapper INSERT**：使用 `IDbConnection` 直接 INSERT，避免 EF ChangeTracker 在迴圈中累積污染；寫入失敗只記 `LogError`，**絕不 throw**，不影響推播主流程。
- **資料保留**：本次未實作清理機制；保守估每年 ~100K rows，仍在 SQL 可 sustain 範圍。未來可加 `CleanupAttendanceReminderLogsFunction` TimerTrigger 月清 6 個月前資料。

## LineService 推播失敗分類

`LineService.PushMessageAsync` 回傳 `PushResult(Success, HttpStatusCode, ErrorCategory, ErrorMessage)`：

| ErrorCategory | 觸發條件 | Log Level |
|---|---|---|
| `not_friend` | 400 + body 含 "hasn't added" 或 "blocked by the user" | LogError |
| `token_invalid` | 401 / 403 | LogCritical（整個推播管道失效） |
| `rate_limited` | 429 retry 後仍失敗 | LogWarning |
| `network_error` | `HttpRequestException` / `TaskCanceledException` | LogError |
| `unknown` | 其他非 2xx | LogWarning |
| `system_error` | AttendanceReminderService 迴圈內非預期例外 | LogError |

`ApprovalNotificationService` 6 處呼叫不取 `PushResult`，編譯仍相容。

## 設計決策

- **Cron Timezone**：UTC 觸發 + 內部 `Clock.Now` 比對，不依賴 `WEBSITE_TIME_ZONE` / `TZ` 環境變數，相容 Linux Consumption Plan
- **限定時段**：cron 只在 7-9 / 16-18 Taipei 時段每分鐘觸發（共 6 小時/日），其他時段不進入 Function；對應預設 `WorkStartTime=09:00` / `WorkEndTime=18:00` 並留 1 小時前後緩衝。若上下班時間調整至此區間外，須同步修改 `AttendanceReminderCron`（Production：Function App → Configuration）。⚠️ 調整時記得**時間窗尾端**（上/下班時刻 + 28 分）也必須落在 cron 涵蓋範圍內
- **幂等性**：**不依賴** Azure Functions Timer 的 singleton lock —— 正式站（Flex Consumption）實測會出現同一 occurrence 被兩個實例各跑一次。真正的去重靠 `AttendanceReminderLogs` 的 `batchStart` 查詢（見上方「時間窗 + 冪等」）
- **可觀測性**：`Program.cs` 需保留 `AddApplicationInsightsTelemetryWorkerService()` + `ConfigureFunctionsApplicationInsights()`，否則 isolated worker 的 `ILogger` 輸出不會進 App Insights，排程異常時只能靠 `AttendanceReminderLogs` 反推（2026-08 之前正式站即為此狀態）
- **成本**：Consumption Plan 每月約 10,800 次執行（限定時段後），遠低於免費額度（實質成本 0）

## 涉及元件

| 元件 | 說明 |
|------|------|
| `AttendanceReminderFunction` | TimerTrigger entrypoint |
| `IAttendanceReminderService` / `AttendanceReminderService` | 時點判斷 + 推播協調，含 BatchId 與 SafeWriteLogAsync |
| `IAttendanceReminderReadService` / `AttendanceReminderReadService` | Dapper 查詢符合條件的員工 |
| `AttendanceReminderRecipientDto` | `(UserId, LineUserId, UserName)` |
| `AttendanceReminderLog` Entity + `AttendanceReminderLogs` 資料表 | 推播紀錄持久化（BatchId、ErrorCategory、Snapshot 欄位） |
| `IAttendanceReminderLogReadService` / `AttendanceReminderLogReadService` | Dapper 查詢列表 / 詳情 / 批次 / 統計 |
| `AttendanceReminderLogDto` / `AttendanceReminderLogStatsDto` | 列表項目與統計卡資料 |
| `AttendanceReminderLogHandler` | 4 個 GET 端點（list / stats / batches / by id） |
| `PushResult` record | LINE 推播結果（含 ErrorCategory / HttpStatusCode） |
| `LineFlexMessageBuilder.BuildAttendanceReminderMessage` | 品牌綠 Flex Message 模板 |
| `AttendanceReminderAdminHandler` | 手動觸發 HTTP 端點（Superadmin） |
| 前端 `attendance-reminder-logs/` feature | 列表頁（含手動觸發按鈕、3 統計卡、7 天趨勢、6 維篩選）+ 批次詳情頁 |

---

## 跨業務關聯

- **LINE 推播管道 / 失敗分類** → [line-integration.md](line-integration.md)
- **打卡動作前置條件（含休假日加班免下班卡）** → [attendance-clock-rules.md](attendance-clock-rules.md)
- **打卡時段阻擋規則 + 請假中跳過** → [leave-rules.md](leave-rules.md) + [api-routes.md §出勤打卡](../api-routes.md#出勤打卡)
- **時區處理 Clock.Now** → [backend-design.md §11](../backend-design.md#11-時區處理重要)
- **AttendanceReminderLog Entity** → [database-schema.md](../database-schema.md)
- **管理頁列表 UI** → [docs/frontend-design.md](../frontend-design.md)

## 天然災害停班（颱風假）（2026-10-23）

依員工工作地套用的當日颱風假：全天停班 → 上班、下班提醒都不推；上午停班 → 不推上班提醒；下午停班 → 不推下班提醒（自訂上下班時段者同）；12:55 交接提醒全天停班不推、「準備休假」提醒下午停班不推。單一真相 `IDisasterDayOffReadService`，不分給薪與否。詳見 [disaster-day-off.md](disaster-day-off.md)。
