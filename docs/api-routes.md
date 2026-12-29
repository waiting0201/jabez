# API 路由清單

本文件彙整 Jabez API 所有 HTTP 端點的路徑與用途。技術規範（路由分派機制、權限表寫法、輕量端點模式）見 [backend-design.md §3](backend-design.md#3-路由分派設計) 與 [§13](backend-design.md#13-輕量讀取端點模式lightweight-lookup-pattern)。業務含義詳見 [docs/business/](business/) 對應檔案。

---

## 公開路由（不需 JWT）

| Method | Path | 說明 |
|--------|------|------|
| GET | `/health` | 健康檢查 |
| POST | `/auth/login` | 登入取得 JWT（**2026-10**：同一 Email 連續失敗 5 次鎖 15 分鐘回 **429**；每次嘗試寫 `LoginAttempts`） |
| POST | `/auth/refresh` | 刷新 Token（2026-10：登入起算超過 30 天須重新登入；已撤銷的 token 被重用 → 撤銷該使用者全部 token） |
| POST | `/auth/logout` | 撤銷傳入的 refresh token（body `{ refreshToken }`，公開路由，一律回 200） |

## 認證（需 JWT）

| Method | Path | 說明 |
|--------|------|------|
| POST | `/auth/change-password` | 已登入使用者修改密碼（驗證舊密碼後更新，並清除 `MustChangePassword` 旗標）。2026-10：至少 8 碼、不可等於舊密碼或生日八碼；成功後撤銷全部 refresh token。**token 帶 `pwd_change_required` 時，這是唯一放行的受保護端點**（其餘一律 403） |

## 使用者管理

| Method | Path | 說明 |
|--------|------|------|
| GET | `/users?page=1&pageSize=20&search=關鍵字&departmentId=9&status=active&hasLaborPension=true` | 取得使用者列表。`search` 選填，模糊比對**姓名** `Name`；`departmentId` 選填，篩選部門；`status` 選填，在職狀態（白名單 `active` / `inactive`，非法值忽略）；`hasLaborPension` 選填，勞退自提（`true`＝自提率 > 0、`false`＝自提率為 0 或 null，非布林值忽略，**無 `users:salary-read` 者送此參數回 403**，因可反推他人自提率）（四者可併用，與分頁參數正交，非數字的 `departmentId` 一律忽略）；**帶 `page` / `pageSize` 回 `PagedResult`，不帶則回平面陣列**（`pageSize` clamp 1~100，預設 20）。**欄位級權限**：無 `users:salary-read` 者的 8 個薪資欄（底薪 / 伙食費 / 加班費 / 2 種加給 / 勞健保覆寫 / 勞退自提率）回 `null` |
| GET | `/users/lookup` | **輕量端點**：免 `users:read`，回 `{id, name, jobTitleId, status, departmentId, jobTitleLevel}`，供指定審核者下拉與「部門最高層級」判定（`jobTitleLevel` 數字越小越高） |
| POST | `/users` | 新增使用者。**欄位級權限**：無 `users:salary-read` 者送的薪資欄一律忽略（存為 null），回應 DTO 亦抹除。**自訂上下班時段**（2026-09-30，新增 / 更新共用）：`hasCustomWorkHours=true` 時 `customWorkStartTime` / `customWorkEndTime`（HH:mm）必填，上班 07:00–12:00、下班 15:00–22:00 且晚於上班（2026-11-02 放寬，範圍跟隨 `AttendanceReminderCron` 台北 07:00–21:59），否則 400；未勾選寫 null |
| GET | `/users/{id}` | 取得單一使用者。**欄位級權限**：同 `GET /users`，無 `users:salary-read` 者薪資欄回 `null` |
| PUT/PATCH | `/users/{id}` | 更新使用者。**欄位級權限**：無 `users:salary-read` 者的薪資欄寫入一律忽略（既有值不變，不回 403），回應 DTO 亦抹除。**改自己**（非 Superadmin）：薪資欄有實質變更回 403，除非另持 `users:salary-self-write`（2026-12） |
| DELETE | `/users/{id}` | 刪除使用者 |
| GET | `/users/{id}/annual-leave` | 該員特休（本年度天數 / 已使用，2026-11-24，員工管理「入職日」旁顯示）：回傳同 `/leave-requests/annual-quota`，權限 `users:read` |
| POST | `/users/{id}/send-credentials` | 寄送帳號通知信並設置 `MustChangePassword = true`（預設密碼為生日 yyyyMMdd） |

## 角色與權限

| Method | Path | 權限 | 說明 |
|--------|------|------|------|
| GET | `/roles` | `roles:read` | 角色列表 |
| POST | `/roles` | `roles:write` | 新增角色 |
| GET | `/roles/{id}` | `roles:read` | 取得單一角色 |
| PUT/PATCH | `/roles/{id}` | `roles:write` | 更新角色 |
| DELETE | `/roles/{id}` | `roles:delete` | 刪除角色 |
| GET | `/permissions` | **登入即可** | 權限**列表**。⚠️ 刻意不鎖 Superadmin —— 角色編輯頁（`roles:write`）要靠它建權限勾選清單，鎖了會讓有 `roles:write` 的管理員無法編輯角色。非 Superadmin 看不到「權限管理」模組是由前端 role-form 過濾 |
| POST | `/permissions` | **Superadmin** | 新增權限 |
| GET/PUT/PATCH/DELETE | `/permissions/{id}` | **Superadmin** | 權限單筆 CRUD（單筆讀取＝權限編輯頁專用，該頁本就 Superadmin-only） |

> 前端 `/admin/permissions` 三條路由以 `permission: 'superadmin'` 的 route guard 擋 UI；**API 端自 2026-08 起亦由 `AppRouter.IsSuperAdminRoute` 強制**（在此之前只有前端擋，任何登入者都能呼叫 API 增刪權限）。

## 部門與職稱

| Method | Path | 說明 |
|--------|------|------|
| GET | `/departments/lookup` | 輕量部門清單（`id` / `name` / `parentId`），**免權限、登入即可**。供活動日、排班等頁面的部門下拉；比照 `/users/lookup`、`/job-titles/lookup` 的輕量讀取端點模式 —— 不該為了一個下拉就把「部門管理」的後台權限強加給各部門協理。**`?scope=visible`** 只回呼叫者部門可見性涵蓋的部門（出勤排休總覽用），不帶則回全部 |
| GET/POST | `/departments` | 部門列表 / 新增 |
| GET/PUT/PATCH/DELETE | `/departments/{id}` | 部門 CRUD |
| GET/POST | `/job-titles` | 職稱列表 / 新增 |
| GET/PUT/PATCH/DELETE | `/job-titles/{id}` | 職稱 CRUD |

## 廠商管理

| Method | Path | 說明 |
|--------|------|------|
| GET | `/vendors/lookup` | **輕量端點**：免 `vendors:read` 權限，僅回 `IsActive=true` 的 `{id, name, taxId, idNumber}`，供請款申請下拉清單。**`idNumber`（個人身分證字號）為遮罩值**（前 1 後 3，如 `A******789`），完整值須走 `vendors:read` 的廠商詳情 |
| GET | `/vendors/lookup-by-tax-id?taxId=XXXXXXXX` | **輕量端點**：以統編查 GCIS 公司登記資料，回 `{taxId, name, address, contactPerson}`，免 `vendors:read`，僅需登入。**每人每分鐘 20 次速率限制**（`UserRateLimiter`），超限回 429 |
| GET | `/vendors?page=1&pageSize=20&search=關鍵字` | 廠商列表（含使用筆數，需 `vendors:read`）；`search` 選填，模糊比對 `Name` / `TaxId` / `IdNumber` / `ContactPerson` / `Phone` / `BankAccountName`（匯款戶名常與廠商名稱不同，須可反查）；**帶 `page` / `pageSize` 回 `PagedResult`，不帶則回平面陣列**（`pageSize` clamp 1~100，預設 20） |
| POST | `/vendors` | 新增廠商（**multipart**：text part `payload` JSON + 檔案 `bankBookImage`（**必填**）/ `idCardFront` / `idCardBack`；統編與身分證字號擇一，填身分證字號時正反面必傳；**任何登入者皆可，無需權限**） |
| GET | `/vendors/{id}` | 取得廠商（需 `vendors:read`，回應含 `idNumber` / 匯款四欄 `bankAccountName` / `bankName` / `bankCode` / `bankAccount` / `bankBookImageUrl` / `idCardFrontUrl` / `idCardBackUrl`） |
| PUT/PATCH | `/vendors/{id}` | 更新廠商（**multipart**：text part `payload` + 檔案 `bankBookImage` / `idCardFront` / `idCardBack` 與 remove 旗標 `removeBankBookImage` / `removeIdCardFront` / `removeIdCardBack`；存摺封面為必填、身分證字號廠商須備齊正反面；需 `vendors:write`） |
| DELETE | `/vendors/{id}` | 刪除廠商（需 `vendors:delete`；若已被請款單引用會回 400，須改用停用；連同存摺封面與身分證影本 blob 一併刪除） |
| GET | `/files/vendor-passbooks/{fileName}` | 廠商存摺封面代理（需 JWT + **`vendors:read`**；存摺封面含匯款帳號，檔名 `{vendorId}{ext}` 可被列舉，不再是登入即可讀的一般檔案） |
| GET | `/files/vendor-id-cards/{fileName}` | 廠商身分證影本代理（需 JWT + `vendors:read`，屬敏感 PII） |

## 簽核流程

| Method | Path | 說明 |
|--------|------|------|
| GET | `/approval-items/active?type=<applicationType>` | **輕量摘要：免 `approvals:read` 權限**，回傳「**呼叫者部門實際會走**」的啟用流程，型別為精簡版 `ApprovalFlowSummaryDto { id, applicationType, steps:[{stepOrder, useApplicantDesignated, designatedRequiresDepartment, designatedJobTitleIds}] }`（**刻意不含** `departmentId` / `departmentName` / `jobTitle` 等敏感設定欄位，避免未授權呼叫者探知流程內部；部門專屬優先，否則退回通用預設；部門由 JWT `department_id` 解析），供申請表單判斷是否顯示「指定審核者」欄位。**`useApplicantDesignated` 為「對呼叫者而言的有效值」**：步驟原生設定 **OR** 例外指定審核名單（`ApprovalStepExceptions`）命中呼叫者，使用者由 JWT `sub` 解析（缺 token 時退化為原生設定）。**`designatedJobTitleIds` 同為 per-caller 有效值**：僅命中例外者才帶出該步驟的限定職稱，未命中者一律為空陣列（不外洩設定）；非空＝指定審核者只能挑這些職稱的人 |
| GET/POST | `/approval-items` | 簽核項目列表 / 新增（需 `approvals:read` / `approvals:write`；body 含 `departmentId?` 部門維度，唯一性以 `(applicationType, departmentId)` 判定） |
| GET/PUT/PATCH/DELETE | `/approval-items/{id}` | 簽核項目 CRUD |
| POST | `/approval-items/{id}/steps` | 新增簽核步驟（body 可帶 `exceptionUserIds: Guid[]` 例外指定審核名單，**整批替換**；與 `useApplicantDesignated` 互斥，同時帶回 400。另可帶 `designatedJobTitleIds: int[]` 例外的限定職稱，**整批替換**；沒有例外名單卻設限定職稱回 400） |
| PUT/PATCH | `/approval-items/{id}/steps/{stepId}` | 更新簽核步驟（`exceptionUserIds` / `designatedJobTitleIds` 整批替換：`null`／未帶＝不動、`[]`＝清空；切成 `useApplicantDesignated=true` 或例外名單清空時，限定職稱一併自動清空） |
| DELETE | `/approval-items/{id}/steps/{stepId}` | 刪除簽核步驟 |

## 審核任務

| Method | Path | 說明 |
|--------|------|------|
| GET | `/approval-tasks` | 任務列表。`status`：`pending`（待審核）/ `approved`（已核准）/ `returned`（退回修改中）/ `rejected`（已拒絕）—— **走白名單正規化**，未帶＝維持既有行為（Superadmin 看全部非草稿、一般人看待審），帶了非法值一律當 `pending`。`scope=director`（總監室簽核範圍，與 `status` 四值自由組合）：`status=pending` ＝ 已輪到總監關卡（`CurrentStepOrder` 對應步驟 `JobTitle.Level=1`），其餘三態 ＝ 流程含總監關卡 + 對應 `ApprovalStatus`；僅財務管理部 / 會計室或 Superadmin 可查，其他部門回 403；財務管理部 / Superadmin 看全部，會計室只看流程中含會計室關卡的單。**舊值 `status=director_pending` 相容為 `scope=director&status=pending`**。**`scope=reviewed`**（已簽核（流程中），2026-10）：本人已核准（`ApprovalRecords.Action='approved'`）且整單仍 `pending` 的單，限預審 / 請款 / 預支 / 預支沖銷 / 出差請款 / 出差預支 / 出差預支沖銷 7 種，狀態固定 pending；僅職稱 `Level ≤ 3`（協理以上）**或財務管理部 / 會計室（`DirectorPendingView`，2026-11-13）**可查，其他人與 Superadmin 回 403。另可帶 `paymentStatus`（撥款三態 `unpaid` / `partial` / `paid`，另加 `closed`＝已結案，只有預支 / 出差預支有結案概念、其餘類型不回傳）、`applicationType`（申請類型）、`submittedByUserId`（申請人；**僅財務體系部門或 Superadmin 生效**，其他人帶了一律忽略）、**`dateFrom` / `dateTo`**（申請日期區間，`YYYY-MM-DD`，**所有人可用、各頁籤常駐**；基準＝**送簽日 `SubmittedAt`**（舊資料退回 `CreatedAt`，與清單顯示同一值），`dateTo` **含當日**（SQL `< DATEADD(day, 1, @DateTo)`）；可單邊帶；解析失敗一律忽略；起迄顛倒不報錯、自然查無資料）、**`directorReviewedOn`**（總監簽核日，`YYYY-MM-DD`，**單一日期非區間**；**僅 `scope=director` 且 `status=approved` 生效**，其他組合一律忽略；比對「總監關卡（`JobTitle.Level=1`）對應 `StepOrder` 的 `ApprovalRecords` 且 `Action='approved'`」的 `ReviewedAt`，**含當日**（`>= @X AND < DATEADD(day,1,@X)`）；**綁關卡 StepOrder 而非簽核者職稱**，以涵蓋升級指派 / 代簽；一單多筆總監核准紀錄（追加預支 RoundNo / 退回重簽 / 多個 Level=1 關卡）取 EXISTS、不取 MAX；解析失敗一律忽略）、**`export=true`**（2026-10-19，已核准頁籤匯出 Excel 用：`pageSize` 上限由 100 放寬為 `ApprovalTaskHandler.ExportMaxPageSize = 5000`） |
| GET | `/approval-tasks/applicants` | 申請人下拉選項（**在職員工 ∪ 曾送出非草稿申請者**，去重後依姓名排序）；**僅財務體系部門或 Superadmin**，其他人回 403 |
| GET | `/approval-tasks/{id}` | 取得任務詳情 |
| GET | `/approval-tasks/advance/{id}/pre-reviews/{preReviewId}` | **預支單關聯預審單的完整詳情（2026-10）**：回 `PreReviewRequestDto`（品項 / 附件 / 預審說明）。授權＝母單 `RequestViewAccess.CanViewAsync("advance", id, StepReviewerProbe)` **且**存在 `(advanceId, preReviewId)` 關聯列，不符一律 404；無權限碼（approval-tasks 群組本無碼）。⚠ 審核者不能直接打 `/pre-review-requests/{id}`（僅申請人本人），故走本端點；路由排在 `/approval-tasks/{appType}/{id}` 之前。`GET /approval-tasks/advance/{id}` 的 `advanceDetail` 同樣新增 `preReviews[]` |
| GET | `/approval-tasks/{appType}/{id}` | 取得指定類型的任務詳情。存取控制：Superadmin / 有 `approval-tasks:read` / 被指定為審核者 / 曾審核過 / **申請人本人**（詳情頁簽核歷程與 PDF 簽名章皆取自此端點），其餘 403。回應含 **`stepReviewers`**（**逐關**列出實際可簽核的人 `{stepOrder, reviewers[]}`，僅 `status=pending` 計算；某關 `reviewers` 為空＝該關查無可簽核人員，單子會卡在那關）。⚠️ **`overtimeDetail` 刻意不回 `overtimePayAmount`**（2026-09）：改回 `hourTiers[]`（`{multiplier, hours}`，由 `payableHours` + 日別純函式導出），避免金額 ÷ 時數反推底薪 |
| — | **預支金額歷程欄位（2026-11）** | `advanceDetail` / `travelDetail`（非假日）新增 `actualAmount`、`settlementLedger`；`writeOffDetail` / `travelWriteOffDetail` 新增 `settlementLedger`（母單的歷程）。`GET /advance-requests/{id}`、`GET /write-off-requests/by-advance/{id}`（`advance.settlementLedger`）、`GET /write-off-requests/{id}`、`GET /travel-requests/{id}`、`GET /travel-write-off-requests/{id}` 同樣帶 `settlementLedger`；預支 / 出差預支列表 DTO 新增 `actualAmount`（已有 `isClosed`）；款項統計 `GET /reports/payment`（列表與 `/export`）預支 / 出差預支列新增 `actualAmount`、`isClosed`（其他類別 null / false）。`settlementLedger` 結構：`{advanceTotal, approvedWriteOffTotal, returnedTotal, overspendPaidTotal, outstanding, pendingWriteOffTotal, isClosed, closedAt, closedByName, actualAmount, difference, events[{date, kind, label, requestNo, writeOffId, amount, runningAdvance, runningWrittenOff, runningOutstanding, note}]}`，`kind` ∈ advance_round / advance_paid / write_off / returned / overspend_paid / closed |
| PATCH | `/approval-tasks/{appType}/{id}/void` | **作廢申請單（2026-12）**：body `{reason}`（必填，≤500 字）。權限 `approval-tasks:void` 或 Superadmin（Handler 內判定，不看簽核關卡）。規則見 [business/approval-flow.md §作廢](business/approval-flow.md)：財務類 pending / returned / approved 可作廢（已撥款、母單結案、仍有進行中沖銷、預審被引用即 400），請假 / 銷假 / 加班 / 改班只限 pending / returned。成功後狀態 `voided`、寫 `ApprovalVoidLogs`、通知申請人，回傳更新後的任務。`GET /approval-tasks?status=voided` 列出全部作廢單（同權限，否則 403；忽略 scope）；`GET /approval-tasks/{appType}/{id}` 對 voided 單另回 `voidInfo {previousStatus, voidedBy, voidedAt, reason}` |
| PATCH | `/approval-tasks/{appType}/{id}/review` | 審核（核准 / 退回 / 拒絕）。body 可帶 `installments`：當為撥款類（payment_request / advance / travel / travel_payment）且**財務（FIN）步驟核准**時，撥款明細**必填**（加總須 == 申請總額），與審核動作同交易原子寫入。非財務步驟 / 非撥款類 / holiday_travel 不收 installments；批次核准不收。 |
| POST | `/approval-tasks/batch-approve` | 批次核准多筆待審申請（僅 approved 動作，需 `approval-tasks:batch-approve` 權限；撥款/退款日留空，完成後以提醒清單回傳需補填者） |

## 專案管理

| Method | Path | 說明 |
|--------|------|------|
| GET/POST | `/projects` | 專案列表 / 新增。GET 帶 `page` / `pageSize` 回 `PagedResult`（另支援 `search` / `year` / `status` / **`departmentId`**（2026-10 新增，int，`p.DepartmentId = @DepartmentId`，與部門可見範圍並存＝取交集；非數字忽略）），不帶回平面陣列。**排序（2026-10）**：專案代號自然排序 —— 英文前綴升冪 → 前綴後第一段連續數字（數值）升冪 → Code（`C005`＝5、`J11203-T`＝11203、`P2024-001`＝2024）；`/projects/active` 同 |
| PUT/PATCH | `/projects/{id}` 關帳日 | body `accountingCloseDate`（yyyy-MM-ddTHH:mm:ss 台北時間、秒數捨去，null＝不變更）＋ `clearAccountingCloseDate: true`（清空，帳務功能恢復）；建立時亦可帶 `accountingCloseDate`；`ProjectDto` 回 `accountingCloseDate` |
| GET | `/projects/active` | 未結案專案下拉（輕量端點，免 `projects:read`；回 **`ProjectLookupDto`** `{id, code, name, status, departmentId, departmentName}`，不含合約 / 業務 / 已收 / 剩餘金額與雲端硬碟連結）；預設依部門可見範圍過濾，帶 `?all=true` 不過濾（加班申請跨部門支援用）。**關帳日（2026-11-25）**：不帶 `all`（帳務類申請表單）時排除已過關帳時間的專案（精確到分）；`?all=true`（加班 / 下班打卡工時佔比 / 工時總表）不受影響 |
| GET/PUT/PATCH/DELETE | `/projects/{id}` | 專案 CRUD |
| POST / PATCH | `/projects`、`/projects/{id}` 協助同仁 | **它部門協助同仁（2026-12-29）**：body `assistantUserIds`（Guid[]；更新時 null＝不變更、[]＝清空，整批替換；不存在 / Superadmin / 新加入的離職者回 400）；`GET /projects/{id}` 回 `assistants[]`。被圈選者在部門可見性之外額外看得到該專案（`/projects/active`、`/projects`、`/projects/{id}`、`/reports/project-water-level`），見 [department-visibility.md](business/department-visibility.md#它部門協助同仁2026-12-29) |

## 請款 / 請假 / 出差 / 加班 / 預支申請

| Method | Path | 說明 |
|--------|------|------|
| GET/POST | `/payment-requests` | 請款列表（`?page=&pageSize=&closed=true\|false`：已結案頁籤，2026-11；預支 / 預支沖銷 / 出差請款 / 出差預支 / 出差預支沖銷列表同樣支援，判定見 application-forms.md）/ 新增（預設 draft，multipart 含 `vendorId` — 當 `type=vendor` 時必填且必須是 IsActive=true 的廠商；`payeeName` — 當 `type=other` 時必填（≤100 字），其他類型強制清空；PATCH 帶 `payeeName` 或 `type` 即依當前 type 重算） |
| GET/PUT/PATCH/DELETE | `/payment-requests/{id}` | 請款 CRUD（DTO 含 `vendorId / vendorName / vendorTaxId`） |
| PATCH | `/payment-requests/{id}/submit` | 送出請款申請（draft → pending） |
| PATCH | `/payment-requests/{id}/installments` | upsert 一或多筆撥款明細（**2026-10：request 不再接受 `approvalStatus`**；**僅 ApprovalStatus == approved**；SUM 嚴格驗證 = TotalAmount；已撥款列不可刪、預計撥款日 / 金額不可改，**實際撥款日可更正日期**（2026-10-21）**或清空**（2026-11-10，該期退回未撥款、`PaidByUserId` 一併清除、不發通知）；每筆 PaidAt null→value **或已撥款列更正日期**觸發一次「已撥款」通知含 N/M 期；僅財務體系部門：AC/FIN/Jabez HQ/CEO）。validate+diff 持久化核心由 `InstallmentUpsertService.Apply` 共用（與審核時原子寫入同一份邏輯）。 |
| GET/POST | `/leave-requests` | 請假列表 / 新增（預設 draft） |
| GET/PUT/PATCH/DELETE | `/leave-requests/{id}` | 請假 CRUD |
| PATCH | `/leave-requests/{id}/submit` | 送出請假申請（draft → pending） |
| GET | `/leave-requests/compensatory-hours` | 查詢可補休時數（期初匯入 + 系統加班 − 已補休；期初 116/6/30 到期歸零） |
| GET | `/leave-requests/annual-quota` | 查詢年假額度（依 HireDate 計算年資；回 `year` / `totalDays` / `usedDays` / `availableDays`，已使用每年 1/1 重新計算，計算走 `AnnualLeaveService`） |
| GET | `/leave-requests/ceremonial-quota` | 查詢歲時祭儀假額度（僅原住民，每年 3 天，跨年歸零） |
| GET | `/leave-requests/menstrual-quota` | 查詢生理假配額（限女性，回 `isFemale` + 每月 1 天 / 全年 12 天） |
| GET | `/leave-requests/marriage-quota` | 查詢婚假配額（上限 14 天，不限年度） |
| GET | `/leave-requests/maternity-status` | 查詢產假狀態（是否已有活躍申請） |
| GET | `/leave-requests/bereavement-quota?relationship={rel}` | 查詢喪假配額（依親屬關係 3/6/8 天） |
| GET | `/leave-requests/senior-executive-eligibility` | 查詢高階主管假適用性（JobTitle.Level ≤ 3） |
| GET | `/leave-requests/senior-executive-quota` | 查詢高階主管假額度（每年 24 天，曆年歸零；`?year=` 指定年度，預設當年度） |
| GET | `/leave-requests/parental-quota` | 查詢育嬰留職停薪額度（`?childBirthDate=` 帶入才算得出該名子女的 730 天總額度與 3 歲資格；彈性單日年度 30 日額度不分子女，未帶亦回傳） |
| GET | `/leave-requests/{id}/revocable-dates[?excludeRevocationId=]` | **銷假**：可銷假日期逐日清單（已排除已核准銷假日、進行中銷假單佔用的日、今天以前的日；編輯草稿時以 `excludeRevocationId` 排除自己） |
| POST | `/leave-requests/{id}/revocations` | 新增銷假草稿（`dates[]` + `reason` + `designatedReviewers[]`） |
| GET | `/leave-revocations` | 銷假列表（非 Superadmin 只看自己） |
| GET | `/leave-revocations/{id}` | 銷假單筆（含逐日清單 + 指定審核者 + 原假單資訊） |
| PUT/PATCH | `/leave-revocations/{id}` | 更新銷假（僅 draft / returned；逐日明細整批替換） |
| DELETE | `/leave-revocations/{id}` | 刪除銷假（僅 draft / returned；一併清 ApprovalRecords / EscalationOverrides / RequestDesignatedReviewers） |
| PATCH | `/leave-revocations/{id}/submit` | 送出銷假（draft/returned → pending，**重跑一次原本的請假簽核流程**） |
| GET | `/leave-requests/working-days?start=&end=&leaveType=` | 計算扣除國定假日與六日後的實際請假日清單與天數（**彈性休假日（原「補假」）不列入扣除**，雖為 `IsHoliday=1` 但要休得自己請假，見 [leave-rules.md §彈性休假日](business/leave-rules.md)；工作日型假別才扣假日＝除歲時祭儀假外的 16 種；任何登入者可呼叫，免 `calendar-days:read`；回 `hasCalendarData / holidayDates[] / workingDates[] / workingDays / workdayStartHour / workdayEndHour / lunchStartHour / lunchEndHour`（後四者依起始日選新舊制；午休供小時假扣除，舊制不扣為 null）） |
| GET/POST | `/travel-requests` | 出差預支申請列表 / 新增（預設 draft） |
| GET/PUT/PATCH/DELETE | `/travel-requests/{id}` | 出差預支申請 CRUD |
| PATCH | `/travel-requests/{id}/submit` | 送出出差預支申請（draft → pending） |
| GET/POST | `/travel-payment-requests` | 出差請款申請列表 / 新增（預設 draft） |
| GET/PUT/PATCH/DELETE | `/travel-payment-requests/{id}` | 出差請款申請 CRUD |
| PATCH | `/travel-payment-requests/{id}/submit` | 送出出差請款申請（draft → pending） |
| PATCH | `/travel-payment-requests/{id}/installments` | upsert 分期撥款（同 PaymentRequest 行為） |
| GET | `/holiday-travel-requests` | 假日執行活動申請列表（共用 TravelRequest，`IsHolidayTravel=true`） |
| POST | `/holiday-travel-requests` | 新增假日執行活動申請（預設 draft，無 Items 與發票明細）；multipart 的 `participants` JSON 中 `dates[]` 元素為 `{date, slot}`（slot：`full` / `am` / `pm`，缺席＝`full`；亦相容舊版純日期字串） |
| GET/PUT/PATCH/DELETE | `/holiday-travel-requests/{id}` | 假日執行活動申請 CRUD（participants 整組替換，`dates[]` 同上） |
| PATCH | `/holiday-travel-requests/{id}/submit` | 送出假日執行活動申請（draft → pending） |
| PATCH | `/holiday-travel-requests/{id}/installments` | upsert 分期撥款（同 PaymentRequest 行為） |
| GET | `/holiday-travel-requests/count-holidays?startDate=...&endDate=...` | 計算指定區間內的假日天數（用於計算假日津貼）；回傳含 `holidayDates[]`（yyyy-MM-dd 假日清單，供參與日期 chips 標示） |
| GET/POST | `/overtime-requests` | 加班申請列表 / 新增（預設 draft）。payload 須帶 **`projects[]`（`projectId` + `estimatedHours`），必填至少 1 筆**、`compensationType`（`compensatory` 補休 / `pay` 加班費，未知值一律正規化為 `compensatory`）；驗證：每列時數 > 0、同單不可重複專案、專案須存在。回應 `projects[]` 含 `projectCode` / `projectName` / `estimatedHours`，`estimatedHours` 為各列合計（後端計算，不接受客戶端傳入）。**申請類別（2026-10，取代原推導的 `isBackfill`，`OvertimeBackfill` 已移除）**：request 可帶 `requestKind`（`normal` 正常申請 / `post_hoc` 事後申請，未知值正規化為 `normal`；PUT 省略＝不變更）、`actualStartTime` / `actualEndTime`（本地 naive `yyyy-MM-ddTHH:mm:ss`，僅 post_hoc 使用，normal 時忽略並清空）；回應 / `/reports/overtime`（僅 `requestKind`）/ 簽核詳情 `overtimeDetail` 帶出 `requestKind`（列表與簽核詳情另帶 `actualStartTime` / `actualEndTime`）。事後申請驗證（`OvertimeRequestGuard.EnsurePostHocAsync`，Create / Update / Submit 皆驗）：須於加班日後一個工作日 23:59 前提出（遇六日 / 國定假日順延至假後第一個公司工作日；不套 7 天補登期限；`GET /overtime-requests/post-hoc-context` 回 `deadline`）、當日已**親自**打下班卡（`IsClockOutAuto=false`；該員當日非上班日、或上班日已有全天已核准請假（2026-12）則免、可無出缺勤紀錄）、當日無加班打卡、起訖必填且訖 > 起 且起 ≥ 加班日 00:00 且訖 < 隔日 06:00、專案時數合計 ≤ 起訖扣除正常上班時段重疊；**不與下班卡比對**。終局核准時自動把起訖寫入當日出缺勤加班欄（見 [attendance-clock-rules.md §事後申請](business/attendance-clock-rules.md)）。**2026-10**：加班日期最早為今天往前 7 天、同人同日只能一張（非拒絕）、例假日不可申請（2026-12；原「當日全天有薪假不可申請」已取消，上班日請全天假者可申請，結算仍扣正常上班時段）、當月申請時數合計不得超過 `SystemSetting.MonthlyOvertimeLimit`（送簽與核准時再檢）；回應新增 `settledHours`（＝min(申請時數, 實際加班打卡)，舊單為 null 沿用申請時數）；request 的 `approvalItemId` 一律忽略（請假 / 出差 / 出差請款同） |
| GET/PUT/PATCH/DELETE | `/overtime-requests/{id}` | 加班申請 CRUD。更新時 `projects[]` **整批替換且必填**（不支援省略），一併重算父表合計；`compensationType` 為 `null` 時不變更。**任何更新一律清空加班費快照**（日期 / 時數 / 補償方式可能已變動），重新送簽時再算 |
| PATCH | `/overtime-requests/{id}/submit` | 送出加班申請（draft → pending）。送出時依 `compensationType` 寫入加班費快照（`pay` 才算；補休型清空） |
| GET | `/overtime-requests/post-hoc-context?date=yyyy-MM-dd` | **事後申請資格 / 預填資料**（表單用，僅本人取 JWT `sub`，權限沿用 `overtime-requests:read`，路由排在 `{id}` 之前）。回 `{ eligible, reason, clockOutTime, isClockOutAuto, regularEnd, hasOvertimePunch }`；`eligible` ＝ 未逾 `deadline` ∧（當日有紀錄且已親自打下班卡，**非上班日免**）∧ 尚無加班打卡；不符時 `reason` 為中文原因；`regularEnd`＝該日正常上班時段終點（預填「實際加班開始」，非工作日為 null） |
| GET | `/overtime-requests/estimate?date=&hours=` | **加班時數即時試算**（表單用，權限沿用 `overtime-requests:read`；2026-09-28 起**兩種補償方式都查詢**，不再限「加班費」模式）。對象一律取 JWT `sub`，**刻意不接受 `employeeId`**（回傳含時薪可反推底薪）。回傳 `hourlyRate` / `requestedHours` / `payableHours` / `excessHours` / `capHours` / `amount` / `dayType`（`WorkDayTypes` 四值，2026-09 由 `isHoliday` 布林改）/ `segments[]`（分段明細）/ `hasBaseSalary` / `hasHolidayTravelConflict` / **`exceedsCap`**（超出上限，2026-09-28 新增）/ **`blockMessage`**（非 null＝不可送出：超出加班上限，2026-09-28 新增） |
| GET/POST | `/advance-requests` | 預支申請列表 / 新增（預設 draft）。**multipart 欄位 `preReviewRequestIds`（JSON int 陣列，選填，2026-10 新增）**：關聯預審單，`POST /advance-requests`、`PUT\|PATCH /advance-requests/{id}`（第 1 次預支）、`POST /advance-requests/{id}/supplements` 與 `PATCH …/supplements/{roundNo}`（該追加批次）皆收；**key 不存在＝不變更、`[]`＝清空該批次**；逐一驗證存在 ∧ `approved` ∧ 預審單 `SubmittedById` == 預支單申請人（不限專案），不符回 400 並點名單號；已於同一預支單其他批次引用者回 400「PRV-xxx 已於第 N 次預支引用」。回應 `AdvanceRequestDto` 新增 `preReviews[]`（`{preReviewRequestId, requestNo, roundNo, projectCode, projectName, reason, totalAmount（未稅）, taxAmount, submittedAt}`，依 roundNo、requestNo 排序） |
| GET | `/advance-requests/linkable-pre-reviews?advanceRequestId=` | **預支表單「關聯預審單」可選清單（2026-10）**：呼叫者（JWT `sub`）本人 ∩ 已核准預審單（不限專案），`submittedAt` 新到舊；每筆 `{id, requestNo, projectCode, projectName, reason, totalAmount, taxAmount, submittedAt, linkedAdvanceNos[]}`，`linkedAdvanceNos` ＝引用它的**其他**預支單單號（草稿顯示「草稿」，已拒絕者不計，帶 `advanceRequestId` 時排除該張自己）。`advanceRequestId` 的申請人非呼叫者時：僅 Superadmin 以該預支單申請人查詢，其餘 404。權限落在 `GET advance-requests/*` 的 `advance-requests:read`（免 `pre-review-requests:read`）；路由排在 `{id}` 之前 |
| GET/PUT/PATCH/DELETE | `/advance-requests/{id}` | 預支申請 CRUD |
| PATCH | `/advance-requests/{id}/submit` | 送出預支申請（draft → pending）；追加批次被退回後也走此端點重送 |
| POST | `/advance-requests/{id}/supplements` | **新增追加預支批次並直接送簽**（無草稿階段）。僅 `approved && !IsClosed && 無進行中追加`；multipart 帶 `advanceDate` / `reason` / `items` / `files`；明細寫入 `RoundNo = CurrentRoundNo + 1`，併入父單總額後重跑同一份 advance 簽核流程 |
| PATCH | `/advance-requests/{id}/supplements/{roundNo}` | 編輯被退回的追加批次（僅 `returned` 且 `roundNo == CurrentRoundNo`）；只替換該批次明細，不送簽 |
| DELETE | `/advance-requests/{id}/supplements/{roundNo}` | 放棄追加批次（僅 `returned` 且 `roundNo == CurrentRoundNo`）；刪該批次明細/Blob/簽核紀錄，父單還原為 `approved` |
| PATCH | `/advance-requests/{id}/installments` | upsert 分期撥款（同 PaymentRequest 行為）；追加核准後 SUM 須等於**新**總額；每筆可帶 **`paymentMethod`**（`cash` / `check` / null，2026-11-24，大小寫不拘、其他值 400），不受已撥款鎖定、不參與加總驗證 |
| PATCH | `/travel-requests/{id}/installments` | upsert 分期撥款（同 PaymentRequest 行為） |

## 預支沖銷申請

| Method | Path | 說明 |
|--------|------|------|
| GET | `/write-off-requests/available-advances` | 可沖銷的預支申請清單（`AvailableAdvanceDto[]`：未結案，且已核准**或簽核中但財務已通過**（2026-12-21，後者 `pendingApproval=true`）；含 `rounds` 各預支批次與 `items` 全批次費用明細，供新增表單唯讀對照，免 `advance-requests:read`；`writtenOffTotal` **只計已核准**、草稿／簽核中另計於 `pendingWriteOffTotal`；**2026-10 新增 `writeOffHistory[]`**（該預支單既有的非 rejected 沖銷：`id` / `writeOffNo` / `requestNo` / `grandTotal` / `approvalStatus` / `returnedAmount` / `returnedAt` / `financePassed` / `items[]` 前次沖銷明細，`isCurrent` 恆 false），供新增表單顯示前次沖銷與分類對照；Superadmin 可見全部，`POST /write-off-requests` 的可建範圍與此一致） |
| GET | `/write-off-requests/by-advance/{advanceRequestId}` | 依預支單彙總檢視（`AdvanceWriteOffOverviewDto`：預支單完整資訊 `advance` + 該單底下全部沖銷單完整資訊 `writeOffs[]`，含明細 / 指定審核者 / 附件 / 差額撥款分期 / `refundDue`）；權限同 `write-off-requests:read`，可見性＝Superadmin、預支單申請人、或該單任一沖銷單的申請人 / 審核者 / 指定審核者 |
| GET/POST | `/write-off-requests` | 預支沖銷申請列表 / 新增（預設 draft）。POST 為 multipart，除既有 `advanceRequestId` / `items` / `files` / `attachments` 等外，**2026-10 新增「同仁繳回預支餘額」欄位**：`returnedAmount`（數字字串，空字串或 0＝無繳回）、`returnedAt`（`yyyy-MM-dd`）、`returnedProofFile`（單一檔案，magic-byte＋10MB，存 `write-off-invoices` 容器）；金額 > 0 時日期與憑證必填，且不得超過「預支總額 − 他單已核准核銷 − 本單核銷 − 他單已核准繳回」，否則 400 並於訊息列出上限。`items` 可為 `[]`（純匯回預支餘額），但此時 `returnedAmount` 須 > 0，否則 400「請至少填寫一筆費用明細，或填寫同仁匯回預支餘額。」（PUT / submit 同規則） |
| GET/PUT/PATCH/DELETE | `/write-off-requests/{id}` | 預支沖銷申請 CRUD。PUT multipart 帶 `returnedAmount` key 時才更新繳回資料（不帶＝不變更；空字串／0＝清空四欄並刪憑證 blob）；`removeReturnedProof=true` 移除既有憑證（金額 > 0 時須同時重傳）；未傳新檔且未要求移除則保留既有憑證。回應 `WriteOffRequestDto` 新增 `returnedAmount` / `returnedAt` / `returnedProofFileName` / `returnedProofUrl` / `advanceReturnedTotal`（同預支單「他單」已核准繳回合計，不含本單）；`overspendPaidTotal` / `overspendLastPaidAt`（同預支單已核准 ∪ 本單沖銷的已撥款差額分期合計 / 最後撥款日，尚未結清為負時判定「已結清」）；`writeOffHistory[]`（含 `returnedAmount` / `returnedAt`；**2026-10 新增 `financePassed`＝財務管理部關卡已核准（approved 恆 true），非本單列另帶前次沖銷明細 `items[]`**）、`advanceItems[]`（關聯預支單全批次費用明細，依 RoundNo, SortOrder, Id；僅詳情 GET 填）與 `GET /approval-tasks` 的 `writeOffDetail` 同步帶繳回欄位，且 `writeOffDetail` 新增 `advanceItems[]`（簽核頁唯讀對照預支費用明細）、`writeOffHistory[]` 同樣帶 `financePassed` / `items[]`（並補上原本漏撈的 `returnedAt`）。`GET /advance-requests/{id}` 回應帶 `overspendPaidTotal` / `overspendLastPaidAt`（僅已核准沖銷的已撥款差額分期合計 / 最後撥款日，判定「已結清」用），其 `writeOffRecords[]` 亦帶 `returnedAmount` / `returnedAt` / `returnedProofFileName` / `returnedProofUrl`（預支詳情頁「沖銷與繳回紀錄」卡與預支 PDF 用）。憑證預覽沿用 `GET /files/write-off-invoices/{*path}` |
| PATCH | `/write-off-requests/{id}/submit` | 送出預支沖銷申請（draft → pending） |
| PATCH | `/write-off-requests/{id}/installments` | 沖銷差額撥款分期 upsert（**僅 approved**、限財務體系 / Superadmin；`SUM(Amount)` 須等於 `RefundDue`＝本次沖銷造成的現金超支增額（月結不計，2026-11-23；`refundDueToEmployee` 恆等於 `refundDue`）；`RefundDue = 0` 時回 400） |
| PATCH | `/write-off-requests/{id}/check-payments` | 沖銷明細「支票金額已支付」註記（限財務體系 / Superadmin；pending 或 approved 皆可；`CheckAmount = 0` 的明細不可勾） |

## 出差預支沖銷申請

| Method | Path | 說明 |
|--------|------|------|
| GET | `/travel-write-off-requests/available-travels` | 可沖銷的出差預支申請清單（已核准，或簽核中但財務已通過；後者 `pendingApproval=true`，2026-12-21）；**不含假日執行活動**（`IsHolidayTravel`，2026-12-29，建立沖銷時亦擋下） |
| GET/POST | `/travel-write-off-requests` | 出差預支沖銷申請列表 / 新增（預設 draft） |
| GET/PUT/PATCH/DELETE | `/travel-write-off-requests/{id}` | 出差預支沖銷申請 CRUD |
| PATCH | `/travel-write-off-requests/{id}/submit` | 送出出差預支沖銷申請（draft → pending） |

## 預審申請

| Method | Path | 說明 |
|--------|------|------|
| GET/POST | `/pre-review-requests` | 預審申請列表 / 新增（預設 draft，multipart 含品項與報價單檔上傳，blob container = `quotes`；單號 `PRV-yyyyMMdd-NNN`） |
| GET/PUT/PATCH/DELETE | `/pre-review-requests/{id}` | 預審申請 CRUD（明細含品項類別 / 品項名稱 / 金額 / 備註 / 日期 / 報價單檔；**無撥款流程、不計入款項統計報表**） |
| PATCH | `/pre-review-requests/{id}/submit` | 送出預審申請（draft → pending） |
| POST | `/quote-ocr` | 報價單 OCR 辨識（multipart，後端透過 Google Gemini API），回傳品項列表 `{itemName, amount, note}`，供前端自動展開明細。登入即可用，不需特殊權限；**每人速率限制**（與 `/invoice-ocr` 共用計數：每分鐘 10 次、每日 200 次），超限回 429 |

## 出勤打卡

> **權限（2026-08 起）**：打卡本身走 `attendances:read` / `attendances:write`（員工對自己），出缺勤報表列表與人工修改走 `reports-attendance:read` / `reports-attendance:write`（管理者對別人）。兩組刻意分離，詳見 [attendance-clock-rules.md](business/attendance-clock-rules.md#打卡權限2026-08-新增)。

| Method | Path | 權限 | 說明 |
|--------|------|------|------|
| GET | `/attendances` | `reports-attendance:read` | 出勤紀錄列表（分頁，套用部門可見性 scope；支援 `?dateFrom=YYYY-MM-DD&dateTo=YYYY-MM-DD` 區間篩選，前端依「日 / 週 / 月」模式換算）。**回傳「打卡紀錄 ∪ 當日請假日 ∪ 缺勤日」合併結果**（`AttendanceLeaveMerger`）：以 **`rowKind`（`clock` / `leave` / `absent`）** 標示列的種類 —— `leave`＝當日只有已核准請假無打卡、`absent`＝工作日既沒打卡也沒請假（2026-09 新增），**兩者同樣 `id = null` 且不可編輯（缺勤列可走 `POST /attendances/backfill` 補登），不可再用 `id` 分辨**。另含 `userId` / `leaveHours`（當日時數合計）/ `leaves[]`（當日逐張假單，同日多張合併為一列，每張帶 `daySegment`（`full`/`am`/`pm`/`partial`）+ `dayStart` / `dayEnd` 逐日時段）/ `expectedStart` / `expectedEnd`（當日應出勤時段，扣掉請假後；`null`＝免出勤）/ `isClockInAuto`。缺勤列的員工母體＝非超管 + 在職 + 持有 `attendances:write`，展開上限 `AbsenceMaxCells`（60,000 ＝ 員工數 × 天數）。**區間必須有界**：未指定起訖回退近一年，跨度 > 400 天回 400。`?export=true` 時 `pageSize` 上限放寬至 5000（一般為 100）。**2026-10 每列另帶 `overtimeRequestKind`**（連結加班單的 `normal` / `post_hoc`，無連結為 null；事後申請核准自動寫入的加班欄，下班卡可能與加班時段重疊屬預期）|
| GET | `/attendances/today` | `attendances:read` | 今日打卡紀錄（當前使用者；**2026-10 另含 `projectAllocations: [{ projectId, projectCode, projectName, percentage }]`**（依 SortOrder，無則 `[]`，打卡類端點回傳的同一 DTO 亦含）；含 `todayLeaves` 陣列：當日所有已核准請假時段，供前端顯示提示與 disable 按鈕；含 `canOvertimeWithoutClockOut` 旗標：今日免下班卡即可打加班開始，與 overtime-start 的放行判定同源；**另含 `canStartOvertimeNow` / `overtimeStartNotBefore`**：現在是否已可打加班開始卡（一般上班日須在應下班時間與實際下班卡之後）及最早可打時間，與 overtime-start 擋件共用 `ComputeOvertimeNotBefore`；無打卡紀錄時回傳 `Id=0` 空殼仍含請假資訊） |。**切換後另回**：`flexibleEnabled` / `dayType` / `isActivityAssignee` / `canClockInOut` ＋ `clockLockReason`（日別鎖定的結果與說明）/ `expectedClockOutTime` / **`lateAfter`**（遲到界線，2026-10-06：超過即須於上班打卡帶 `reason`＝遲到原因）。⚠ 前端**不自行重組日別規則**，只吃這些旗標
| POST | `/attendances/clock-challenge` | `attendances:write` | 取得一次性打卡挑戰碼（body `{ action }`，`action` ∈ clock-in / clock-out / overtime-start / overtime-end）；回 `{ token, minWaitMs, expiresInMs }`，簽發後至少 3 秒、5 分鐘內、限用一次（防機器人打卡，2026-10，見 [attendance-clock-rules.md §防機器人打卡](business/attendance-clock-rules.md#防機器人打卡2026-10-hotfix)） |
| POST | `/attendances/clock-in` | `attendances:write` | 上班打卡（**GPS 必填（2026-11 恢復，缺漏回 400 `no_gps`）+ `challengeToken` 必填**（防機器人打卡，四個打卡動作皆同），另可帶 `accuracy`；**`turnstileToken`** 是否必填依 `Turnstile:Mode`（enforce 時必填）；落在已核准請假 `[StartDate, EndDate)` 區間內會回 BadRequest）。**四週彈性工時切換後**另加：依當日日別鎖定（例假日全鎖／休假日鎖／國定假日僅活動日預定人力解鎖）、08:30 前不開放（請上午半天假者不受此限）、超過 09:30 記 `IsLate`（出差亦同；`isBusinessTrip` 為純標記，不需出差單；勾出差時 `businessTripLocation` 出差地**必填**（上限 100 字；未帶沿用當日既有值，兩者皆空回 400；四個打卡動作皆同，2026-12-29）） |
| POST | `/attendances/clock-out` | `attendances:write` | 下班打卡（含 GPS；同上規則）。**2026-10 起 body 必帶 `projectAllocations: [{ projectId, percentage }]`**（至少 1 筆、專案不重複、每筆 > 0 且 ≤ 100、最多 2 位小數、合計精確 = 100、專案須存在且 active，違規回 400 中文訊息；與下班卡同一次 SaveChanges 寫入，見 [project-work-hours.md](business/project-work-hours.md)）。**切換後**另加 `reason` 欄位：以應下班時間 T（＝實際上班打卡 ＋ 9 小時，請上午半天假者 ＋4 小時）為界，`< T` 早退、`[T, T+30分]` 正常、`> T+30分` 逾時；早退／逾時時 `reason` 必填（出差亦同，2026-10-12），否則回 400 |
| PUT | `/attendances/today/project-allocations` | `attendances:write` | 當日修改專案工時佔比（body `{ projectAllocations: [{ projectId, percentage }] }`，整批替換、驗證同 clock-out）。只能改**自己今天、已打下班卡**的那筆（否則 400），隔天起鎖定；回傳同 `GET /attendances/today` |
| GET | `/attendances/missing-project-allocations` | `attendances:read` | 本人待補填專案佔比的日子（2026-10-16）：`IsClockOutAuto=1`、有下班時間、`RecordDate ≥ 上線日`（app setting `ProjectAllocation__StartDate`，未設或未到則恆回 `[]`）、早於今天、尚無佔比；回 `[{ id, recordDate, clockInTime, clockOutTime }]`，日期升冪。前端進系統時據此強制逐日補填，見 [project-work-hours.md](business/project-work-hours.md) |
| PUT | `/attendances/missing-project-allocations` | `attendances:write` | 補填系統補卡日的佔比：body `{ attendanceIds: number[], projectAllocations }`，同一份佔比套用到所有 id；每個 id 須仍在上方清單內（本人、尚無佔比），否則整批 400 —— **只能補一次**。回傳剩餘待補清單 |
| POST | `/attendances/overtime-start` | `attendances:write` | 加班開始打卡（不受請假時段阻擋）。需帶**屬於自己**且當日已核准的加班申請；一般上班日須先打下班卡，**休假日（行事曆 `IsHoliday` / 該年度無行事曆時的六日）或當日全日已核准請假時免下班卡**，且今日無打卡紀錄時自動建立「只含加班時間」的 AttendanceRecord |
| POST | `/attendances/overtime-end` | `attendances:write` | 加班結束打卡（不受請假時段阻擋） |
| PUT/PATCH | `/attendances/{id}` | `reports-attendance:write` | 人工修改出缺勤紀錄（上下班 / 加班起訖）。權限碼控管「誰能改」，Handler 內另套**部門可見性 scope** 控管「能改誰」（與 `GET /attendances` 同範圍，讀得到才改得到，非同範圍回 403）。`Remark` 於「未打下班卡」的列即為 HR 填寫的原因（報表紅字轉綠字） |。**2026-10**：不可修改自己的紀錄（403，Superadmin 除外）；下班須晚於上班、加班結束須晚於開始；每次實質修改寫 `AttendanceAuditLogs`，並設 `IsManuallyAdjusted`（不再清除系統補卡標記）；修改加班起訖會重算該日已核准加班單的 `SettledHours`
| POST | `/attendances/backfill` | `reports-attendance:write` | **缺勤補登**（2026-12）：body `{ userId, recordDate, clockInTime, clockOutTime, remark }` 皆必填，替缺勤日（報表 `rowKind=absent`）建立打卡紀錄並寫 `AttendanceAuditLogs`；非缺勤日回 400。對象限制同 `PATCH /attendances/{id}`（不可補自己的 / 職級須高於對方 / 部門 scope）。見 [attendance-clock-rules.md §缺勤補登](business/attendance-clock-rules.md) |
| PATCH | `/attendances/{id}/overtime-recognition` | `reports-attendance:write` | **加班超時認定**（2026-11）：加班打卡時數 > 申請時數時，人事登錄 `{decision: recognized｜rejected, supervisorName, reason}`。認定時數由後端計算（min(打卡時數, 當日上限)）；限制同上一列（不可處理自己的 / 職級須高於對方 / 部門 scope），認定時重驗每月・每期加班上限。`GET /attendances` 每列另帶 `overtimeExcess`（未超時為 null）。見 [attendance-clock-rules.md §加班超時認定](business/attendance-clock-rules.md) |

> **請假時段阻擋規則**：上下班打卡以 `Clock.Now`（Asia/Taipei）比對員工 `LeaveRequests` 中 `ApprovalStatus='approved'` 的紀錄，落在 `StartDate <= now < EndDate` 半開區間內即阻擋並回含請假單編號 / 假別 / 時段的錯誤訊息。半天 / 小時請假時段已編碼於 datetime，時段外仍可打卡（如上午半天請假，下午可打上班卡；09:00–12:00 病假，12:00 整點可打卡）。加班打卡不套用此規則。實作於 [Api/Handlers/AttendanceHandler.cs](../Api/Handlers/AttendanceHandler.cs) `EnsureNotOnLeaveAsync`，Dapper SQL 於 [Api/Services/Dapper/AttendanceReadService.cs](../Api/Services/Dapper/AttendanceReadService.cs) `GetActiveLeaveAtAsync`。

## 個人排班（四週彈性工時 ‧ 功能 A）

> **狀態**：後端已實作、**制度尚未切換**（`SystemSetting.FlexibleWorkStartDate` 為 null 時全系統維持舊制）。
> 規格見 [flexible-work-hours.md](business/flexible-work-hours.md)。

| Method | 路徑 | 權限 | 說明 |
|---|---|---|---|
| GET | `/shift-schedules?year=&month=[&userId=]` | `shift-schedule:read` | 某人某月的排班月曆。回傳每日 `dayType`（`work` / `rest_day` / `statutory_off` / `public_holiday`）、`holidayName`、`readOnly`、活動日疊加旗標（`isActivityDay` / `activityTitle` / `isActivityAssignee`，取自第一筆）與 **`activities[]`**（2026-10-01：該日全公司全部活動 `{id, title, departmentName, createdByName, isAssignee, assigneeNames[]}`，本人被指派者在前；`POST /shift-changes/preview` 等改班月曆同樣帶回）、**鎖定原因 `lockReason`（`activity` / `leave`）與假別 `leaveLabel`**（2026-09-28：本人的活動日與已請假日唯讀、不得排休），以及 `editable` / `editMode`（`open` / `grace_period` / `same_day_only` / `closed`；開放期＝**前三個月 10 日 ～ 前一個月 25 日**，2026-10-06 起）與 **`validation`**（擋存判準結果，**進入畫面即顯示**，不可等到按儲存才報錯），以及 **`adjacentDays`**（2026-09-29：前月月底與次月月初各 13 天 `[{date, dayType, holidayName}]`，`dayType=null` ＝ 該月未定案，與跨月檢核同一份資料，供月曆對照）。帶 `userId` 看別人：未持 `shift-schedule:view-all` 者僅限 `ProjectAccessScope` 涵蓋的部門 |
| GET | `/shift-schedules/adjustments` | `shift-schedule:read` | 本人**未確認**的「活動日覆蓋班表」通知（`ShiftScheduleAdjustment`，2026-09-29）：`[{id, date, activityTitle, originalDayType, relocatedTo, createdAt}]`，`relocatedTo=null` ＝ 待補排。對象一律取 JWT sub |
| POST | `/shift-schedules/adjustments/ack` | `shift-schedule:read` | 「我知道了」：把本人所有未確認的通知標為已讀，回 `{count}` |
| PUT | `/shift-schedules` | `shift-schedule:write` | 整月整批替換。body `{ year, month, days: [{ date, dayType }] }`，只需送非上班日的格子。**國定假日格送了會被靜默丟棄**（唯讀、不佔配額；**彈性休假日比照國定假日**，2026-09-29 改回）；活動日／已請假日排為例假或休假回 400；上班日**不落地**（查無紀錄即上班日）。未通過擋存判準回 400 並列出全部原因 |

> **擋存判準（單一真相 [Api/Common/ShiftScheduleValidator.cs](../Api/Common/ShiftScheduleValidator.cs)）**：
> `例假至少 4 天 ∧ 連續上班 ≤ 12 天 ∧ 任意連續 14 天內 ≥ 2 天例假` ⇒ 可儲存。
> **休假未排滿只警示、不擋存**。休假應排天數 `validation.requiredRestDay` ＝ `requiredOffDays`（例＋休合計，8／31 日曆月 9）− max(4, 已排例假)
> —— **多排的例假由休假轉入**（2026-09-29，因滾動 14 天規則一年須 52 天例假、每月 4 天只有 48 天）。滾動 14 天視窗會**跨月**，計算時併入前月月底與次月月初的已定案班表；
> 次月尚未排定則該側不檢核（未知的日子不可當成上班日，否則會誤擋）。
> ⚠ **空白月曆的第一次儲存必然被擋**（全月皆上班日 → 關卡 A／B 必不過），為預期行為。

> **開放期（單一真相 [Api/Common/ShiftScheduleWindow.cs](../Api/Common/ShiftScheduleWindow.cs)）**：
> 每月 10 日 00:00 ～ 25 日 23:59 排**次月**；當月僅可於**當日 08:30 前**調整**當天**一格（臨時調休，仍受擋存判準約束）；
> 歷史月份唯讀。當月到職者另有寬限期 ＝ `User.CredentialsSentAt` 起 3 個**工作天**（以 `CalendarDay` 判定，**刻意不用個人班表** —— 新人當月本來就沒班表）。
> 開放期結束後的異動一律走〈改班申請〉送簽。

> **排班一律只能排自己的**（代排會讓「誰排的」失去意義，且改班申請的簽核對象會錯亂），帶他人 `userId` 送 PUT 回 403。


## 改班申請（四週彈性工時 ‧ §3.5.2）

開放期（10–25 日）結束、班表定案鎖定後的異動途徑。唯一不需簽核的例外是「當日 08:30 前調整當天狀態」。

| Method | 路徑 | 權限 | 說明 |
|---|---|---|---|
| GET | `/shift-changes` | `shift-schedule:read` | 自己的改班申請清單（分頁）。簽核者從〈簽核作業〉進入 |
| GET | `/shift-changes/changeable-dates?year=&month=` | `shift-schedule:read` | 可申請改班的日期（逐日現況 + 目前配額）。已排除國定假日、過去日期與被其他進行中改班單佔用的日期 |
| POST | `/shift-changes/preview` | `shift-schedule:write` | **試算（不寫入，2026-09-28）**：body `{ year, month, dates: [{ date, toDayType }], excludeRequestId? }`，回 `ShiftChangeMonthViewDto`（套用後整月 `days` + `changes` 原→新 + `validation`，與個人排班同一套檢核含活動日／請假鎖定）。表單每點一格呼叫一次 |
| POST | `/shift-changes` | `shift-schedule:write` | 新增草稿。body `{ year, month, reason, dates: [{ date, toDayType }] }`。**同一人同一月份已有進行中（草稿／簽核中／退回）的單回 400** |
| GET | `/shift-changes/{id}` | `shift-schedule:read` | 詳情（授權走 `RequestViewAccess`，不符回 404），含 `view`（套用後整月月曆 + 檢核） |
| PUT/PATCH | `/shift-changes/{id}` | `shift-schedule:write` | 修改草稿 / 退回單；可帶 `year` / `month` 換月份（同月一張規則同樣適用） |
| PATCH | `/shift-changes/{id}/submit` | `shift-schedule:write` | 送簽（取號 `SC-yyyyMMdd-NNN` + 寫 `SubmittedAt`）。**套用後班表不合規回 400**；同月已有簽核中／退回的另一張單亦回 400 |
| DELETE | `/shift-changes/{id}` | `shift-schedule:write` | 刪除草稿（一併清三張多型足跡表） |

> ⚠ **與銷假申請的關鍵差異**：銷假借用請假的流程設定（`ResolveApprovalItemIdAsync("leave", …)`），
> 改班以**自己的 `ApplicationType`** 解析 —— §3.5.2 的逐部門六條路線要靠管理員建 6 個 `ApprovalItem`。
> 連帶要求前端 `approval-list.ts` 的 `appTypeOptions`（硬式清單）必須含 `shift_change`。

> **核准後才寫入班表**：未核准前 `ShiftScheduleDay` 完全不動，故退回 / 拒絕都不需要任何回滾。
> `toDayType = work` 時是**刪除**該日排班列（全站語意：查無紀錄即上班日）。

> **送單時擋件**：國定假日不可變更、「原本就是該日別」不需申請、日期須落在該年月內。
> `FromDayType` 為**送單當下的快照**，供簽核者看到「原本是什麼」，不必自己去查班表。

> **權限沿用 `shift-schedule:*`**，不新增權限碼（比照銷假沿用 `leave-requests:*`）。


## 排班提醒（四週彈性工時 ‧ §3.5）

| Method | 路徑 | 權限 | 說明 |
|---|---|---|---|
| POST | `/shift-schedule-reminders/run?kind=…[&send=true]` | Superadmin（Handler 內驗 `is_superadmin`） | 手動觸發排班提醒。`kind` ＝ `schOpen` / `schPending` / `schDeadline` / `schAuto`。**預設乾跑**：只回收件人名單、不發送、不寫紀錄；要真的推播必須明確帶 `send=true` |
| POST | `/shift-schedule-reminders/auto-schedule?year=&month=[&userId=][&apply=true]` | Superadmin | 補跑自動排班。**預設乾跑**，要真的寫入必須帶 `apply=true`。與 26 號排程的差別：**不發任何通知** —— 排程沒跑到要補救時，通知與排班該分開處理 |
| GET | `/shift-schedule-reminders/auto-schedule-preview?year=&month=[&userId=]` | Superadmin | **唯讀**預覽自動排班結果：每位逾期者排出來的例假／休假日期，以及**排不出合法班表**者與其原因 |
| GET | `/shift-schedule-reminders/clock-out-preview?at=HH:mm` | Superadmin | **唯讀**預覽個人化下班提醒：今天誰打了上班卡沒打下班卡、各自的提醒時點、此刻誰會被推、誰因每人每日去重而跳過；另回 `customClockInRows`（自訂上下班時段者的上班提醒時點，2026-09-30）。`at` 可模擬時刻，不必等到 17:33 才驗得了 |

> ⚠️ **手動觸發為何預設乾跑**：這支端點的作用就是對外發 LINE，誤觸會讓真實同仁收到看不懂的通知，
> 而 **LINE 不支援撤回已送出的推播**。安全的那一邊才該是預設值。
> 本機 `local.settings.json` 內的 LINE token 是**真的會送出訊息**的，測試前務必確認。


## 活動日（四週彈性工時 ‧ §3.2）

主管（各部門協理）於活動 3 個月前預先排定日期並勾選預定人力，讓同仁排班時看得到。

| Method | 路徑 | 權限 | 說明 |
|---|---|---|---|
| GET | `/activity-days?year=&month=[&departmentId=]` | `activity-days:read` | 某月的活動日清單（含預定人力、是否落在國定假日）。套用 `ProjectAccessScope` 部門可見性 |
| POST | `/activity-days` | `activity-days:write` | 新增。body `{ date, departmentId, title, assigneeUserIds[] }` |
| PUT | `/activity-days/{id}` | `activity-days:write` | 更新／**改期**。不受 10–25 日開放期限制（活動得因業主通知或天氣因素變更），但**原活動日已過則不可改期** |
| DELETE | `/activity-days/{id}` | `activity-days:write` | 刪除（預定人力走 Cascade） |

> **活動日是疊加旗標，不是第 5 種日別**：同一天可以既是「上班日」又是「活動日」，
> **也可以壓在國定假日上**（2026-09-17 決議 —— 假日活動本來就會排在國定假日）。
> 做成第 5 種狀態會讓自動排班的「跳過活動日」與配額計算互相打架。

> **活動日優先（2026-09-29 改，推翻「不自動改寫個人班表」）**：POST / PUT 存檔時，預定人力當天若排了例假／休假，
> 由 `ActivityScheduleOverrideService` 改為上班日並把少掉的那一天自動補排到當月最近的合法日子
> （找不到則只改上班日、待同仁補排），每筆落一列 `ShiftScheduleAdjustment` 並以鈴鐺通知本人。
> 回應 `adjusted[]` 列出本次覆蓋（`{userId, userName, date, originalDayType, relocatedTo}`，`relocatedTo=null` ＝ 待補排），
> `affected[]` 列出覆蓋後班表**仍**不合規的同仁。國定假日上的活動日**不覆蓋**（國定假日不入表，本來就無衝突）；
> 過去日與今天不處理；改期／移除預定人力時**不還原**先前的覆蓋。見 [flexible-work-hours.md §3.2](business/flexible-work-hours.md)。

> **寫入範圍**：`activity-days:write` ＋ 只能排定 `ProjectAccessScope` 涵蓋的部門。
> **不得硬編 `JobTitle.Level` 判定「協理」**（組織改制後職級對應會漂移，前例見 `'FIN'` 硬編碼事故）。


## 報表（Reports）

三個報表（出缺勤、加班、請款）共用「日 / 週 / 月」三選一時段模式。前端 segmented control 切換模式後，依使用者輸入計算 `dateFrom` / `dateTo`（皆 `YYYY-MM-DD`，inclusive）送出；後端統一接 `dateFrom` / `dateTo`（取代舊有的 `year` / `month`）。週為 ISO 8601（週一→週日），共用工具於 [Admin/src/app/features/admin/reports/utils/date-range.ts](../Admin/src/app/features/admin/reports/utils/date-range.ts)。

| Method | Path | 說明 |
|--------|------|------|
| GET | `/attendances` | 出缺勤紀錄列表（共用上方出勤打卡端點，篩選參數：`employeeId / dateFrom / dateTo / export`；含請假虛擬列，詳見上方說明）。權限：`reports-attendance:read`；列上的人工修改另需 `reports-attendance:write` |
| GET | `/reports/overtime` | 加班紀錄報表（已核准的加班申請 + 實際打卡時數，篩選參數：`employeeId / projectId / dateFrom / dateTo`；`projectId` 以 `OvertimeRequestProjects` 的 `EXISTS` 子查詢篩選。每列回 `projects[]` 含各案時數，維持「一張加班單一列」；另回 `compensationType` / `overtimePayAmount`，供 HR 直接分辨哪些加班已轉現金。**欄位級權限**：`overtimePayAmount` 另需 `reports-overtime:amount`，缺該碼者回 `null`，頁面照進、時數與補償方式照看。`?export=true` 時 `pageSize` 上限放寬至 5000（一般為 100），供 Excel 匯出一次取回整段區間） |
| GET | `/reports/work-hours?dateFrom=&dateTo=&departmentId=&projectId=` | **工時總表**（2026-10）：`reports-work-hours:read`。員工 × 專案彙總，回 `[{ departmentName, employeeId, employeeName, projectId, projectCode, projectName, hours }]`，`projectId = null` 為「未分配」；每天固定 8 小時 × 佔比%，不看實際打卡時間、不扣請假、加班不併入；期間缺省本月、跨度上限 400 天；部門 scope 套在員工部門；帶 `projectId` 時不列未分配；排序＝專案代號自然序、未分配最後、部門、員工姓名。見 [project-work-hours.md](business/project-work-hours.md) |
| GET | `/reports/work-hours/daily?dateFrom=&dateTo=&departmentId=&projectId=` | `reports-work-hours:read`。逐日明細（供 Excel 第二張工作表），回 `[{ date, departmentName, employeeId, employeeName, projectId, projectCode, projectName, percentage, hours, isAutoClockOut }]`（`percentage` 未分配為 `null`），依 日期 → 員工 → SortOrder 排序 |
| GET | `/reports/compensatory?dateFrom=&dateTo=` | 加班補休時數總表（2026-10）：一位員工一列、不分頁；期間取得的 ×1.34 / ×1.67 / ×2.67 級距時數與合計、期間已休、截至今日待補休、金額，以及**迄日所屬年度的特休天數 / 已使用**（`annualYear` / `annualTotalDays` / `annualUsedDays`，2026-11-24）。權限**沿用** `reports-overtime:read`，`amount` 另需 `reports-overtime:amount`（缺者回 `null`）；部門 scope 同加班紀錄；期間缺省為本月、跨度上限 400 天 |
| GET | `/reports/payment` | 款項統計報表（依類別查詢 6 種付款相關申請）。**必填** `category`（白名單：`all` / `payment` / `advance` / `writeoff` / `travel-payment` / `travel` / `travel-writeoff`，未帶或不合法 → 400）。`all` = 全部，6 種類別主查詢 `UNION ALL` 後依 `CreatedAt DESC` 分頁；明細依各列 `SourceCategory` 分組撈回對應子表。篩選參數：`dateFrom / dateTo / paymentStatus`（**2026-09 由二態擴成四態**：空＝全部／`unpaid` 完全沒撥／`partial` 部分撥款／`paid` 全部撥款。⚠ `unpaid` 的語意已改變 —— 原本是「非全額撥款」含部分撥款）；`{主表}.CreatedAt` 為 DATETIME，`dateTo` 用 `< DATEADD(day, 1, @DateTo)` 半開區間涵蓋當日 23:59:59。沖銷類無 installments，`paymentStatus` 被忽略（`all` 時此忽略行為一致）。權限：`reports-payment:read`，**不**需要各別 `xxx-requests:read`。 |
| GET | `/reports/payment/due` | **待撥款清單（2026-09 新增）**：依**預計撥款日**查出各期，**一期一列**（同一張單有多期就拆多列），供財務排款。參數：`category`（同上白名單；`travel-writeoff` 無 installments 表，一律回空清單）／`dueFrom` / `dueTo`（比對 `CAST(i.ExpectedDate AS DATE)`）／`installmentStatus`（`unpaid` 預設 / `paid` / `all`，白名單正規化，非法值退回 `unpaid`）／`page` / `pageSize`。**只含 `ApprovalStatus = 'approved'`** —— 撥款明細端點僅開放 approved，列出 pending 的單會讓財務點進去卻填不了實際撥款日。回傳的 `applicationType` 是 **snake_case**（`payment_request` / `advance` / `travel` / `travel_payment` / `write_off`），供前端直接組簽核作業網址 `/admin/approval-tasks/{type}/{id}/review`，**與本報表其他端點的 kebab 命名不同**。部門可視範圍同其餘兩支。權限：`reports-payment:read`。 |
| GET | `/reports/payment/export` | 款項統計匯出（不分頁、**一列一明細**：主表 LEFT JOIN 對應子表（InvoiceItems / AdvanceRequestItems / WriteOffItems / TravelPaymentRequestItems / TravelRequestItems / TravelWriteOffItems），無明細仍輸出 1 列）；參數同上（含 `all`，6 種 export 查詢 `UNION ALL`）；前端依 `category` 對應右側 4 欄表頭（請款/沖銷/出差類別 → 發票號碼/品名/發票日期/金額；預支 → 類別/品名/數量/金額；`all` → 通用 發票號碼/類別、品名、發票日期/數量、金額，明細第 3 欄 per-row 取值）。所有「不適用欄位」皆以 `CAST(NULL AS …)` 明確轉型（裸 `NULL` 會被 SQL Server 視為 int，Dapper 映射 `string?`/`DateTime?` 會拋型別轉換例外 → 500）。 |
| GET | `/reports/shift-schedule?year=&month=[&departmentId=]` | `reports-shift-schedule:read` | **〈出勤／排休總覽表〉**（四週彈性工時功能 B）：一人一列 × 當月每日一欄，回 `rows[].cells[]`（`dayType` ＋ `isActivityDay` / `isActivityAssignee` 疊加旗標）、每列配額統計與 `quotaSatisfied`，以及表尾 `dayStats[]`（每日 `workingCount` ＋ `noCoverage`）。**不分頁**（一次回完整表格才畫得出橫向月曆，匯出由前端用已載入資料產 Excel，同 payroll 做法）。可見範圍與 §3.1 同一套：持 `shift-schedule:view-all` → 全公司，否則受 `ProjectAccessScope` 限制。⚠ `noCoverage` 只在**週一至週五**且非國定假日時成立 —— 週末與國定假日本來就可能全員休假 |
| GET | `/reports/project-water-level` | 專案水位表。回傳 `DisbursedAmount` = 四種支出加總：① 請款已撥分期（PaymentRequest 非 draft + Installment.PaidAt 非 null）② 已核准預支沖銷 GrandTotal（透過 AdvanceRequest.ProjectId）③ 出差請款已撥分期 ④ 已核准出差沖銷 GrandTotal（透過 TravelRequest.ProjectId）。`Percentage` / `TotalPercentage` 皆以 `DisbursedAmount` 計算（分母為 0 / NULL 時回 `null`，前端顯示「—」）。**2026-07 起回傳可見範圍內的全部專案**（原本 `DisbursedAmount = 0` 不回傳，導致尚無撥款紀錄時整張表空白）。篩選參數：`year / status`；套用部門可見性。權限：`reports-project-water-level:read`（進得了報表）＋**欄位級 `reports-project-water-level:total`**：沒有後者時 `TotalPercentage` / `PreImportUsedAmount` / `RemainingAmount` 一律回 `null` / `0`（三者皆為總水位的原料，不可只藏百分比），`Percentage` / `ContractAmount` / `DisbursedAmount` 照常回傳。 |

## 打卡提醒（手動觸發 + 紀錄查詢，僅 Superadmin）

| Method | Path | 說明 |
|--------|------|------|
| POST | `/admin/attendance-reminder/run?type=clockIn\|clockOut` | 繞過時點與週末檢查，強制對符合條件的員工推播 LINE 打卡提醒（除錯用），回傳 `recipientCount/pushedCount/failureCount/batchId` |
| GET | `/admin/attendance-reminder-logs` | 推播紀錄列表（分頁 + 篩選：日期區間、提醒類型、結果、失敗原因、員工、觸發來源） |
| GET | `/admin/attendance-reminder-logs/stats` | 統計卡資料（今日推播數 / 失敗數 / 批次 tick 數 + 最近 7 天趨勢） |
| GET | `/admin/attendance-reminder-logs/batches/{batchId}` | 同一批次（同一次 tick）所有紀錄，含 batchStart |
| GET | `/admin/attendance-reminder-logs/{id}` | 單筆紀錄詳情 |
| POST | `/admin/payment-reminder/run` | 手動觸發撥款日將屆提醒（除錯用，回傳 `batchId/upcomingItemCount/financeUserCount/successCount/skippedAlreadySent/failureCount`） |
| GET | `/admin/payment-reminder-logs` | 撥款提醒推播紀錄列表（分頁 + 篩選：日期區間、結果、觸發來源、財務人員）|

> 自動排程：
> - `AttendanceReminderFunction`（TimerTrigger）執行打卡提醒，cron 由 `AttendanceReminderCron` 控制
> - `PaymentReminderFunction`（TimerTrigger）每日 09:00 (Taipei) 執行撥款日將屆提醒，cron 由 `PaymentReminderCron` 控制；提前天數由 `SystemSetting.PaymentReminderDaysBefore` 控制（預設 3 天）；推播給財務體系部門（AC/FIN/Jabez HQ/CEO）全員，沿用 `ApprovalEmailEnabled` + `ApprovalLineEnabled` 開關
> 所有 GET 紀錄查詢端點透過 `AppRouter.IsSuperAdminRoute` 守門，僅 Superadmin 可見。

## 勞健保級距

| Method | Path | 說明 |
|--------|------|------|
| GET | `/insurance-brackets` | 級距列表 |
| GET | `/insurance-brackets/lookup?salary=xxx` | 根據薪資查詢對應級距（向上取最近級距） |
| POST | `/insurance-brackets` | 新增級距 |
| GET | `/insurance-brackets/{id}` | 取得單筆級距 |
| PUT/PATCH | `/insurance-brackets/{id}` | 更新級距 |
| DELETE | `/insurance-brackets/{id}` | 刪除級距 |

## 人事薪資

| Method | Path | 說明 |
|--------|------|------|
| GET | `/payroll?year=YYYY&month=MM` | 月薪計算（動態計算，不存 DB） |

## 當前使用者聚合資訊（Me）

| Method | Path | 說明 |
|--------|------|------|
| GET | `/me/notification-counts` | 鈴噹通知件數聚合：回 `{approvals, myRequests, recentApprovals, shiftAdjustments}`（`shiftAdjustments` ＝ 本人班表被活動日覆蓋、尚未確認的筆數，2026-09-29 新增）。`approvals` / `myRequests` 為 9 種申請類型 → 件數的 dictionary（前者走 reviewer 過濾，後者統計當前使用者送出且狀態為 `pending` / `returned` 的件數）。`recentApprovals` 為當前使用者「最近 10 分鐘內被核准」的單清單 `[{type, id, approvedAt}]`，供前端輪詢時比對時間戳跳「已核准」toast（後端無狀態，去重由前端 localStorage 處理）。登入即可呼叫；前端每 60 秒輪詢（分頁背景暫停） |
| GET | `/me/user` | 員工查看**自己**的帳號資料（回傳與 `/users/{id}` 同型別 `UserDetailDto`，含薪資 / 加給 / 勞健保覆寫 / 各證明檔 URL / 頭像 / 簽名 / 部門 / 職稱）。從 JWT `sub` 取自身 id，**登入即可，不需 `users:read`**。供「個人資訊」唯讀頁用。**刻意不套薪資欄位級權限**：員工看自己的薪資是既有需求 |
| GET | `/me/profile` | 員工查看**自己**的人事資料卡（回傳與 `/users/{id}/profile` 同型別 `EmployeeProfileDetailDto`，含 9 張子表 + 健保眷屬）。**登入即可，不需 `users:read`**，且**刻意不套薪資欄位級權限**（自己的薪資調整歷史照常回傳） |
| GET | `/me/payroll?months=12` | 員工查看**自己**近 N 個月的薪資明細（`months` 預設 12、clamp 1~24；回 `MyPayrollHistoryDto`＝`{months:[{year, month, isCurrentMonth, payroll}]}`，`payroll` 與 `/payroll` 同型別 `EmployeePayrollDto`）。**登入即可，不需 `payroll:read`**，端點不接受 employeeId 參數故無法查別人。逐月呼叫 `CalculateMonthlyPayrollAsync(y, m, userId)`，**薪資為即時重算、無月結快照**（底薪 / 加給取自 `Users` 表當下的值），到職日之前的月份不列入。供「個人資訊」→「過往薪資」Tab 用 |
| GET | `/me/attendances?dateFrom=&dateTo=&page=&pageSize=` | 員工查看**自己**的出缺勤紀錄（2026-11，頭像下拉「個人出缺勤」）。回傳與 `GET /attendances` 同型別 `PagedResult<AttendanceRecordDto>`、同一份合併（打卡 ∪ 請假 ∪ 缺勤 ∪ 颱風假，走 `AttendanceLeaveMerger`）。**權限 `attendances:read`**（`me` 路由中唯一有權限碼者：能打卡才有出缺勤可看），不需 `reports-attendance:read`；對象取 JWT `sub`、**忽略 `employeeId` 參數**，不套部門 scope。未帶日期預設近一個月，區間上限 400 天，`pageSize` 上限 100、無匯出模式。**抹除管理端欄位**：`remark`（HR 備註）恆為 null，`overtimeExcess` 的 `supervisor` / `reason` / `handledByName` 恆為 null（認定結果與時數照回）。兩支出缺勤清單（本端點與 `GET /attendances`）的每列皆含 **`overtimeHours` / `isOvertimeHoursSettled`**（2026-11「加班時數」欄：已結算加班單取 `SettledHours`，否則為打卡起訖時數，起訖缺一為 null）與 **`overtimeRequestStatus`**（2026-11-24：當日加班單狀態 approved / pending / null，綁定或同人同日；非 approved 時前端提示「不計時數」） |
| GET | `/me/annual-leave` | 員工查看**自己**的特休（2026-11-24，「個人資訊」特休卡）：與 `/leave-requests/annual-quota` 同一支、回傳同型別，**只需登入** |
| GET | `/me/compensatory-hours` | 員工查看**自己**目前的補休時數（2026-10，「個人資訊」補休卡）：與 `/leave-requests/compensatory-hours` 同一支、回傳同型別，**只需登入、免 `leave-requests:read`** |
| GET | `/me/files/{container}/{fileName}` | 員工自助讀取**自己的** PII 檔案代理。白名單容器：`id-cards` / `education-proofs` / `passbooks` / `indigenous-proofs` / `low-income-proofs` / `disabled-proofs` / `avatars` / `signatures`；非白名單回 404。安全機制：`fileName` 必須以自身 `userId` 開頭（後接 `.` 或 `_`），否則 403，避免員工竄改 fileName 讀他人檔案。**登入即可，不需 `users:read`**（管理端 `/files/<container>` 仍需 `users:read`） |

## LINE 綁定 / 推播用量

| Method | Path | 說明 |
|--------|------|------|
| GET | `/line/bind-url` | 產生 LINE OAuth URL（含 state 防 CSRF） |
| POST | `/line/bind` | 用 OAuth code 換取 LINE userId 並綁定 |
| POST | `/line/unbind` | 解除 LINE 綁定 |
| GET | `/line/binding-status` | 查詢當前用戶 LINE 綁定狀態 |
| GET | `/line/quota` | 查詢 LINE Messaging API 月度推播用量（`type` / `limit` / `used` / `remaining`），需 `line-quota:read` 權限；Dashboard「LINE 推播用量」卡片使用 |
| GET | `/gemini/usage` | 本月 Gemini 呼叫次數與 token 合計（系統自行累計的 OCR 呼叫，含依來源分組），權限沿用 `line-quota:read`；Dashboard「Gemini 使用量」卡片使用（2026-11） |

## 檔案代理（Blob Storage）

| Method | Path | 說明 |
|--------|------|------|
| GET | `/files/signatures/{fileName}` | 簽名檔代理（PDF 匯出用；**2026-10 起需登入**） |
| GET | `/files/avatars/{fileName}` | 頭像代理（公開，topbar 顯示用） |
| GET | `/files/indigenous-proofs/{fileName}` | 原住民證明文件代理（需 `users:read`，HR 敏感 PII） |
| GET | `/files/low-income-proofs/{fileName}` | 低收入證明文件代理（需 `users:read`，HR 敏感 PII） |
| GET | `/files/disabled-proofs/{fileName}` | 身心障礙證明文件代理（需 `users:read`，HR 敏感 PII） |
| GET | `/files/id-cards/{fileName}` | 身分證影本代理（需 `users:read`，HR 敏感 PII） |
| GET | `/files/education-proofs/{fileName}` | 最高學歷證明代理（需 `users:read`，HR 敏感 PII） |
| GET | `/files/passbooks/{fileName}` | 員工存摺封面代理（需 `users:read`，HR 敏感 PII） |
| GET | `/files/quotes/{*path}` | 報價單代理（需 JWT，免特殊權限，與 vendor-passbooks 同層的一般業務檔案；blob name 含日期子路徑 `yyyy/MM/{guid}{ext}`，故 path 為多段） |
| GET | `/files/request-attachments/{*path}` | 整單批次附件代理（需 JWT，免特殊權限；一般請款 / 預支沖銷 / 預審 共用；blob name 含日期子路徑，path 為多段） |
| GET | `/files/{invoices\|advance-files\|write-off-invoices\|travel-write-off-invoices}/{*path}` | 明細憑證代理（2026-10，需 JWT、免特殊權限）：前端平常仍直接用 blob 原始網址，此代理只供預覽 HEIC 時取 bytes 轉 JPEG（避開 Storage CORS）；Content-Type 額外容許 `application/octet-stream`（舊資料存的是瀏覽器回報的型別） |

## 員工人事資料卡（HR Profile）

| Method | Path | 說明 |
|--------|------|------|
| GET | `/users/{id}/profile` | 取得員工人事資料卡（EmployeeProfile + 9 張子表）。Profile 不存在時回傳預設空殼。**欄位級權限**：無 `users:salary-read` 者 `salaryAdjustmentRecords` 回 `[]`，其餘 8 張子表照常 |
| PUT | `/users/{id}/profile` | 整批更新員工人事資料卡（multipart：`payload` JSON + `idCardFront` / `idCardBack` / `highestEducationProof` / `bankBookImage` / `bankBookImage2` 檔案 + `removeIdCardFront` / `removeIdCardBack` / `removeHighestEducationProof` / `removeBankBook` / `removeBankBook2` 旗標；兩張存摺封面對應第一 / 第二銀行帳戶，blob 命名 `{userId}_passbook{ext}` / `{userId}_passbook2{ext}`）。9 張子表整批替換；薪資調整紀錄會自動同步「最新生效底薪」回 `User.BaseSalary`。**欄位級權限**：`salaryAdjustmentRecords` 為**條件式**整批替換 —— 缺 `users:salary-read` 或 payload 省略該 key（`null`）時整段跳過（既有薪資歷史不刪不改、也不做 User 同步）；送 `[]` 才是清空。**改自己**且無 `users:salary-self-write`（非 Superadmin）：`salaryAdjustmentRecords` 一律當「不變更」（2026-12） |

> 員工要查看**自己**的人事資料卡（唯讀，免 `users:read`）改走 [`/me/profile` + `/me/user` + `/me/files`](#當前使用者聚合資訊me)（避免管理權限強加到一般員工）。

## 其他

| Method | Path | 說明 |
|--------|------|------|
| GET | `/work-mode` | 四週彈性工時是否已切換（**輕量端點，任何登入者**，免 `settings:read`）。回 `flexibleWorkStartDate` / `isFlexibleActive` / `isHolidayTravelRetired`（假日執行活動是否已退場，含切換後寬限期至 2026-11-05），以及專案工時上線日 `projectAllocationStartDate` / `isProjectAllocationActive`（後者供工時總表選單開關） |
| GET | `/settings` | 取得系統設定 |
| PATCH | `/settings` | 更新系統設定 |
| POST | `/invoice-ocr` | 發票 / 收據 / 交通票根 OCR 辨識（multipart 欄位 `file`，後端透過 Google Gemini API）。**一張圖只辨識一張**（2026-10-20 關閉一圖多張；畫面有多張時只取最清楚者），回傳 `data` 為陣列以維持相容、**最多 1 筆**（`{docType, invoiceNo, amount, invoiceDate, buyerName, buyerTaxId, sellerTaxId}`，無辨識結果回 `[]`）。`buyerName`/`buyerTaxId` 為統一發票買方抬頭/統編（票根固定空字串），供前端比對公司白名單顯示警告；`sellerTaxId` 為賣方（發票專用章）統編，供前端交叉比對——與 `buyerTaxId` 相同時代表 OCR 抄到賣方統編，不跳警告。**`invoiceNo` 後處理**：字軌與數字分開印時合併（`ED 22598786` → `ED22598786`）；統一發票抓到 8 碼純數字且等於 `buyerTaxId` / `sellerTaxId` 時視為誤抓統編欄而清空。登入即可用，不需特殊權限；**每人速率限制**（與 `/quote-ocr` 共用計數：每分鐘 10 次、每日 200 次），超限回 429 |

---

## 行事曆 / 加倍工資日

| Method | Path | 權限 | 說明 |
|---|---|---|---|
| GET | `/calendar-days?year=` | `calendar-days:read` | 指定年份行事曆 |
| POST | `/calendar-days/import?year=` | `calendar-days:write` | 從外部行事曆匯入（**整年 RemoveRange 後重建**；加倍工資日另表存放不受影響） |
| POST / PUT / PATCH / DELETE | `/calendar-days[/{id}]` | `calendar-days:write` / `:delete` | 手動維護單筆 |
| GET | `/calendar-days/double-pay?year=` | `calendar-days:read` | 加倍工資日（選舉投票日等）清單 `{id, date, name, appliesToAll, users:[{userId, name}], electionType}` |
| GET | `/calendar-days/double-pay/ineligible?date=&electionType=` | `calendar-days:read` | 該投票日不具投票權的員工 `[{userId, reason}]`（reason＝「無投票權」/「未滿 N 歲」，不回生日；2026-12），供挑選畫面反灰 |
| POST | `/calendar-days/double-pay` | `calendar-days:write` | 新增 `{date, name, appliesToAll?, userIds?, electionType?}`（electionType＝`election` / `referendum`，未帶＝NULL 不檢查年齡）：日期 ±3 年（`RequestDateGuard`）、不可重複、**不可是國定假日**；`appliesToAll` 未帶＝true（全體）；false＝指定員工（地區性選舉 / 補選，2026-12），`userIds` 至少 1 人、須為存在的非 Superadmin（不限在職）、**須具投票權**（無投票權 / 未達年齡者點名擋下） |
| PUT | `/calendar-days/double-pay/{id}` | `calendar-days:write` | 修改 `{name, appliesToAll, userIds?, electionType}`（2026-12；electionType **必填**，舊資料編輯時須補選）：名單整批替換、全體時清空名單；**日期不可改**（刪除重建）；已過的日子會提醒薪資跟著重算 |
| DELETE | `/calendar-days/double-pay/{id}` | `calendar-days:delete` | 刪除（已過的日子會提醒薪資跟著重算） |

規則見 [business/payroll-formula.md §13](business/payroll-formula.md)。

---

## 天然災害停班（颱風假）

詳見 [business/disaster-day-off.md](business/disaster-day-off.md)。`fetch-logs` / `fetch` 為具體路徑，路由表須排在 `["disaster-days", var id]` 之前。

| Method | Path | 權限 | 說明 |
|---|---|---|---|
| GET | `/disaster-days?from=&to=` | `disaster-days:read` | 清單（含縣市名稱、來源、狀態、影響人數 `affectedCount`） |
| POST | `/disaster-days` | `disaster-days:write` | 手動建立，body `{ date, counties[], segment, isPaid? }`；同日同縣市已有有效紀錄回 400 |
| PATCH | `/disaster-days/{id}` | `disaster-days:write` | 改 `segment` / `isPaid`（觸發請假重算） |
| POST | `/disaster-days/{id}/cancel` | `disaster-days:write` | 取消（保留列，自動抓取不再重建） |
| GET | `/disaster-days/{id}/affected` | `disaster-days:read` | 影響名單 + 被退回時數的假單 + 未設工作地人數 |
| GET | `/disaster-days/fetch-logs?limit=` | `disaster-days:read` | 公告抓取紀錄（含待人工項原文） |
| POST | `/disaster-days/fetch` | Superadmin | 手動抓取一次並套用（忽略更新時間去重） |
| GET | `/me/disaster-day-off` | 登入即可 | 今天本人適用的颱風假；無則 `data = null`（打卡頁提示用） |

相關欄位：Department DTO `county`、User DTO / `GET /me/user` `workCounty`、Settings DTO `disasterDayOffPaidDefault`、出缺勤列 `disasterSegment` / `disasterIsPaid` / `rowKind = disaster`、請假 DTO `disasterAdjustedHours`、薪資列 `disasterUnpaidDays` / `disasterDeduction`、月合計 `totalDisasterDeduction`。

## 跨業務關聯

- 申請類路由業務含義 → [docs/business/application-forms.md](business/application-forms.md)
- 簽核 / 審核任務業務 → [docs/business/approval-flow.md](business/approval-flow.md)
- 請假各 quota 端點業務 → [docs/business/leave-rules.md](business/leave-rules.md)
- 薪資 / 健保眷屬 → [docs/business/payroll-formula.md](business/payroll-formula.md) / [docs/business/hr-profile.md](business/hr-profile.md)
- LINE 綁定流程 → [docs/business/line-integration.md](business/line-integration.md)
- 打卡提醒排程 → [docs/business/attendance-reminder.md](business/attendance-reminder.md)
- 部門可見性影響的端點清單 → [docs/business/department-visibility.md](business/department-visibility.md)
- 輕量端點模式（`/users/lookup`、`/projects/active`、`/approval-items/active` 等）→ [backend-design.md §13](backend-design.md#13-輕量讀取端點模式lightweight-lookup-pattern)
