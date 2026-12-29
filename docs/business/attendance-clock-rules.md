# 出勤打卡規則（四個打卡動作的前置條件）

> ### 📌 四週彈性工時的打卡規則**程式已實作、但預設不生效**（2026-09-22）
>
> `SystemSetting.FlexibleWorkStartDate` 為 `null` 時，以下全部維持本檔描述的現行行為；
> 設定切換日之後（且以**打卡當日日期**比對），才改走 [flexible-work-hours.md](flexible-work-hours.md) §5：
>
> | 項目 | 切換後的行為 |
> |---|---|
> | 日別鎖定 | 例假日**全鎖**（含加班打卡）／休假日鎖上下班／國定假日鎖，**但活動日預定人力解鎖**（不需加班單） |
> | 上班打卡 | 08:30 才開放（一上班就請假者不受此限）；超過遲到界線記 `IsLate` 且**必填遲到原因**（`LateReason`，2026-10-06；出差亦同，見下方「出差註記」）。界線＝`ClockDayRule.LateThreshold`：公司 09:30／自訂時段 S+10 分／一上班就請假者為該回來的時刻 +5 分（半天上午假 13:05，見下方「請假對打卡判定的影響」）；打卡頁依 `/attendances/today` 的 `lateAfter` 先跳原因視窗 |
> | 下班打卡 | 以「實際上班打卡 ＋ 9 小時」為應下班時間（當日有請假者見下方「請假對打卡判定的影響」），分早退／正常（T～T+30 分）／逾時三態；早退與逾時**必填原因**（出差亦同）（`ClockOutReason`）；**逾時原因為 4 個固定選項＋自填欄**（2026-11-13，見下方「逾時原因選項」）；自訂時段者見下方 |
| 出缺勤紀錄 | 上班欄「遲到」badge ＋ 遲到原因、下班欄「早退」badge ＋ 早退／逾時原因（2026-10-06）；Excel 備註一併列出；管理者修改上下班時間後依紀錄日期重算遲到／早退 |
> | 請假時段 | 半天假 13:00 交接容許前後各 5 分鐘；同一容許帶也讓「請假開始前 5 分鐘」可提前打下班卡；**下班卡於假開始後 5 分鐘內仍可打**（下午請假者 12:55–13:05，13:05 這一分鐘內皆可；2026-11-13 修正：原本前端在 13:00 整即鎖鍵、後端則完全不擋，兩端收斂為同一條界線，前端常數 `LEAVE_CLOCK_OUT_GRACE_MINUTES` 與 `ClockRules.LeaveHandoverToleranceMinutes` 須同步） |
>
> 規則收斂於 [Api/Common/ClockRules.cs](../../Api/Common/ClockRules.cs)（含 `ClockDayRule`、`ClockDayPolicy`、`ClockProfile`），
> 前端只吃 `GET /attendances/today` 回傳的旗標、**不自行重組規則**（早退界線 `earlyLeaveBefore`、逾時界線 `normalClockOutUntil` 亦由後端帶回）。
>
> **請假對打卡判定的影響（2026-12-16）**：單一真相 `ClockDayRule`，打卡、首頁、管理者修改後重算、下班提醒、登入自動補下班卡共用。
> 原本凡是上午有假一律「應下班＝上班打卡 ＋ 4 小時」，且請到下班者準時離開會被記早退，兩者皆已修正。
>
> | 當日請假 | 遲到界線 | 應下班時間 | 早退界線 |
> |---|---|---|---|
> | 半天上午假 | 13:05 | 上班打卡 ＋ 4 小時（不變） | 同應下班 |
> | 一上班就請的小時假（例 09:00–11:00） | 假結束 ＋ 5 分（11:05） | 上班打卡 ＋「假結束到 18:00 的剩餘工時」（11:00 到 → 18:00、11:30 到 → 18:30） | 同應下班 |
> | 同上，但假結束在午休中（例 09:00–12:30 / 13:00） | 13:35 | 13:30 前回來 → 18:00 | 同應下班 |
> | 請到下班（半天下午假、15:00–18:00…） | 不變 | 假開始的時刻（13:00、15:00） | 假開始前 5 分（12:55、14:55） |
> | 請到下班，小時假從 12:30 後～13:30 起 | 不變 | 假開始的時刻 | 12:25（午休本來就不上班） |
> | 中段小時假（回來還要上班） | 不變 | 上班打卡 ＋ 9 小時 | 同應下班 |
>
> - 「請到下班」＝假蓋到 18:00（自訂時段為 E）或本人的應下班時間；相連、或中間只隔午休的多張假單視為同一段。
> - 假開始前就先打了上班卡者（08:40 到、09:00 起請假）照一般人 ＋ 9 小時。
> - 自訂上下班時段者的應下班仍固定為 E，只有請到下班時才提前為假開始的時刻。
> - 遲到／早退旗標在**打卡當下**寫入；事後補請假核准不會自動改掉已記的早退，須由管理者修改該筆出缺勤觸發重算。
>
> **逾時原因選項（2026-11-13，客戶統計一段時間的原因後提出）**：下班打卡視窗的逾時原因由純文字欄改為
> **4 個選項（radio）＋自填欄「非以上請改填寫本欄位」，二擇一**（點選項會清空自填、輸入自填會取消選項）：
> 忘記打卡／等候家人接送／非處理公務／加班。
> - **儲存**：選項文字**原樣存入 `ClockOutReason`**（不新增分類欄位、無 migration），出缺勤報表與 Excel 備註照舊顯示；
>   選項的單一真相為前端 `OVERTIME_REASON_OPTIONS`（`dashboard/models/attendance.model.ts`），**改字會讓新舊資料統計對不起來**。
>   後端仍只驗「逾時時原因不可空白」，不做白名單。
> - **「加班」**：按確認 → **先完成下班打卡**（原因記「加班」）→ 成功後自動導向
>   `/admin/overtime-requests/new?kind=post_hoc&date=今日`，表單的申請類別與加班日期**鎖定為事後申請＋今天**，
>   起訖自動帶入應下班時間～下班卡時間。必須先打卡再導頁：事後申請的資格是「本人已打下班卡」。打卡失敗不導頁。
>   當日不符事後申請資格（例如已有加班單）時，由表單既有的資格警示擋下。
> - 無 `overtime-requests:write` 者**不顯示「加班」選項**（只有前三項＋自填欄）。
> - 早退原因、遲到原因仍為自由文字；專案工時佔比上線前的舊流程（`legacyConfirmAndClockOut`）未套用。
>
> ### 自訂上下班時段（賣店等）
>
> 2026-09-30 新增，**同樣只在切換日之後生效**。員工資料勾選「自訂上下班時間」並填上班 S／下班 E
> （`User.CustomWorkStartTime / CustomWorkEndTime`，"HH:mm"；未勾選＝公司預設），全部參數由 `ClockProfile.For(S, E)` 推導：
>
> | 參數 | 自訂時段 | 公司預設 | 09:00–17:00 店 | 08:30–17:00 店 |
> |---|---|---|---|---|
> | 上班打卡開放 | S − 30 分 | 08:30 | 08:30 | 08:00 |
> | 準時界線（含） | S + 10 分 | 09:30 | 09:10 | 08:40 |
> | 出勤起算時間 | 開放～準時內 → S | 08:30–09:30 → 09:00 | 09:00 | 08:30 |
> | 應下班時間 T | **固定 E**（不隨上班打卡浮動，上午請假亦同） | 上班打卡 ＋ 9h（請假另計） | 17:00 | 17:00 |
> | 正常下班帶 | [E, E + 30 分] | [T, T + 30 分] | 17:00–17:30 | 17:00–17:30 |
> | 上／下班提醒 | S − 2 分／E − 2 分 | 08:58／T − 2 分 | 08:58／16:58 | 08:28／16:58 |
>
> **2026-11-10 放寬緩衝**（客戶回報 17:07 下班被要求填逾時原因）：準時界線 S+2 分 → **S+10 分**、正常下班帶 E+5 分 → **E+30 分**（與公司預設同寬）。
> 落在緩衝內打卡不記遲到／逾時、不必填原因；上班前的開放仍為 S−30 分（早到本就不需原因）。上下班時刻以員工資料設定的 S／E 為準。
>
> 範圍限制 S ∈ 07:00–12:00、E ∈ 15:00–22:00、E > S（`UserHandler` 擋存，理由是提醒 cron 只涵蓋台北 07:00–21:59；上班須早於 13:00 半天假交接。2026-11-02 由 07:30–09:30 / 16:30–18:30 放寬）。
> 半天假交接（13:00 ±5 分）、日別鎖定等其餘規則與一般同仁相同。
>
> **未套用自訂時段的地方**（仍用公司時段）：登入自動補下班卡（上班 ＋ 9h）、出缺勤報表的應出勤時段 tooltip。
>
> ⚠️ **本檔描述的是現行制度（每日 08:00–17:00、午休 12:00–13:00）。**
> 公司已確認導入《勞基法》§30-1「四週彈性工時」（09:00–18:00、午休 12:30–13:30、個人排例假／休假日），
> 規格見 [flexible-work-hours.md](flexible-work-hours.md) —— **程式已全部實作，但制度尚未切換**
> （`SystemSetting.FlexibleWorkStartDate` 為 null 時行為與本檔完全一致）。

> 打卡 UI 在 `Admin/src/app/features/dashboard/pages/dashboard/`（即時時鐘 + GPS）；
> 後端在 `Api/Handlers/AttendanceHandler.cs`。
> 打卡「提醒推播」是另一件事，見 [attendance-reminder.md](attendance-reminder.md)。

---

## 四個打卡動作的前置條件

> 四個動作皆須**帶 GPS + 有效挑戰碼**（2026-10 起），見下節〈防機器人打卡〉。

| 動作 | 端點 | 前置條件 |
|---|---|---|
| 上班打卡 | `POST /attendances/clock-in` | 今日尚未打上班卡；**當下不在已核准請假時段內**；**當日有請假時，不得晚於應出勤時段訖點**（全日請假則整天不開放，見下方） |
| 下班打卡 | `POST /attendances/clock-out` | 已打上班卡、尚未打下班卡；**當下不在已核准請假時段內**；**須同時帶專案工時佔比 `projectAllocations`**（2026-10，新舊制皆必填：至少 1 個專案、合計 100%，驗證失敗整筆下班卡不成立；當天可用 `PUT /attendances/today/project-allocations` 修改，隔天鎖定。規則見 [project-work-hours.md](project-work-hours.md)） |
| 加班開始 | `POST /attendances/overtime-start` | 今日尚未打加班開始卡；須帶**屬於自己**且日期為今日的 `approved` 加班申請單；**一般上班日須先打下班卡，休假日免下班卡**（見下節）。不受請假時段阻擋 |
| 加班結束 | `POST /attendances/overtime-end` | 已打加班開始卡、尚未打加班結束卡。不受請假時段阻擋。**跨日加班**：隔天 06:00 前、今天沒有未結束的加班時，改接**前一天**未結束的那筆（見〈加班給付依實際打卡結算〉） |

**請假時段阻擋**：`AttendanceHandler.EnsureNotOnLeaveAsync` 以半開區間 `[StartDate, EndDate)` 判定，
只套用在上下班打卡；訊息會帶出假別與時段。**加班打卡刻意不套用** —— 請假中仍可能被要求加班。

**請假結束後不得補打上班卡（2026-10-19）**：上述判定只看「此刻」，全日請假 08:00–17:00 到了 20:30
已不在任何假單內而被放行。上班打卡另以 `ComputeClockInNotAfter` 擋下：當日有已核准請假時，
上班卡最晚只能打到 `ExpectedWorkWindow` 的訖點（已避開請假；例：下午請假 → 12:00 / 12:30），
整天被請假蓋滿則全天不開放。無請假的日子不設限（維持既有行為）。`GET /attendances/today` 以
`clockInNotAfter` 帶回同一時間點，前端打卡頁據此停用上班打卡鈕。下班 / 加班打卡不受影響。

**銷假的影響（2026-08 新增）**：判定另加「該日無已核准銷假」條件 —— 已核准銷假的日子不再阻擋打卡，
支援挖空中間日的部分銷假。**銷假送簽期間仍會阻擋**（父單維持 `approved`，核准後才放行），
見 [leave-rules.md §銷假規則](leave-rules.md#銷假規則2026-08-新增)。同一條件亦套用於休假日免下班卡判定
（`GetLeavesOnDateAsync`）、出缺勤報表的請假合併（見下節）、以及打卡提醒的請假排除。
SQL 端的判定片段收斂於 `LeaveRevocationService.NotRevokedClause`，EF 端為 `GetApprovedRevokedDatesAsync`。

---

## 防機器人打卡（2026-10 hotfix）

### 問題
正式站發現有人以**排程腳本**打卡：每天固定 09:00:03～05、18:01:02～05，取得登入憑證後**不到 1 秒**就完成打卡、
且完全不送 GPS（連放公假當天 09:00:03 都照樣登入）。打卡時間取自伺服器 `Clock.Now` 無法偽造，
但打卡 API 只要持有效 JWT 就能呼叫，GPS 又是前端自行回報、可以不送。
診斷腳本：[Api/Data/Scripts/17-diagnose-automated-clock-punching.sql](../../Api/Data/Scripts/17-diagnose-automated-clock-punching.sql)（唯讀）。

### 規則（四個本人打卡動作共用，單一真相 `Api/Services/AttendancePunchGuard.cs`）
1. **強制 GPS**（2026-11 依公司政策恢復必填）：座標缺漏、超出範圍或為 (0,0) 一律以 `no_gps` 擋下，畫面顯示紅字「無法取得定位，未完成打卡」
   並說明如何開啟定位權限。前端取定位會先要高精度（8 秒），失敗再降級一次（不要求高精度、接受 5 分鐘內快取位置，改用 Wi-Fi／基地台定位），
   使用者拒絕授權時不重試。
   **歷程**：2026-10 hotfix 首度強制 → 2026-10-11 改為選填（地下室等收不到定位處的同仁會完全無法打卡）→ 2026-11 恢復必填。
   選填期間（10/11–11 月初）約 29% 的成功打卡沒有座標，且集中在少數人每次都取不到（多為拒絕定位權限或工作地點收不到訊號），
   恢復必填前須先請這些同仁開啟定位權限，否則會整天打不了卡。
2. **一次性打卡挑戰碼**：送出前須先 `POST /attendances/clock-challenge { action }` 取碼，
   碼以 HMAC（由 `Jwt:Secret` 衍生的專用金鑰）簽章綁定「使用者 + 動作 + 簽發時間 + nonce」：
   - 簽發後**至少 3 秒**（`MinAgeMs`）才能使用 —— 擋掉「取碼後立刻打卡」；
   - **5 分鐘**（`MaxAgeMs`）內有效；
   - **只能成功使用一次**（`AttendancePunchLogs.ChallengeNonce` 的 filtered unique index + 送出前查重）；
   - 拿 A 動作的碼打 B 動作、或拿別人的碼 → 一律無效。
   前端按下打卡時「取 GPS」與「取碼」並行，不足 3 秒自動補等（多留 300ms 緩衝），使用者只會看到約 3 秒的處理中。
3. **Cloudflare Turnstile 人機驗證**（2026-10 新增，`Services/TurnstileVerifier.cs`）：前端在打卡時以 widget 取得一次性 token
   （`action` ＝ 打卡動作），後端向 Cloudflare siteverify 驗證，並比對回應的 `action` 與 `hostname`（白名單 `Turnstile:AllowedHostnames`）。
   依 App Setting `Turnstile:Mode`：
   - `off`（預設；未設定或 `Turnstile:SecretKey` 為空時強制 off）：不驗證，結果記 `skipped`；
   - `log`（上線觀察期）：驗證並記錄結果，**一律放行**；
   - `enforce`：沒帶 token（`missing`）或驗證失敗（`failed`）→ 400「人機驗證失敗，請重新整理頁面後再試。」
   - **Cloudflare 連不到 / 逾時（`unavailable`）一律放行並記錄（fail-open）**：不能因外部服務故障讓全公司打不了卡，其餘關卡仍有效。
   Widget 為 `appearance: 'interaction-only'`，平常看不到；Cloudflare 起疑時才在打卡按鈕下方浮出勾選框。
   前端取不到 token（script 被擋、逾時）不在前端擋，送出時不帶 token，交由後端模式決定。
   Cloudflare 官方測試 secret（`1x…` 一律通過 / `2x…` 一律失敗）回應不帶 action、hostname 固定 example.com，
   故僅在設定值為測試 secret 時跳過兩項比對（本機開發用）。
4. **嘗試紀錄** `AttendancePunchLogs`：成功與被擋下的每一次嘗試都留一列（動作 / 時間 / 結果 / 擋下原因 /
   GPS / 精度 / IP / User-Agent / 挑戰碼停留毫秒 / Turnstile 結果 / 回給使用者的訊息 `BlockMessage`）。被擋下時先寫紀錄再丟 400；成功時與打卡紀錄同一次 SaveChanges。
   **通過四道關卡後才被業務檢查擋下的嘗試也留一列**（2026-11）：原因代碼 `business_rule`、`BlockMessage` ＝當下回給使用者的訊息
   （例「請填寫逾時原因」「工時佔比合計須為 100%」「今日已打下班卡」），非預期錯誤（500）記 `server_error`；兩者皆 `Succeeded=0`、挑戰碼不視為已使用。
   做法：`AttendanceHandler.WithPunchRejectionLogAsync` 包住四個打卡動作，失敗時呼叫 `AttendancePunchGuard.RecordRejectionAsync`
   （先 `ChangeTracker.Clear()` 丟掉未落地的變更，再單獨寫入這一筆；紀錄寫不進去不得蓋掉原錯誤）。
   起因：2026-11-11 有同仁回報「下班打卡已完成」但隔天被系統補卡，當時這類嘗試完全不留痕跡，查不出是沒送出、還是送出後被哪條規則擋下。
   ⚠ **查無任何嘗試紀錄＝請求沒有送達伺服器**（前端取不到定位即不送出、或送出前就離開頁面）。
5. **打卡處理中 / 未完成遮罩**（2026-11，前端）：按下打卡到真正送出要 4–12 秒（定位＋挑戰碼最短停留），這段期間以全畫面遮罩明講
   「看到『○○成功』前，請勿關閉或離開此頁面」；失敗（含取不到定位）時遮罩改顯示「○○未完成」＋原因，**須按「我知道了」才關閉**
   （原本只有 3 秒的 toast，容易沒看到）。成功才收掉遮罩，由今日卡片與成功 toast 接手。見 [frontend-design.md §8.4.3](../frontend-design.md)。

擋下原因代碼：`no_gps` / `turnstile_missing` / `turnstile_failed` / `challenge_missing` / `challenge_invalid` / `too_fast` / `challenge_expired` / `challenge_reused` / `business_rule` / `server_error`（後兩者 2026-11 新增，見上方第 4 點）。
`TurnstileResult`：`ok` / `missing` / `failed` / `unavailable` / `skipped`（GPS 未過即被擋者為 null）。

### Turnstile 上線步驟
1. Cloudflare 後台建 Managed widget，Hostnames 列入正式 / 測試網域與兩個 SWA 預設網域。
2. Site Key（公開）寫在 `environment.prod.ts` / `environment.staging.ts` 的 `turnstileSiteKey`；本機用官方測試 key `1x00000000000000000000AA`。
3. 兩個 Function App 設 `Turnstile__SecretKey` / `Turnstile__Mode=log` / `Turnstile__AllowedHostnames`。
4. 觀察一週：`SELECT TurnstileResult, COUNT(*) FROM AttendancePunchLogs WHERE AttemptedAt >= … GROUP BY TurnstileResult`，
   正常員工應幾乎都是 `ok`；確認無誤判再改 `enforce`。
   ⚠ log 模式下，通過守門但被後續業務規則擋下的嘗試不會落地（見第 4 點），統計只涵蓋「被守門擋下」與「打卡成功」兩類。

打卡頁「定位資訊」卡片底部常駐隱私說明（2026-10）：「系統僅於您『主動點擊打卡』瞬間記錄位置，不會進行背景追蹤或記錄其他時間的行蹤。」
與實作一致——前端只在按下打卡時呼叫一次 `getCurrentPosition`，沒有 `watchPosition` 或背景定位。

### 不受影響
系統自動補卡（`AttendanceAutoClockService`）與管理者修改（`PUT/PATCH /attendances/{id}`）不經此流程。

### 限制（刻意取捨）
GPS 與挑戰碼只是「提高門檻 + 留證據」：**改寫過的腳本仍可模仿取碼、等 3 秒、偽造座標**。
Turnstile（enforce 後）要求真的跑過 Cloudflare 的瀏覽器挑戰，腳本成本大幅提高，但**擋不住把手機交給同事代打**；
若仍有濫用，下一步是生物辨識（passkey 裝置綁定）。
IP 取自 `X-Forwarded-For` 第一段，僅供稽核、**不可作為授權依據**（標頭可偽造）。

---

## 休假日加班免下班卡（2026-07 新增）

### 問題

員工全日請假 → 上下班打卡被請假時段擋掉 → 永遠沒有 `ClockOutTime` →
加班開始因「須先打下班卡」而永遠 disabled。主管臨時要求加班且加班單已核准也打不了卡。
國定假日 / 週末（本來就不打上下班卡）有同樣問題。

### 規則

當日有**已核准且屬於自己**的加班申請單、且尚未打過加班開始時：

- **休假日** → 免下班卡即可打「加班開始」；今日無打卡紀錄時直接建立「只含加班時間」的 `AttendanceRecord`
- **一般上班日** → 維持原規則（須先打下班卡），避免在正常工時內就打加班卡導致時數失真。**2026-10 第二輪另加時間下限**：加班開始卡須 ≥ max(實際下班卡, 當日應下班時間〔`ExpectedWorkWindow`，避開請假〕)，休假日 / 全日請假免；門檻由 `AttendanceHandler.ComputeOvertimeNotBefore` 算出，`GET /attendances/today` 回 `canStartOvertimeNow` / `overtimeStartNotBefore` 供前端停用按鈕與提示。結算時並扣掉與正常上班時段重疊的部分（僅工作日）

### 「休假日」定義（兩者任一成立）

| 條件 | 判定方式 |
|---|---|
| (a) 行事曆休假日 | `CalendarDay.IsHoliday = true`；該年度行事曆**無資料**時退回「週六 / 週日」判定 |
| (b) 當日全日請假 | 已核准請假把**該日適用時段**整天蓋滿（`ExpectedWorkWindow` 算出免出勤；舊制 08:00–17:00、新制 09:00–18:00，含跨午休正規化） |

> **四週彈性工時切換後（自切換日起，2026-11-05 修正）(a) 改看個人日別**：當日**不允許打上下班卡**
> （`ClockDayPolicy.AllowsClockInOut`＝false：個人排定的休假日 / 例假日、非活動日預定人力的國定假日）即免下班卡；
> 個人排定為上班日（含排在週末者）則不免。原本新制仍只看公司行事曆 → 排在平日的休假日被要求先打下班卡、
> 新制卻又鎖住上下班打卡，**已核准的加班單也打不了加班卡**。例假日的加班仍另由 `ClockDayPolicy.AllowsOvertime` 擋下。
> 切換日前維持下方行事曆判定。

(a) 沿用 `Api/Common/WorkCalendarHelper.IsHolidayAsync` —— 與請假日計算共用「有行事曆用 `IsHoliday`、
沒資料退回六日」的同一份規則，不另外寫一份。

> **彈性休假日（原「補假」，2026-09）對打卡完全不變**：它仍是 `IsHoliday = 1`，故仍符合 (a)、仍免下班卡。
> 單日版 `IsHolidayAsync` **只有出勤語意、不吃 `CalendarScope`**；只有**請假日計算**才把它視為可請假日
> （見 [leave-rules.md §彈性休假日](leave-rules.md#彈性休假日2026-09-新增)）。

> **排班制員工（`User.IsShiftWorker = true`，2026-08 新增）恆不符合 (a)**：六日與國定假日對其而言都是工作日，
> 故**沒有「休假日免下班卡」的放寬**，週六打「加班開始」前仍須先打下班卡。旗標以**打卡者本人**解析。
> 條件 (b) 全日請假的豁免不受影響。詳見 [leave-rules.md §排班制員工不扣假日](leave-rules.md#排班制員工不扣假日2026-08-新增)。

(b) 兩段各需被**某一張單**完整覆蓋，可由：
- 一張全日單（Day 單位存 `00:00–23:59`、HalfDay 單位存 `08:00–17:00`）滿足，或
- 「上午半天 + 下午半天」兩張單共同滿足

只請半天 → 不成立（仍須正常打下班卡）。時段常數見 `Api/Common/Constants.cs` 的 `WorkdayHours`。

> **半天制假別（年假 / 補休 / 高階主管假）先正規化再判定（2026-11-05）**：這類假單存的是代表時刻
> （2026-10-21 起上午 09:00–13:00、下午 13:00–17:00），不等於實際涵蓋時段。`AttendanceHandler.ToLeaveDays`
> 比照 `LeaveDayExpander` 以「起 < 13:00 ＝含上午、訖 > 13:00 ＝含下午」換成該日時段的上午 / 下午 / 全天。
> 修正前寫死舊制 08–12 / 13–17 且用原始時刻：新制下全天年假（09:00–17:00）與上下午兩張半天假皆判不成全日，
> 加班仍被要求先打下班卡。同一份正規化也套用於「請假日上班卡最晚時間」與「加班開始卡時間下限」
> （例：新制下午請假者上班卡最晚 12:30，原本誤為 18:00）。

> 刻意**不用 `LeaveRequest.Hours >= 8`** 判定：多日請假的 `Hours` 是「天數 × 8」，
> 跨日的 Hour 制請假也可能超過 8 小時卻只涵蓋今天一部分，會誤判。

### 前後端同源

`GET /attendances/today` 回傳 `canOvertimeWithoutClockOut` 旗標，與 `POST /attendances/overtime-start`
的放行判定共用 `AttendanceHandler.CanOvertimeWithoutClockOutAsync`。
**前端不自行重組規則**，只讀旗標決定按鈕 disabled 與提示文案。

### 「只含加班時間」的 AttendanceRecord

休假日加班會產生 `ClockInTime` / `ClockOutTime` 皆為 `NULL`、只有加班起訖的紀錄。已確認：

- 出缺勤報表：對 null 時間輸出空字串，無工時 / 異常欄位 → 正常顯示
- 加班報表：`ActualHours` 由加班起訖計算 → 休假日加班終於有實際時數
- 薪資計算：`PayrollReadService` 不讀 `AttendanceRecords` → 不受影響
- 打卡提醒：只排除 `ClockInTime` / `ClockOutTime` 已有值者 → 行為不變

---

## 登入時自動補卡（漏打的歷史紀錄）

補卡在**登入當下**執行（[AuthHandler.LoginAsync](../../Api/Handlers/AuthHandler.cs)），只處理 `RecordDate < 今天` 的紀錄，
今天的漏打不會被補（當天還有機會自己打）。沒有排程 —— 員工不登入就不會補。

補卡邏輯的單一真相為 [AttendanceAutoClockService](../../Api/Services/AttendanceAutoClockService.cs)
（static、不呼叫 SaveChanges，比照 `LeaveRevocationService`）。

> 補上的下班卡沒有專案工時佔比；2026-10-16 起的補卡日會在同仁**進入系統時強制逐日補填**，見 [project-work-hours.md](project-work-hours.md)。

| 情境 | 撈取條件 | 補上的時間 |
|---|---|---|
| 漏打上班卡 | `ClockInTime IS NULL AND (ClockOutTime IS NOT NULL OR OvertimeStartTime IS NOT NULL)` | **該日應出勤起**（見下方「避開請假時段」） |
| 漏打下班卡 | `ClockInTime IS NOT NULL AND ClockOutTime IS NULL`，**且通過下方〈下班補卡的合理性檢查〉** | **該日上班打卡時間 + 9 小時**（見下表）；新制當日有請假者依 `ClockDayRule` 的應下班時間（2026-12-16：早上請 09:00–11:00、11:00 到 → 18:00；上午半天假 ＋4 小時） |
| ~~漏打加班結束卡~~ | — | **2026-10 已取消**（見下節）。回應欄位 `auto_overtime_end` 保留但恆為 null |

### 不再自動補加班結束卡（2026-10 防灌工時）

原本會把加班結束卡補成「加班開始 ＋ 申請單 `EstimatedHours`」。正式資料 42 張已核准加班單中 12 張是這樣來的
（例：申請 14 小時，10:56 開始 → 隔天 00:56「結束」），14 張根本沒有加班打卡 —— 等於只要填申請單就領得到錢。
現在加班結束卡漏打就**留空**，該單結算時數為 0（見〈加班給付依實際打卡結算〉），由管理者在出缺勤報表補正
（補正時系統自動重算結算時數）。

### 下班補卡的條件（2026-10 防灌工時 → 2026-10-07 放寬）

補下班卡須同時滿足：

1. **該日是該員工的工作日**（`EmployeeWorkdays` / `CalendarScope.Attendance`：排班制看行事曆、切換日起看個人排班；例假 / 休假 / 國定假日不補，防「假日偷打上班卡、靠補卡湊 9 小時」）；
2. **當日並非全日請假**（`ExpectedWorkWindow` 起點為 null 時不補）。

> **2026-10-07 拿掉「上班打卡時間須落在應出勤起點 `[−2h, +3h]`」的合理性檢查**（原常數 `PlausibleClockInEarlyHours` / `PlausibleClockInLateHours` 已刪除）。
> 起因：Charles 10/6 於 14:58 才打上班卡、忘了打下班卡，被該檢查擋下而整天沒有下班時間。
> 把關方式由「不補」改為「**補了，但必須有 HR 看過**」：所有沒打下班卡的列一律在報表標紅字「未打下班卡」，
> HR 編輯填寫原因後轉綠字留存（見下方〈未打下班卡標記〉）。補卡時間仍為「上班 ＋ 9 小時、避開請假時段」（2026-12-16 起新制依當日請假調整），
> 異常時段（如凌晨、下午才到）補出來的時間由 HR 於編輯時一併修正。

不符上述兩條者**不補、留空**，報表同樣標「未打下班卡」。順帶：補卡的應出勤時段傳 `WorkdayHours.For(日期, 切換日)`，
切換日起以 09:00–18:00 判定。
兩者都取自 [Constants.cs](../../Api/Common/Constants.cs) 的 `WorkdayHours`，不在 Handler 內寫死。

**補出來的時間會分別標記 `AttendanceRecord.IsClockInAuto` / `IsClockOutAuto = true`**，
Excel 匯出於時間後加註「（系統補卡）」，以區分本人打卡與系統代打。
出缺勤清單的「上班時間」欄掛 badge「系統補卡」（`bg-warning-subtle`）；**「下班時間」欄改掛「未打下班卡」紅 / 綠標記**（2026-10-07，見下節）。

### 未打下班卡標記（2026-10-07）

「本人沒打下班卡」＝ `IsClockOutAuto = 1`（系統補的），或「有上班卡、無下班卡、且已過當天」（非工作日 / 全日請假，系統不補）。
判定收斂在前端 `attendance-report.ts` 的 `isMissingClockOut()`，畫面 badge 與 Excel 備註共用。

| 狀態 | 條件 | 呈現 |
|---|---|---|
| 待處理 | `Remark` 為空 | 紅字 badge「未打下班卡」（`bg-danger-subtle text-danger`） |
| 已註記 | HR 於編輯 Modal 填寫備註（`Remark` 非空） | 綠字 badge「未打下班卡」（`bg-success-subtle text-success`），下班欄下方顯示「原因：…」 |

- 文字統一「未打下班卡」，只以顏色區分處理狀態；**標記永久保留**（不因填了原因而消失），供日後查核。
- 原因沿用既有 `AttendanceRecord.Remark`，**不新增欄位、無 migration**；編輯 Modal 在此類列的備註標籤旁加註「未打下班卡原因」。
- Excel 備註欄：`未打下班卡（待處理）` / `未打下班卡（已註記原因：…）`。
- 編輯權限沿用 `reports-attendance:write` 與既有限制（不可改自己的、職級須高於對方、部門 scope），每次修改寫 `AttendanceAuditLogs`。

### 加班超時認定（2026-11）

加班給付取「申請時數」與「加班打卡時數」較小者（見〈加班給付依實際打卡結算〉）。打卡時數**超過**申請時數時，
超出的部分原本沒有任何補認管道（已核准的單不能改、同人同日只能一張加班單）。2026-11 起由人事在出缺勤報表登錄：

| 狀態 | 條件 | 加班結束欄的呈現 |
|---|---|---|
| 待處理 | 新制已核准加班單（`SettledHours` 非 null）、起訖齊全，且「可認定時數 > 申請時數」 | 紅字 badge「加班超時 +N 小時」 |
| 已認定 | 人事登錄「認定」 | 綠字 badge「加班超時已認定 N 小時」 |
| 不認定 | 人事登錄「不認定」 | 綠字 badge「加班超時不認定」 |

- **可認定時數**＝min(加班打卡時數〔已扣正常上班時段重疊、捨去到 0.1〕, 當日申請上限〔上班日 4 / 休假日・例假日 12 / 國定假日未排活動者 12（含前 8 小時）〕)。
  由後端 `OvertimeSettlementService.EvaluateExcessAsync` 計算，**人事不能自填時數**；已達當日上限的單不會出現紅字。
- **認定**：`OvertimeRequest.ExtraRecognition = recognized`、`RecognizedHours` = 可認定時數；結算上限由申請時數改為認定時數
  （單一真相 `OvertimeSettlement.ApprovedCap`），結算時數 / 加班費快照 / 補休 lot 隨即重算。認定時重驗每月與每期（三個月）加班上限，
  其他單的累計亦改以認定時數計。
- **不認定**：`ExtraRecognition = rejected`，結算維持申請時數，留下「公司未同意」的紀錄。
- 兩者皆必填**確認主管**（主管的確認在系統外發生，此欄是唯一佐證）與**原因**；可重複處理（改判），每次寫一列
  `AttendanceAuditLog`（內容在 `Note` 欄）。
- **加班起訖之後又被修改**（管理者編輯出缺勤）→ 認定結果整組清空、重新變紅，稽核列 `Note` 記下被清除的原認定。
- 端點 `PATCH /attendances/{id}/overtime-recognition`；權限與限制完全比照出缺勤修改：`reports-attendance:write`、
  不可處理自己的、**職級須嚴格高於對方**（最高階主管的單因此只有 Superadmin 能處理）、部門可見性 scope。
- 不設處理期限；舊單（`SettledHours` 為 null，給付沿用申請時數）不顯示。Excel 備註欄：`加班超時 +N 小時（待認定）` /
  `加班超時已認定 N 小時（確認主管：…；原因：…）` / `加班超時不認定（…）`。
- 加班紀錄報表的「結算時數」因此可能大於「申請時數」（已認定者）。
旗標的清除時機：**只有本人打卡**（`POST /attendances/clock-in` / `clock-out`）。
**2026-10 起管理者修改出缺勤不再清除這兩個旗標** —— 旗標記的是「這個值最初怎麼來的」，
管理者改過另以 `AttendanceRecord.IsManuallyAdjusted` 標示（見〈出缺勤異動紀錄〉），報表兩個 badge（系統補卡、已修正）可並存，
看得出「原本是系統補的、後來被誰改過」。

> 勞檢舉證時，**以 `IsClockInAuto = 0 AND IsClockOutAuto = 0` 的紀錄為準** ——
> 帶旗標者為系統代填，不等於實際出勤時間。

補完後於登入頁跳 toastr warning 列出被補的日期
（`auto_clock_in` / `auto_clock_out` / `auto_overtime_end` 回應欄位）。

**登入路徑的交易邊界**：Refresh Token 與補卡**必須分成兩次 `SaveChangesAsync`**。
補卡是登入的副作用，同帳號併發登入撞 `IX_AttendanceRecords_UserId_RecordDate` 時，
若共用同一次 Save 會讓整個登入回 500、使用者直接登不進來。
`AuthHandler` 因此先存 Refresh Token 再 try/catch 執行補卡，
`DbUpdateException` 一律吞掉（補卡只填空欄、冪等，下次登入自然收斂）。

> **2026-08 變更**：下班補卡時間原本是「該日 `SystemSetting.WorkEndTime`（預設 18:00）」，
> 改為依上班打卡時間推算，並新增 `IsClockOutAuto` 標記。
> 初版依午休界線分流（上午 +9 / 下午 +8），**2026-08-28 起統一為一律 +9**（含午休），
> 避免同一天早班／晚班的補卡工時不一致。
> `WorkStartTime` / `WorkEndTime` 自此**只服務打卡提醒的時點判斷**，不再參與補卡；
> 早到 / 晚到者的工時因此不再被統一壓成 18:00 下班。

**沒打上班卡、也沒打下班卡 / 加班卡的日子完全不會有紀錄** ——
`AttendanceRecord` 只由「上班打卡」或「休假日加班開始」建立，自動補卡也不建新列（見上方界線）。
但**下班提醒推播仍會發送**（提醒只看當日有無 `ClockOutTime`，見 [attendance-reminder.md](attendance-reminder.md)）。
該日在出缺勤報表中一律以**缺勤列**呈現（2026-09 起，見下節）。

---

## 出缺勤報表：打卡 ∪ 請假日 ∪ 缺勤日（2026-08 新增，2026-09 擴充）

### 問題
報表原本以 `AttendanceRecords` 為主表 `LEFT JOIN LeaveRequests`，主表沒有的日子就沒有列。
**全天請假的人不打卡 → 完全不出現在報表**，管理者查不到「今天誰請假」；
只有「有打卡又有請假」（例如上午請假、下午上班）才看得到請假欄。

### 規則
`GET /attendances` 改回傳「打卡紀錄 ∪ 當日請假日」的合併結果，
單一真相為 [AttendanceLeaveMerger](../../Api/Common/AttendanceLeaveMerger.cs)。合併粒度＝**(員工, 日期) 一列**：

| 當日狀況 | `rowKind` | 報表呈現 |
|---|---|---|
| 有打卡 + 有請假 | `clock` | 同一列：打卡時間 + 逐日請假時段 + 當日請假時數 |
| 只有打卡 | `clock` | 原樣 |
| 只有請假、完全沒打卡 | `leave` | **請假虛擬列**（`Id = null`）：上下班留空 + 「請假」badge + 假別時段 + 當日時數，**不可編輯** |
| 工作日既沒打卡也沒請假 | `absent` | **缺勤虛擬列**（`Id = null`）：「缺勤」badge，無法編輯、改以**「補登」**建立打卡紀錄（2026-12，見下節） |

> ⚠️ **請假列與缺勤列同樣 `Id = null`**，前端不可再用 `Id` 判斷是哪一種，一律看 `rowKind`
> （前端 track key 亦因此分成 `a{id}` / `l{userId}_{date}` / `x{userId}_{date}` 三組）。

### 缺勤列（2026-09 新增）

漏打卡的日子原本在報表上根本不存在（沒有列＝管理者看不到＝無從補登），故補上缺勤列。

- **員工母體**＝非超管 + `Status='active'` + **持有 `attendances:write`** + 套用部門可見性 scope
  （[AttendanceReadService.ListClockingEmployeesAsync](../../Api/Services/Dapper/AttendanceReadService.cs)）。
  用權限碼而非只看 `Status`：不打卡的角色（顧問 / 外部人員）本來就不打卡，不該被算成缺勤
- **在職區間**：`HireDate` 之前、`ResignDate` 之後的日子不列（離職當日仍為最後上班日）
- **今天與未來一律不算缺勤**（今天還有機會打卡），上界收在昨天
- **工作日判定**依該員工的 `IsShiftWorker` 走 `WorkCalendarHelper`（**`CalendarScope.Attendance`**：
  彈性休假日仍是休假日，不會冒出缺勤列），行事曆查詢只依兩種旗標各算一次
- **展開上限** `AttendanceLeaveMerger.AbsenceMaxCells`（60,000 ＝ 員工數 × 區間天數）；
  超過即擋件，避免笛卡兒積在記憶體端爆開

### 缺勤補登（2026-12 新增）

缺勤列是推導出來的虛擬列（DB 無紀錄），`PATCH /attendances/{id}` 改不到，整天忘打卡的人原本無處補正。
缺勤列操作欄改掛「補登」鈕，由管理者填寫後建立當日 `AttendanceRecord`（`POST /attendances/backfill`）。

- **權限與對象限制**：完全比照出缺勤修改 —— `reports-attendance:write` ＋ 不可補自己的（Superadmin 除外）＋ 職級須高於對方 ＋ 部門可見範圍。
- **必填**：上班時間、下班時間、補登原因（存入 `Remark`，上限 500 字）。上班須為當天、下班須晚於上班且在隔日 06:00 前。加班時間不在此補，補登後以「編輯」處理。
- **只開放缺勤列**：後端直接以 `AttendanceLeaveMerger` 判定該日是否為 `absent`，不另寫規則；請假 / 颱風假 / 非工作日 / 已有打卡 / 今天與未來一律 400。
- **留痕**：標記 `IsManuallyAdjusted`（「已修正」badge），`AttendanceAuditLogs` 寫一列、`Note` 為「缺勤補登（原無打卡紀錄）」。遲到 / 早退依補登時間判定（同出缺勤修改）。
- 補登後該日視為有出勤；若逢加倍工資日，會依上班打卡計入加發日薪。
- ⚠ 補登**不含專案工時佔比**，也不會要求同仁補填（補填只追 `IsClockOutAuto` 的日子），工時總表該日列「未分配」。

### 逐日請假時段（2026-09 新增）

`leaves[]` 每張假單另帶 `daySegment`（`full` / `am` / `pm` / `partial`）+ `dayStart` / `dayEnd`，
由 [LeaveDayExpander](../../Api/Common/LeaveDayExpander.cs) 的 `LeaveDay` 帶出
（半天 / 小時假的時段編碼在假單起訖的時分上，展開成逐日後那份資訊原本會遺失）。
前端據此呈現「事假 09:00–13:00 (4h)」/「年假(特休假) 上午」/「婚假 全天」，同日多張假單一張一行。

每列另帶 **`expectedStart` / `expectedEnd`（應出勤時段）**，
由 [ExpectedWorkWindow](../../Api/Common/ExpectedWorkWindow.cs) 以 08:00–17:00 扣掉當日請假算出；
`null` ＝當日免出勤（全日請假或休假日）。前端用它顯示 tooltip，並標示
**「未打卡」badge**（有應出勤時段卻沒有上班時間，例如只請半天卻整天沒打卡）。
`LeaveDay.Hours` 與 `dayEnd − dayStart` 不必然等長：半天假恆 4 小時，新制小時假會扣除午休
（09:00–13:00 ＝ 3.5 小時），見 [leave-rules.md](leave-rules.md)。

- **不限全天**：半天請假又完全沒打卡的日子同樣產生請假虛擬列（顯示 4 小時），採 union 語意；
  那天另外半天雖然也沒出勤，但**不另立缺勤列**（會破壞「(員工, 日期) 一列」的合併粒度），改掛「未打卡」badge
- **同日多張假單**（例：上午事假 + 下午特休）合併為**一列**：`leaveHours` 加總、`leaves[]` 保留逐張顆粒度，
  相容欄位 `leaveType` / `leaveStartDate` / `leaveEndDate` 填第一張
- **逐日時數**走 [LeaveDayExpander](../../Api/Common/LeaveDayExpander.cs)（與銷假、請假送單同一份行事曆 + 半天/小時規則），
  非 SQL 端另寫；展開結果會裁切到查詢區間（產假 56 天等可能超出）
- **銷假**：該日已核准銷假即不算請假日，該日虛擬列消失（部分銷假可挖空中間日）
- **假日**：`LeaveDayExpander` 不展開假日 → 國定假日 / 六日不會產生請假虛擬列，缺勤列亦跳過非工作日

### 為什麼不能純 SQL
逐日請假時數必須走 `LeaveDayExpander`（C# 的行事曆判定與半天編碼），SQL 端複製一份必然漂移。
故改為「區間全量載入 → 記憶體合併 → 記憶體切頁」，代價是**查詢區間必須有界**：
未指定起訖時回退近一年，跨度超過 `AttendanceLeaveMerger.MaxRangeDays`（400 天）直接擋件。
前端的月篩選因此不再提供「全部年份 / 全部月份」。

---

## 出差註記（2026-08 新增）

出差在外辦公時 GPS 不在公司屬正常，但清單看不出差異。故打卡頁（`features/dashboard`）在四顆打卡按鈕上方
加一個勾選框「出差（在外辦公）」，出缺勤清單於日期欄掛「出差」badge。

- **粒度＝整天一個旗標**：`AttendanceRecord.IsBusinessTrip`，不分上班卡 / 下班卡
- **四個打卡動作皆帶出**（`ClockActionRequest.IsBusinessTrip`），每次打卡**以送出的值覆寫**當日旗標
- **勾選框初始值來自 `GET /attendances/today`**（`TodayAttendanceDto.IsBusinessTrip`）：
  已標記出差的當日再次打卡不會被誤清；要取消出差就取消勾選後再打下一次卡
- **編輯表單不提供切換**：`UpdateAsync` 刻意不動 `IsBusinessTrip`，出差只由本人打卡時認列
- **純標記、不需出差單、不免除遲到／早退**（2026-10-12）：勾選即接受，只在出缺勤紀錄顯示「出差」badge；遲到／早退照常判定、原因照常必填。
  沿革：2026-10 第二輪曾要求「當日須有已核准出差預支／出差請款」（`ResolveBusinessTripAsync`），因當時勾出差會抹掉遲到／早退＝自助免責；
  但正式站實際使用時同仁未必先送出差單而被 400 擋下，故改為純標記並同時取消豁免（兩者須一起改，只拿掉檢查會重新打開自助免責）
- **請假虛擬列恆為 `false`**（無 `AttendanceRecord`）
- **出差地（2026-12-29）**：勾出差後勾選框下方出現「出差地」輸入框，**勾出差即必填**（上限 100 字），供主管判斷遲到 / 早退是否合理。
  存 `AttendanceRecord.BusinessTripLocation`，由四個打卡動作共用的 `ApplyBusinessTrip` 寫入：有送值就覆寫、
  **未帶欄位（舊版前端快取）沿用當日既有值**，兩者皆空回 400（未帶欄位時訊息提示重新整理頁面）、取消出差則清空；
  初始值同樣由 `GET /attendances/today` 帶回。前端於四個打卡入口先擋（輸入框標紅 + toast），不必填完確認 / 下班視窗才被退回。
  出缺勤清單於「出差」badge 下方顯示「出差地：…」，Excel 備註為「出差（…）」；個人出缺勤同樣顯示。編輯表單同樣不提供修改

---

## 逾 9.5 小時工時提示（2026-08 新增）

出缺勤清單於下班時間欄掛「超過 9.5 小時」badge，供管理者關注工時 / 加班合理性。

- **判定＝下班時間 − 上班時間 > 9.5 小時**（**含午休**，即實際在班跨度）
- **純前端 derived**：不寫 DB、不進 DTO，由 `attendance-report.ts` 的 `computeWorkHours()` / `isLongWorkday()`
  以清單既有的 `clockInTime` / `clockOutTime` 計算；門檻常數 `LONG_WORKDAY_HOURS = 9.5` 為單一真相，
  清單 badge 與 Excel 匯出共用
- **缺任一端或跨度非正值不顯示**（只打上班卡、或人工改到下班早於上班）
- **不影響薪資與加班時數計算**：加班費仍以加班申請單與加班打卡為準

---

## 出缺勤備註（2026-08 新增）

`AttendanceRecord.Remark`（nvarchar(500)），供管理者在出缺勤編輯 Modal 記錄修改原因（例：忘刷卡，經主管確認）。

- 清單不新增備註欄；**例外：「未打下班卡」的列，Remark 視為 HR 填寫的原因，顯示於下班欄下方並決定紅 / 綠標記**（2026-10-07），
  Excel 匯出亦只在這類列帶出 Remark（`未打下班卡（已註記原因：…）`），其餘匯出「備註」欄仍是系統註記
- 走既有的 `PATCH /attendances/{id}`（`UpdateAttendanceRequest.Remark`），受 `reports-attendance:write` 控管
- 空白字串一律正規化為 `null`；超過 500 字回 400
- **編輯 Modal 儲存規則（2026-11-05 修正）**：時分未改動的欄位前端一律送回**原始值（含秒數）**，不以表單 HH:mm 重組 ——
  否則 `09:31:40` 會被截成 `09:31:00`，後端判定時間被改動，只填備註也會標成人工調整、重算遲到 / 早退與加班結算，
  並對歷史值套用時間窗檢查。後端擋存（不可改自己、職級須高於對方、部門 scope、時間窗）的訊息一律以 toastr 顯示，
  原本 error 分支只寫 console，使用者看到的是「按了儲存沒反應」

---

## 打卡權限（2026-08 新增）

在此之前，打卡是系統中唯一完全不受權限控管的模組：`AppRouter.GetRequiredPermission` 對 `["attendances", ..]` 一律回 `null`，任何登入者都能打卡，**也能改任何人的出缺勤紀錄**（`PUT/PATCH /attendances/{id}` 連擁有者比對都沒有，而這會直接影響薪資與加班費）。

### 三個權限碼

| Code | Id | Module | 對象 | 端點 |
|---|---|---|---|---|
| `attendances:read` | 37 | 出勤打卡 | 員工對自己 | `GET /attendances/today`、`GET /me/attendances`（個人出缺勤，2026-11） |
| `attendances:write` | 38 | 出勤打卡 | 員工對自己 | `POST /attendances/clock-in` `clock-out` `overtime-start` `overtime-end` |
| `reports-attendance:write` | 42 | Reports | 管理者對別人 | `PUT/PATCH /attendances/{id}`、`POST /attendances/backfill`（缺勤補登） |

`GET /attendances`（出缺勤報表列表）沿用既有的 `reports-attendance:read`（Id 41），不新增碼。

「員工對自己」與「管理者對別人」刻意分成兩組 —— 共用一組會變成「能打自己的卡＝能改全公司的卡」。規範見 [backend-design.md §3.4](../backend-design.md#34-權限表)。

> **Id 37/38/42 是重用的歷史空號**（37/38 於 2026-03 被 `SyncSeedDataWithDatabase` 刪除，42 原為已刪除的 `reports-leave:read`）。刻意不取 78+，因為 `PermissionHandler.CreateAsync` 以 `max(Id)+1` 配號，78 起可能已被 UI 建立的權限占用；重用低號可免疫撞號。

### 個人出缺勤：員工看自己的紀錄（2026-11）

在此之前，員工只看得到「今天」（打卡頁）；歷史紀錄只有 `GET /attendances`，而它綁 `reports-attendance:read` 且範圍依部門可見性 —— 開給一般同仁會連同部門其他人一起看到，沒有「只看自己」這一檔。

- **入口**：右上角頭像下拉「個人出缺勤」→ `/account/my-attendance`，持 `attendances:read` 才顯示（路由同權限）。
- **資料**：`GET /me/attendances`，對象取 JWT `sub`、無法查別人；與 HR 的出缺勤報表**同一份合併**（打卡 / 請假 / **缺勤** / 颱風假列、遲到早退、系統補卡、出差、超過 9.5 小時），故同仁與 HR 看到的判定一致。
- **唯讀**：無員工下拉、編輯、加班超時認定、Excel 匯出。
- **不顯示 HR 備註**（2026-11-12 決議）：`Remark` 由後端抹除。連帶「未打下班卡」在個人頁無從分辨「待處理 / HR 已註記」，一律以黃色提示呈現並請同仁洽人事；本人打卡時填的遲到 / 早退 / 逾時原因照常顯示。
- **加班超時認定**：只顯示結果（待認定 / 已認定 N 小時 / 不認定），確認主管、原因、登錄人不回傳。
- **缺勤列照顯示**（2026-11-12 決議）：讓同仁自己發現漏打卡、及早補請假。
- 前端與出缺勤報表共用同一個元件（路由 `data.selfMode`），見 [frontend-design.md §9.1](../frontend-design.md)。

### 出缺勤清單的「加班時數」欄（2026-11）

統表與個人出缺勤在「加班結束」之後多一欄「加班時數」（Excel 亦同），由後端 `AttendanceRecordDto.OvertimeHours` 帶回：

| 情況 | 顯示 | `isOvertimeHoursSettled` |
|---|---|---|
| 連結的加班單已核准且已結算（`SettledHours` 非 null） | 結算時數＝加班費 / 補休的給付基準（不超過核准上限，認定後為認定時數），與加班報表一致 | true |
| 其餘（舊制單、無連結加班單、尚未核准） | 加班打卡起訖時數，無條件捨去到 0.1 小時（`OvertimeSettlement.PunchedHours`，未扣正常上班時段） | false |
| 加班起訖缺一 | 空白 | — |

結算時數小於打卡時數時，差額原因見同列的「加班超時」徽章。

#### 「無加班單，不計時數」提示（2026-11-24）

**加班時數只認已核准的加班申請單**（加班費 / 補休 / 加班補休時數總表皆同）；出缺勤上的加班起訖只用來校正已有加班單的結算時數（取申請與打卡兩者較少者）。
主管在出缺勤**補填**加班起訖、當日卻沒有加班單時，這段時間**不會**自動成為加班 —— 原本畫面照樣顯示「N 小時」、看不出沒被計算（客戶石佳品 11/5、11/6、11/11 案例）。

後端 `AttendanceRecordDto.OvertimeRequestStatus`：綁定的加班單或**同人同日**的單（比照 `OvertimeSettlementService.FindForRecordAsync`）已核准 → `approved`；只有簽核中 / 退回修改中 → `pending`；都沒有 → null。前端在有加班起訖且非 `approved` 時：

| 狀態 | 加班時數欄 badge | 編輯 Modal（填了加班起訖時） |
|---|---|---|
| null | 紅「無加班單，不計時數」 | 黃底提示：補填的加班時間不會計入加班費 / 補休，請同仁提出加班申請 |
| pending | 黃「加班單簽核中，尚未計入」 | 黃底提示：核准前不計時數 |

只提示、**不擋存**（主管仍可先補打卡再請同仁補單；事後申請期限見加班申請規則）；Excel 備註同步。統表與個人出缺勤皆顯示。

### 「誰能改」vs「能對誰改」

權限碼只管前者。`AttendanceHandler.UpdateAsync` 另套**部門可見性 scope**（`IProjectAccessResolver`），與 `GET /attendances` 同範圍 —— 讀得到才改得到，跨範圍回 403「您沒有權限修改此員工的出缺勤紀錄。」

### 既有角色的回填

`AddAttendanceClockPermissions` migration 以 raw SQL 回填，**上線後行為與現況完全相同**，差別只在「從此可管理」：

- `attendances:read` / `write` → **所有現有角色**（含 UI 建立的自訂角色，`INSERT … SELECT FROM Roles`）
- `reports-attendance:write` → **只給已擁有 `reports-attendance:read` 的角色**，精準維持「能進報表頁就能編輯」

> ⚠️ **營運 SOP：日後從 UI 新建的角色，預設不會勾到「出勤打卡」模組。** 建新角色時務必手動勾選 `attendances:read` + `attendances:write`，否則該角色的員工隔天無法打卡。（migration 只回填當下已存在的角色。）

> ⚠️ **權限異動不會即時生效**：JWT 的 `permissions` claims 只在 login / refresh 時從 DB 重讀，access token 有效期內（`Jwt__ExpiryMinutes`，預設 60 分）仍是舊的。調整打卡權限後請該員工重新登入。詳見 [authentication.md](../authentication.md)。

### 不受權限影響的兩條路徑

兩者都不經 `AppRouter`，所以沒有 `attendances:write` 的人仍會被影響 —— 已知的語意矛盾，不影響正確性：

- **登入時自動補下班卡**（`AuthHandler`，見上方章節）是伺服器端直寫 DB
- **LINE 打卡提醒**（`AttendanceReminderFunction`）走 TimerTrigger，會照樣推播給已無打卡權限的人

### 禁止修改自己的出缺勤 ＋ 異動紀錄（2026-10 防灌工時）

- `PUT/PATCH /attendances/{id}`：`record.UserId == 呼叫者` 一律 **403**「不可修改自己的出缺勤紀錄」（**Superadmin 除外**，其無打卡紀錄）。**2026-10 第二輪另加**：新填的時間須落在紀錄日當天 ～ 隔日 06:00 前；修改者 `JobTitle.Level` 須嚴格小於被修改者（Superadmin 例外）。
  持有 `reports-attendance:write` 者可以改別人的卡，但不能自己補卡灌工時。前端出缺勤報表對自己的列不顯示編輯鈕（縱深防禦）。
- 另驗證「下班須晚於上班」「加班結束須晚於開始」（過去完全不驗）。前端編輯表單只有時分，訖時間的 HH:mm 不晚於起時間者自動視為**隔天**（跨日加班 / 跨午夜下班）。
- **出缺勤異動紀錄表 `AttendanceAuditLogs`**：每次**實質**修改（值沒變的重複儲存不寫）留一列 —— 修改人（Id + 姓名快照）、時間、
  上班 / 下班 / 加班開始 / 加班結束 / 備註 的修改前後值。只增不改不刪。`ModifiedById` / `OwnerUserId` 刻意**不設 FK**
  （Users → AttendanceRecords → 本表 的 Cascade 會撞 multiple cascade paths；也不必進 `UserHandler` 的 NO_ACTION 清洗清單）。
- `AttendanceRecord` 新增 `IsManuallyAdjusted` / `LastAdjustedById` / `LastAdjustedAt`；報表列帶出 `isManuallyAdjusted` / `adjustedByName` / `adjustedAt`，
  清單掛「已修正」badge（tooltip 顯示修改人與時間），Excel 備註欄註記「管理者已修正（姓名）」。
- 目前**沒有查詢異動紀錄的 API / 畫面**（需補 `GET /attendances/{id}/audit-logs`，屬 AppRouter 範圍，待後續）；資料已在表內可直接查 DB。

### 加班「事後申請」與自動寫入出缺勤（2026-10-19）

加班申請分兩類（`OvertimeRequest.RequestKind`）：

- **正常申請 `normal`（事前）**：流程不變，核准後照常打加班開始 / 結束卡。
- **事後申請 `post_hoc`**：同仁一路忙到很晚才打下班卡、事後才送單，加班卡根本打不了（開始卡須在下班卡之後、加班單須先核准）→ 結算 0。事後申請讓同仁在已打下班卡後，於**加班日後一個工作日內**送單並自填實際起訖；**終局核准時系統自動把起訖寫入當日出缺勤的加班開始 / 結束欄並結算**，不必再請 HR 手改。

送件條件（Create / Update / Submit 皆驗，`OvertimeRequestGuard.EnsurePostHocAsync`）：

1. **須於加班日後一個工作日 23:59:59 前提出**（2026-10-19 依客戶規則改，原為「今天或昨天」）：截止日＝加班日之後第一個**公司工作日**（`WorkCalendarHelper.NextCompanyWorkingDayAsync`，行事曆 `IsHoliday` 優先、含國定假日 / 彈性休假日，未匯入年度退回六日；**不看個人排班**）。例：10/19（一）加班 → 10/20 前；週五或六日加班 → 下週一前；遇國定假日 / 連假順延至假後第一個工作日。加班日不可晚於今天；以 `Clock.Today` 判定，草稿放到逾期再送簽會被擋。事後申請**不套**一般加班單的 7 天補登期限（長假後第一個工作日可能超過 7 天）。`post-hoc-context` 回 `deadline` 供表單顯示，日期選擇器放寬到 14 天前、可否申請以後端判定為準。
2. 當日 `AttendanceRecord` 存在、`ClockOutTime` 非空且 `IsClockOutAuto = false`（**須親自打下班卡**，系統補卡不算）。**例外：該員當日非上班日**（`ResolveDayTypeAsync` ≠ `work`：休假日 / 國定假日 / 舊制行事曆假日，2026-11-05）**不要求出缺勤紀錄與下班卡** —— 休假日加班本來就不打上下班卡，原規則會把這類補申請整批擋掉。**上班日但當日已有全天已核准請假（不分有薪 / 無薪，上下午兩張半天假亦算，`OvertimeRequestGuard.HasFullDayLeaveAsync`，2026-12）同樣免**——沒有上下班卡可打；結算仍扣除正常上班時段重疊（第 5 點），只計下班後時段，不與請假重複給付。
3. 當日尚無加班打卡（`OvertimeStartTime` / `OvertimeEndTime` 皆空）；已有者走正常申請或由 HR 補正。
4. 實際起訖必填；訖 > 起；起 ≥ 加班日 00:00；訖 < 隔日 06:00（`OvertimeSettlementService.CrossDayEndCutoffHour`）；**訖 ≤ 現在**（2026-10-19 補：不可申報尚未發生的時段，否則當天提早下班即可預報當晚加班、核准當下就寫入出缺勤並結算；前端同步擋送出）。
5. 專案時數合計（`EstimatedHours`）≤「起訖時數扣除與正常上班時段重疊」（`ComputeSettled` / `RegularWindowFor`，捨去到 0.1 小時）。
6. 既有送件規則照套：同人同日一張、例假日不可申請、每月上限、假日活動互斥、單日 4h / 12h 上限。

終局核准時（單筆、批次、Superadmin 自動核准、全自審自動核准同一條路徑，`PostHocOvertimeService`）：

- 寫入 `OvertimeStartTime` / `OvertimeEndTime` ＝ 申請單 `ActualStartTime` / `ActualEndTime`、綁 `OvertimeRequestId`、標 `IsManuallyAdjusted`。**上班卡 / 下班卡一律不動**。
- 當日**無出缺勤紀錄**（僅休假日可能）→ 建立只含加班時間的紀錄（比照休假日打加班開始卡）。
- 寫一筆 `AttendanceAuditLog`，修改人為核准者、`ModifiedByName` ＝ `系統（事後加班核准 {單號}）`。
- 以起訖直接結算 `SettledHours`（再同步加班費快照與補休 lot）。
- 核准當下若該日已出現（非本單的）加班打卡 → 400，請 HR 處理後再核准。舊「補加班」回填單沒有起訖，核准時**不**自動寫入（維持原狀）。
- 退回 / 拒絕：出缺勤不變（本來就還沒寫）。
- 打卡端：事後申請單不可用於 `overtime-start`，打卡頁當日已核准加班單下拉也不列。

已知取捨 / 風險（請勿「修正」）：

- **起訖自由填寫、與下班卡不比對**，等於放寬 10 月的防灌工時 —— 時數真實性**完全靠審核者把關**；出缺勤稽核紀錄可事後追查。
- 下班卡可能落在加班時段內（例：下班卡 18:30、加班填 18:00–22:00），這是預期且**刻意不調整**：結算只扣「正常上班時段」重疊、薪資不讀下班卡，**不影響給付金額**。
- 出缺勤報表列帶 `overtimeRequestKind`，前端據此在加班欄加註「事後申請」以解釋上述重疊。

### 加班給付依實際打卡結算（2026-10 防灌工時）

加班費、補休時數**不再信任申請單的預估時數**，改依實際加班打卡結算。核心欄位 `OvertimeRequest.SettledHours`（`decimal?`）：

- **null ＝ 舊單**：給付基準沿用 `EstimatedHours`。本系統薪資即時重算、沒有月結快照，舊單若套新規則＝改寫歷史月份薪資，
  故既有列**永遠維持 null**（migration 不可 backfill、不設預設值）。
- **新單於建立時設為 0**；上線前建立、尚未送簽的草稿 / 退回單於「送簽」時併入新制（`SettledHours ??= 0`，它們沒有給付歷史）；
  已在簽核中（pending）的舊單維持 null。
- 結算公式（`OvertimeSettlement.ComputeSettled`）：`min(核准的 EstimatedHours, 加班結束 − 加班開始)`，**無條件捨去到 0.1 小時**；
  缺起或訖、訖 ≤ 起 → 0。以 DateTime 直接相減，跨日不受日期邊界影響。
- **給付基準時數單一真相** `OvertimeSettlement.BillableHours(ot) = SettledHours ?? EstimatedHours`（SQL 為 `ISNULL(SettledHours, EstimatedHours)`），消費點：
  加班費快照（`OvertimeCompensationService.ApplyAsync`，**已核准**才用結算時數，送簽中的級距顯示快照仍用申請時數）、
  補休 lot（`CompensatoryLotService.ApplyAsync`）、切換前補休餘額（`LeaveRequestHandler.ComputeCompensatoryAsync`）、
  加班補休時數總表（`CompensatoryReportReadService`）、薪資「國定假日出勤加倍工資」的加班單來源（`SettledHours > 0` 才算出勤一天）。
  通知摘要、清單的申請時數欄、單日 / 每月上限擋件仍用申請時數。
- **重算時機**（皆冪等，`OvertimeSettlementService`）：① 終局核准（`OvertimeCompensationService.ApplyAsync` 內建，`ApprovalTaskHandler` 呼叫點不變）；
  ② 打加班結束卡；③ 管理者修改出缺勤的加班起訖（`PUT/PATCH /attendances/{id}`，找不到綁定單時以「同人同日唯一一張已核准新制單」比對並順手綁定）。
  只在單子已核准時寫入快照 / lot。
- **跨日加班**：紀錄的 `RecordDate` 是加班開始那天；結束卡過午夜後，隔天 06:00 前（`OvertimeSettlementService.CrossDayEndCutoffHour`）
  `GET /attendances/today` 會回傳前一天未結束的加班紀錄、`overtime-end` 接到該筆，結算照樣算。過了 06:00 未補打 → 留空、結算 0，管理者補正。
- ⚠ 營運影響：**員工忘了打加班結束卡 ＝ 該單拿不到加班費 / 補休**，須先公告；補正走出缺勤編輯（受「不可改自己」限制，需主管 / 人事代改）。
  補登過去日期的加班單（日期 < 今天）無法打卡（加班開始限當日單），只能由管理者補正出缺勤紀錄後結算。

---

## 跨業務關聯

- **請假時段與假別規則** → [leave-rules.md](leave-rules.md)
- **加班申請走簽核流程** → [approval-flow.md](approval-flow.md)、[application-forms.md](application-forms.md)
- **打卡提醒推播** → [attendance-reminder.md](attendance-reminder.md)
- **端點清單** → [api-routes.md §出勤打卡](../api-routes.md#出勤打卡)

## 天然災害停班（颱風假）（2026-10-23）

停班時段內**仍可打卡**（照平日計薪），不判遲到（全天／上午停班）、不判早退／逾時（全天／下午停班）；出缺勤報表不產生缺勤列，停班時段不標「未打卡」，本人工作日遇停班且無打卡無請假者產生 `rowKind = disaster` 虛擬列（Id = null）；登入自動補卡因應出勤時段被扣除而不補。與四週彈性工時切換日無關。詳見 [disaster-day-off.md](disaster-day-off.md)。
