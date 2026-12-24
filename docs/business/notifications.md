# 通知系統清單

本文件為系統所有 **Email** 與 **LINE** 通知的單一真相來源。涵蓋簽核流程通知、財務通知、帳號通知、薪資明細與打卡提醒。

> 修改任何通知行為時，**必須同步更新此文件**。

## 非正式環境的訊息標記（2026-09 新增）

**LINE 與 Email 共用同一個設定鍵** `App:EnvironmentLabel`
（Azure App Setting `App__EnvironmentLabel`），正式站**不設此值**故輸出完全不變。
單一真相為 [`Api/Common/Constants.cs` 的 `EnvironmentLabel`](../../Api/Common/Constants.cs)。

> ⚠️ 拆成兩個設定鍵的必然結果是有人只設了一邊，症狀是「LINE 標了、Email 沒標」
> 而且**不會有任何錯誤**。一個概念就給一個鍵。

| 通道 | 套用位置 | 為什麼兩個位置都要 |
|---|---|---|
| LINE | `altText` | 手機通知列與聊天列表看到的是這個 |
| LINE | bubble header 第一行 | 點開訊息後看到的是這個 |
| Email | 主旨前綴 | 信箱列表看到的是這個 |
| Email | 內文頂端橫幅 | 轉寄或列印出來時看到的是這個 |

只加其中一個會出現「列表看得出是測試、點開卻看不出來」的半吊子狀態。

兩個實作點都是該通道的**唯一收斂點**，故日後新增訊息模板自動涵蓋：

- LINE → [`LineFlexMessageBuilder.BuildBubble`](../../Api/Services/LineFlexMessageBuilder.cs)（11 種模板全部走它，已逐一確認）
- Email → [`EmailService.SendAsync`](../../Api/Services/EmailService.cs)（14 個寄信點全部走它）

兩個類別都是 static / 無 DI，故由 `Program.cs` 於啟動時設定一次（composition root）。

**為什麼需要**：測試站與正式站送的是同一批真實員工看得懂的訊息，收件人手機／信箱上
完全分不出哪一則是測試 —— 2026-09 曾因此讓 29 位同仁各收到 2 則測試 LINE 推播而
無從判斷真偽，且**訊息送出後收不回來**。

> ⚠️ **不要以為關掉通知開關就安全了**：`SystemSetting.ApprovalEmailEnabled` /
> `ApprovalLineEnabled` **只管簽核通知**。以下路徑完全不受它們管制，關了照送：
> | 路徑 | 通道 |
> |---|---|
> | 帳號通知信（`UserHandler`） | Email |
> | 薪資明細信（`PayrollHandler`） | Email |
> | 打卡提醒（`AttendanceReminderFunction`） | LINE |
> | 撥款提醒（`PaymentReminderFunction`） | LINE + Email |
> | 排班提醒（`ShiftScheduleReminderFunction`） | LINE |
>
> 環境標記是唯一能涵蓋全部路徑的機制。

現值：測試站 `【測試站｜此為測試訊息】`；正式站未設定。

---

## 1. 概述

### 共用基礎服務

| 用途 | 服務 | 介面 |
|------|------|------|
| Email 寄送 | `Api/Services/EmailService.cs` | `IEmailService.SendAsync(to, subject, htmlBody)` |
| LINE 推播 | `Api/Services/LineService.cs` | `ILineService.PushMessageAsync(userId, message)` |
| LINE Flex Message 模板 | `Api/Services/LineFlexMessageBuilder.cs` | 9 個 `Build*Message` static 方法 |
| 簽核通知協調 | `Api/Services/ApprovalNotificationService.cs` | `IApprovalNotificationService` (8 個 method) |
| 打卡提醒 | `Api/Services/AttendanceReminderService.cs` | `IAttendanceReminderService` |

### 失敗策略

- **Email**：直接呼叫 SMTP（同步）。失敗以 `LogWarning` 紀錄，不影響業務流程。
- **LINE**：失敗以 `LogWarning`/`LogError` 紀錄；`PushResult.ErrorCategory` 分類「未加好友」/「已封鎖」/「其他」。Email 與 LINE 失敗互不影響。

### 站內鈴鐺（即時輪詢 + Toast）

除 Email / LINE 外，前端右上角鈴鐺提供**站內準即時通知**：

- **資料來源**：`GET /me/notification-counts` 回 `{approvals, myRequests, recentApprovals, shiftAdjustments}`。
- **班表異動（2026-09-29 新增）**：`shiftAdjustments` ＝ 主管的活動日覆蓋了本人例假／休假（系統已改上班日並自動補排）、
  尚未按「我知道了」的筆數，**與其他兩段不同，這段有「已讀」資料表** `ShiftScheduleAdjustment.AcknowledgedAt`。
  dropdown 顯示「班表異動 → 活動日調整了我的班表」並導向個人排班頁（頁首提示卡列出改了什麼，按「我知道了」呼叫
  `POST /shift-schedules/adjustments/ack`）；筆數增加時跳 warning toast「主管排定的活動日調整了您的班表」。不發 LINE / Email。
- **輪詢**：前端 `NotificationService.startPolling()`（由 `MainLayout` 啟停）每 **60 秒**呼叫一次更新 signal；鈴鐺紅點與 dropdown 明細同步更新（Angular signal 精準更新，**畫面不刷新**）。分頁切到背景（`document.hidden`）時**暫停發送**以省 Azure Functions 請求，切回前景立即補抓一次。
- **Toast（ngx-toastr）**：比對基準後跳出兩種提示：
  - **待我簽核增加** → `您有 N 件新的待簽核`（純前端比對 `approvals` 總和增量，零後端依賴）。
  - **我的單被核准** → `您有 N 件申請已核准`。因 `myRequests`（pending/returned）偵測不到核准（核准是離開 pending），後端 `recentApprovals` 額外回傳「最近 10 分鐘內被核准的我的單」`[{type, id, approvedAt}]`（`NotificationReadService.GetRecentApprovedMyRequestsAsync`：9 種父表 `ApprovalStatus='approved'` JOIN 多型 `ApprovalRecords` 取核准時間）。前端以 `localStorage` 記錄最後已提示 `approvedAt` 去重，**後端無狀態、無「已讀」資料表**。
- **首次** refresh 只設基準不跳 toast，避免登入瞬間洗版。

> 涉及檔案：`Admin/.../notifications/services/notification.service.ts`、`Admin/.../layout/main-layout/main-layout.ts`、`Api/Handlers/NotificationHandler.cs`、`Api/Services/Dapper/NotificationReadService.cs`、`Api/Models/Dtos/NotificationDtos.cs`。

---

## 2. 系統開關

於 `SystemSettings` 提供兩個全域開關（PATCH `/settings`），預設皆為 `true`：

| 欄位 | 預設 | 控制範圍 |
|------|:----:|---------|
| `ApprovalEmailEnabled` | `true` | 簽核流程相關 8 種 Email（待審核 / 結果 / 撥款 / 退款 / 財務） |
| `ApprovalLineEnabled` | `true` | 簽核流程相關 8 種 LINE 推播（範圍同上） |

**不受開關影響**（永遠寄送）：
- 帳號通知（`UserHandler.SendCredentialsAsync`）
- 薪資明細（`PayrollHandler.SendSlipsAsync`）
- 打卡提醒 LINE 推播（`AttendanceReminderService`）

設定位置：前端 `/admin/settings` → 「通知設定」卡片。

實作位置：`ApprovalNotificationService.ReadNotificationFlagsAsync()`，每個 `Notify*Async` 方法開頭讀取一次後分別守衛 Email / LINE 呼叫。

---

## 3. Email 通知清單（共 9 種）

### 3.1 簽核流程通知（7 種，由 `ApprovalNotificationService` 提供）

| # | Method | 主旨範本 | 收件人 | 觸發時機 | 主要呼叫位置 |
|---|--------|---------|--------|---------|------------|
| 1 | `NotifyReviewersAsync` | `[待審核] {label} #{id} — {申請人}` | 該步驟所有符合條件的審核者（依 JobTitle / Department / DirectSupervisor） | 申請送出 / 前一步核准後 | `ApprovalTaskHandler.cs` 通知下一步、各 Handler 的 `Submit*Async` |
| 2 | `NotifyApplicantAsync` | `[已核准/已退回/已拒絕/已作廢] 您的{label} #{id} {tag}`；**追加預支**時 `{label}` 後加註批次 —— `您的預支申請（第 2 次追加） #12 已拒絕`，拒絕另加「原預支單維持核准」 | 申請人 | 審核動作後（approved / returned / rejected）；**作廢後（voided，2026-12，原因欄改稱「作廢原因」，由 `ApprovalTaskHandler.VoidAsync` 觸發）** | `ApprovalTaskHandler.cs` 「最終核准」「退回」「拒絕」分支；批次文案由 `contextLabel` 參數帶入（`roundNo > 1` 時才有值） |
| 3 | `NotifySpecificReviewerAsync` | `[待審核] {label} #{id} — {申請人}（指定 / 升級 / 代理 審核）` | 指定 / 升級 / 代理審核者 | 升級觸發、指定審核流程啟動、下一位指定審核者 | 各 Handler `Submit*Async`、`ApprovalTaskHandler.cs` (designated 自動代簽 while-loop) |
| 4 | `NotifyApplicantPaidAsync` | `[已撥款] 您的{label} #{id} 已撥款 — {amount} 元（第 N/M 期）` | 申請人 | **每筆 installment** 的 PaidAt 從 null → 有值，**或已撥款列的實際撥款日被財務更正（2026-10-21，照發一次、內容為新日期）**（分期撥款情境下每筆推一次，標題附「第 N/M 期」）；無分期時退化為單筆通知 | `PaymentRequestHandler` / `AdvanceRequestHandler` / `TravelRequestHandler` / `TravelPaymentRequestHandler` 的 `UpsertInstallmentsAsync` |
| 5 | `NotifyApplicantRefundedAsync` | `[已退款] 您的{label} #{id} 退款已匯款 — {amount} 元` | 申請人 | 財務設定 RefundedAt 從 null → 有值 | `AdvanceRequestHandler` / `TravelRequestHandler` |
| 6 | `NotifyFinanceDeptAsync` | `[可撥款] {label} #{id} 已核准 — {申請人}` | **財務管理部 + 會計室**在職全員（`DepartmentCodes.PaymentApprovedNotify`，2026-09 擴充會計室） | 請款 / 預支 / 出差預支 / 出差請款 / **預支沖銷（限有超支差額者：已排差額分期，或核准當下 `RefundDue > 0`）** 最終核准後 | `ApprovalTaskHandler.cs:1295, 1340`（兩處最終核准分支，受 `ShouldNotifyFinanceAsync` 守衛） |
| 7 | `NotifyFinanceRefundAsync` | `[需匯款] 預支申請 #{id} 沖銷超額 — 差額 {金額} 元` | 財務管理部全員（`DepartmentCodes.FinanceStep`） | 預支沖銷核准且金額超過預支金額 | `ApprovalTaskHandler.CloseAdvanceRequestAsync` |
| 8 | `NotifyFinanceTravelRefundAsync` | `[需匯款] 出差申請 #{id} 沖銷超額 — 差額 {金額} 元` | 財務管理部全員（`DepartmentCodes.FinanceStep`） | 出差沖銷核准且金額超過出差金額 | `ApprovalTaskHandler.CloseTravelRequestAsync` |
| 9 | `NotifyFinanceUpcomingPaymentsAsync` | `[撥款提醒] 您有 N 筆預計撥款日將屆` | **財務管理部**全員（`DepartmentCodes.PaymentReminderNotify`；2026-12-24 起不含會計室 / 總監室，原為 `FinancialAndAbove`；另排除個人名單 `DepartmentCodes.PaymentReminderExcludedUserIds`（目前為 Charles）） | 每日 09:00 (Taipei) TimerTrigger 自動跑，或 Superadmin 手動觸發；來源為 **5 種** installments（2026-09 納入預支沖銷差額） | `PaymentReminderService` + `PaymentReminderFunction` |

> ⚠️ **收件人一律用 `DepartmentCodes.*` 集合比對部門 Code，禁止硬編碼字串**（`#6/#7/#8` 用窄集合 `FinanceStep` = 財務管理部；`#9` 用 `PaymentReminderNotify` = 財務管理部，並扣除個人排除名單 `PaymentReminderExcludedUserIds`）。
> 2026-08 修正：這 3 支原本寫死 `d.Code == "FIN"` 撈單一部門，組織改制後 Code 變 `Financial Management Department`，查無部門即 `return`，**通知靜默不送，只留一行 warning log**。詳見 [approval-flow.md 財務撥款步驟判定](approval-flow.md)。

### 3.2 職務代理人通知（2 種）

| # | 來源 | 主旨 | 收件人 | 觸發時機 |
|---|------|------|--------|---------|
| 11 | `ApprovalNotificationService.NotifyLeaveAgentAsync` | `[職務代理] 您被指定為 {申請人} 的職務代理人` | 請假申請指定的 `AgentUserId`（職務代理人） | 請假**送出時**（含 Superadmin 自動核准）；僅知會、不參與簽核。受 `ApprovalEmailEnabled` 開關；目前僅 Email。（2026-07 新增） |
| 12 | `ApprovalNotificationService.NotifyLeaveRevocationAgentAsync` | 全銷 → `[職務代理] {申請人} 已銷假，代理職務解除`；部分銷 → `[職務代理] {申請人} 已部分銷假，代理期間調整` | 原請假單的 `AgentUserId` | **銷假核准時**（含 Superadmin 自動核准）；信中列出被取消的日期與剩餘請假時數。受 `ApprovalEmailEnabled` 開關；目前僅 Email。（2026-08 新增） |

> **銷假申請（`leave_revocation`）的審核通知**走通用簽核通知（待審核 / 審核結果），申請類型名稱為「銷假申請」，摘要格式為「取消{假別} N 天 / M 小時（MM/dd、MM/dd…）」。

### 3.3 帳號通知（1 種）

| # | 來源 | 主旨 | 收件人 | 觸發時機 |
|---|------|------|--------|---------|
| 9 | `UserHandler.SendCredentialsAsync` | `帳號通知 — 請登入並修改密碼` | 新員工 Email | 管理員手動點擊「寄出帳號通知」（密碼重設為生日 yyyyMMdd、`MustChangePassword=true`） |

### 3.4 薪資明細（1 種）

| # | 來源 | 主旨 | 收件人 | 觸發時機 |
|---|------|------|--------|---------|
| 10 | `PayrollHandler.SendSlipsAsync` | `薪資明細 — {year} 年 {month} 月` | `User.SendPaySlip = true` 且有 Email 的員工 | 管理員於薪資頁面手動觸發 |

> **計數說明**：簽核流程 8 種 + 帳號 1 種 + 薪資 1 種 = 「Email 共 10 種端點」；簽核流程內部的 `NotifyApplicantPaidAsync` / `NotifyApplicantRefundedAsync` 雖共用同一個 method，但分別覆蓋撥款與退款情境。

---

## 4. LINE 通知清單（共 9 種 Flex Message）

定義於 `Api/Services/LineFlexMessageBuilder.cs`，每個 Build 方法回傳 LINE Flex Message JSON。

### 4.1 簽核流程相關（8 種，與 Email 配套）

| # | Build 方法 | 用途 | 收件人 | 配套 Email | 呼叫於 |
|---|-----------|------|--------|-----------|--------|
| 1 | `BuildReviewerMessage` | 待審核通知 | 已綁 LINE 的審核者 | `NotifyReviewersAsync` | 同 method |
| 2 | `BuildApplicantResultMessage` | 審核結果（核准 / 退回 / 拒絕 / **作廢**，2026-12） | 已綁 LINE 的申請人 | `NotifyApplicantAsync` | 同 method |
| 3 | `BuildSpecificReviewerMessage` | 指定 / 升級 / 代理審核者 | 已綁 LINE 的特定審核者 | `NotifySpecificReviewerAsync` | 同 method |
| 4 | `BuildApplicantPaidMessage` | 撥款完成通知 | 已綁 LINE 的申請人 | `NotifyApplicantPaidAsync` | 同 method |
| 5 | `BuildApplicantRefundedMessage` | 退款完成通知 | 已綁 LINE 的申請人 | `NotifyApplicantRefundedAsync` | 同 method |
| 6 | `BuildFinanceDeptMessage` | 財務部撥款通知 | 已綁 LINE 的財務管理部 + 會計室成員 | `NotifyFinanceDeptAsync` | 同 method |
| 7 | `BuildRefundMessage` | 預支沖銷超額通知 | 已綁 LINE 的財務部成員 | `NotifyFinanceRefundAsync` | 同 method |
| 8 | `BuildTravelRefundMessage` | 出差沖銷超額通知 | 已綁 LINE 的財務部成員 | `NotifyFinanceTravelRefundAsync` | 同 method |

### 4.2 打卡提醒（1 種，僅 LINE）

| # | Build 方法 | 用途 | 收件人 | 觸發時機 |
|---|-----------|------|--------|---------|
| 9 | `BuildAttendanceReminderMessage` | 上下班打卡提醒 | 已綁 LINE 的員工 | TimerTrigger（cron 由 `AttendanceReminderCron` 控制）於上下班前 2 分鐘起算的 30 分鐘時間窗內命中時推播，一天一槽一次；文案的「剩餘時間」依推播當下實際時間差計算，目標時刻已過時改顯示「已過 N 分鐘」 |

---

## 5. Email × LINE 對照表

| 場景 | Email | LINE | 受開關控制 |
|------|:----:|:----:|:--------:|
| 待審核（一般） | ✅ | ✅ | ✅ |
| 待審核（指定 / 升級 / 代理） | ✅ | ✅ | ✅ |
| 審核結果（核准 / 退回 / 拒絕） | ✅ | ✅ | ✅ |
| 撥款完成（給申請人） | ✅ | ✅ | ✅ |
| 退款完成（給申請人） | ✅ | ✅ | ✅ |
| 撥款可執行（給財務） | ✅ | ✅ | ✅ |
| 預支沖銷超額（給財務） | ✅ | ✅ | ✅ |
| 出差沖銷超額（給財務） | ✅ | ✅ | ✅ |
| 帳號建立通知 | ✅ | ❌ | ❌ |
| 薪資明細 | ✅ | ❌ | ❌ |
| 打卡提醒（上下班前 2 分鐘） | ❌ | ✅ | ❌ |

---

## 6. 打卡提醒專章

詳見 [attendance-reminder.md](attendance-reminder.md)。重點：

- **觸發**：`AttendanceReminderFunction` (TimerTrigger)，cron 由 `AttendanceReminderCron` app setting 控制，預設限定台北時間 7-9 點與 16-18 點每分鐘執行一次
- **判斷時點**：以 `WorkStartTime` / `WorkEndTime` 為準，提醒提前 2 分鐘；命中條件為**時間窗** `[提前 2 分, +30 分)`（吸收冷啟動延遲，2026-09-09 由 10 分鐘放寬，見 [attendance-reminder.md](attendance-reminder.md)），同一槽一天只發一次由 `batchStart` 冪等閘保證
- **過濾條件**：非週末 + 當日無覆蓋該時刻的請假記錄 + 有 LineUserId + **持有 `attendances:write`**（約聘 / 外聘等無打卡權限的角色不收打卡提醒，但申請 / 簽核通知照收）
- **持久化**：每次執行與每筆推播結果寫入 `AttendanceReminderLogs`（Superadmin 可於前端 `/admin/attendance-reminder-logs` 查詢）
- **推播間隔**：100ms（避免觸發 LINE 速率限制）
- **不受 `ApprovalLineEnabled` 影響**

---

## 7. 設定參考

### Email（SMTP）— `local.settings.json`

| 鍵 | 用途 |
|---|------|
| `Smtp:Host` | SMTP 伺服器 |
| `Smtp:Port` | Port |
| `Smtp:Username` | 帳號 |
| `Smtp:Password` | 密碼 |
| `Smtp:From` | 寄件人地址 |
| `Smtp:EnableSsl` | 是否啟用 SSL |

### LINE — `local.settings.json`（雙底線命名）

| 鍵 | 用途 |
|---|------|
| `Line__LoginChannelId` | LINE Login Channel ID |
| `Line__LoginChannelSecret` | LINE Login Channel Secret |
| `Line__MessagingChannelAccessToken` | Messaging API Long-lived Token |
| `Line__MessagingChannelSecret` | Messaging API Channel Secret |
| `Line__CallbackUrl` | OAuth callback URL |

> 詳見 [backend-design.md §16 環境變數慣例](../backend-design.md#16-環境變數慣例)。

---

## 8. HTML / Flex Message 風格

- **Email HTML**：CIS 品牌綠 `#699F34` 標頭、`#F5F2ED` 背景、`#525358` 主文字、`#A39685` 註腳
- **特殊主題**：撥款完成 Email 使用深綠 `#4A6B3A`；退款超額用琥珀 `#B8892A`
- **LINE Flex Message**：所有訊息頭部使用 `#699F34`（與 Email 一致）

---

## 9. 跨業務關聯

- **簽核通知觸發時機（提交 / 進階審核 / 撥款 / 退款）** → [approval-flow.md](approval-flow.md)
- **LINE 綁定流程與好友狀態檢查** → [line-integration.md](line-integration.md)
- **打卡提醒 cron 與失敗分類** → [attendance-reminder.md](attendance-reminder.md)
- **薪資明細產生公式** → [payroll-formula.md](payroll-formula.md)
- **API 端點清單** → [../api-routes.md](../api-routes.md)
- **SystemSetting 欄位** → [../database-schema.md](../database-schema.md)

---

## 改班申請（shift_change，2026-09 新增）

沿用既有簽核通知機制，不新增通知種類 —— `ApprovalNotificationService` 的
`AppTypeLabels`（「改班申請」）、`GetSummaryAsync`（`GetShiftChangeSummaryAsync`，
摘要格式「2026/12 調整 2 天（12/12 休假日→上班日、12/18 上班日→休假日）」）、
`BuildRequestUrl`（`shift-changes`）三處各加一筆即可。

## 排班相關推播（四週彈性工時）

見 [attendance-reminder.md](attendance-reminder.md)：排班提醒四個時點（10／20／25／26 號）
與個人化下班提醒、半天假 12:55 交接提醒。
排班提醒四個時點只推給持有 `shift-schedule:write` 者（2026-11，與 26 號自動排班的對象相同）。
⚠ 手動觸發端點**預設乾跑**，要真的發送必須明確帶 `send=true`。

## 颱風假公告通知（2026-10-23）

| 通道 | 觸發 | 對象 | 內容 |
|---|---|---|---|
| Email + LINE Flex（`BuildDisasterDayOffMessage`） | `DisasterDayOffService.SyncAsync` 自動建立颱風假，或出現新的待人工項（部分鄉鎮／無法辨識／公告改照常／時段不符） | 持有 `disaster-days:write` 的在職人員 | 日期／時段／縣市／給薪預設／影響約 N 人／未設定工作地人數／待人工項原文 |

受系統「簽核通知 Email／LINE」開關控制；待人工項與上次成功紀錄相同者不重複通知。見 [disaster-day-off.md](disaster-day-off.md)。
