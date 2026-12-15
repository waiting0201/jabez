# Jabez 前端設計規範

本文件彙整 Jabez Admin 前端的視覺與互動設計規範。**新功能開發或修改頁面前，務必先參考本文件取得對齊樣式**；若與本文件衝突則以本文件為準（CLAUDE.md 同步引用本文件）。

---

## 1. 技術棧

| 項目 | 規格 | 備註 |
|---|---|---|
| 框架 | Angular 21.1 | Standalone Component 為唯一寫法，禁止 NgModule |
| 語言 | TypeScript 5.9 | strict mode 全開 |
| 樣式 | Tailwind CSS v4 + SCSS（component-scoped only） | 主入口 [Admin/src/tailwind.css](../Admin/src/tailwind.css) |
| 狀態管理 | Angular Signals | 禁止用 BehaviorSubject 管 component state |
| 表格 | @tanstack/angular-table | 列表頁一律使用 |
| 圖表 | ApexCharts (ng-apexcharts) | 報表頁使用 |
| 通知 | ngx-toastr | 禁止自製 alert/modal 替代 |
| PDF 匯出 | jsPDF + jspdf-autotable | 中文字型走 [pdf-core.service.ts](../Admin/src/app/shared/services/pdf-core.service.ts) |
| Excel 匯出 | SheetJS (`xlsx`) | 一律**前端產檔**（`XLSX.writeFile()`），後端只回 JSON、不設 Content-Disposition |
| 圖檔壓縮 | [image-compression.service.ts](../Admin/src/app/shared/services/image-compression.service.ts) | HEIC→JPEG / Canvas resize / JPEG quality；PDF passthrough |
| Icon | SVG sprite | `<svg class="sa-icon"><use href="/assets/icons/sprite.svg#NAME"></use></svg>` |
| Modal / Dropdown | @ng-bootstrap | 僅用其行為，CSS class 在 tailwind.css `@layer components` |

> **禁止引入**：Bootstrap 5、node-waves、其他 CSS 框架。

### 1.1 樣式檔案結構

| 檔案 | 內容 |
|---|---|
| [Admin/src/tailwind.css](../Admin/src/tailwind.css) | 主入口：`@layer base / components / utilities`；CIS design tokens；layout vars (`--app-header-height: 5rem`、`--menu-width: 18rem` 等) |
| [Admin/src/styles.scss](../Admin/src/styles.scss) | 僅 `@use 'ngx-toastr/toastr.css';` 一行 |
| `assets/icons/sprite.svg` | SVG sprite 集中管理；新 icon 從 [Feather Icons](https://feathericons.com/) 加入 |

### 1.2 歷史脈絡（重要）

- **2026-02 Bootstrap 5 完整移除**：Bootstrap 5 + node-waves 從 `package.json` 整批 remove；SmartAdmin theme assets 已刪除（`src/assets/sass/`、`src/assets/webfonts/smartadmin/`、`src/assets/css/`）
- **@ng-bootstrap 仍保留**：僅用其 JS 行為元件（`NgbDropdown` / `NgbModal` / `NgbOffcanvas` / `NgbCollapse`）；對應 CSS class 名稱已在 [tailwind.css](../Admin/src/tailwind.css) `@layer components` 重新定義，視覺與行為解耦
- **Bootstrap → Tailwind 間距對照**（移轉舊 component 時用）：Bootstrap `m-3` (1rem) → Tailwind `m-4`；Bootstrap `m-4` (1.5rem) → Tailwind `m-6`
- **App entry 變動**：[Admin/src/app/app.ts](../Admin/src/app/app.ts) 已移除 `Waves.attach` / `Waves.init`（node-waves 已刪除）

---

## 2. CIS 色彩系統

設計 token 全數定義於 [Admin/src/tailwind.css](../Admin/src/tailwind.css) 的 `:root`，PDF 用 RGB 常數位於 `payroll-list.ts` 等 PDF service 的 `CIS` 物件。

### 品牌主色

| Token | 色碼 | 用途 |
|---|---|---|
| `--forest` | `#699F34` | 品牌綠：按鈕、表頭、PDF 裝飾線 |
| `--forest-mid` | `#4A6B3A` | hover 狀態、次要強調 |
| `--forest-light` | `#6B8F5E` | 輔助綠 |

### 中性色 / 強調色

| Token | 色碼 | 用途 |
|---|---|---|
| `--text-primary` | `#525358` | 正文、標題 |
| `--text-secondary` | `#6E6F73` | 標籤、次要文字 |
| `--text-muted` | `#A39685` | 註解、浮水印 |
| `--accent` | `#8C7355` | 連結、焦點框 |
| `--accent-muted` | `#735E42` | 深棕變體 |

### 語意色

| Token | 色碼 | 用途 |
|---|---|---|
| `--green` | `#4A6B3A` | success |
| `--yellow` | `#B8892A` | warning |
| `--red` | `#A04040` | error / 扣款 |
| `--purple` | `#7C5E8C` | info |

### 背景 / 邊框

| Token | 色碼 | 用途 |
|---|---|---|
| `--bg-base` | `#F5F2ED` | 頁面底色 |
| `--bg-surface` | `#FDFAF5` | 卡片、面板 |
| `--bg-elevated` | `#EDE9E1` | 提升區塊 |
| `--border` | `#DDD6C8` | 邊框 |

### 側欄

| Token | 色碼 | 用途 |
|---|---|---|
| `--sidebar-bg` | `#699F34` | 側欄背景（品牌綠） |
| `--sidebar-surface` | `#5B8E2D` | 深一階（子選單底） |
| `--sidebar-hover` | `#78AD42` | hover 回饋 |
| `--sidebar-text` | `rgba(255,255,255,0.92)` | 選單文字 |
| `--sidebar-text-dim` | `rgba(255,255,255,0.58)` | 分類標題 |

### Logo

| 檔案 | 格式 | 用途 |
|---|---|---|
| `assets/img/logo.png` | PNG（透明背景、直式） | 網頁 UI、Topbar、Login 頁 |
| `assets/img/logo.jpg` | JPG（橫式含公司全名） | PDF 薪資明細表抬頭 |

---

## 3. 頁面排版

### 容器寬度

外層一律 `container-fluid py-3`，col 外層包 `<div class="row g-4">`。**所有 `col` 必須包含 `col-12` 基礎以確保手機全寬。**

### RWD 注意事項

- 所有 `col` **必須**包含 `col-12` 基礎（mobile-first 全寬）
- 表格外層 **必須**包 `<div class="table-responsive">`（`overflow-x: auto`），**且 `<table>` 必須另給 `min-w-[…]`**。
  只包 wrapper 不會捲動 —— `.table` 本身是 `width: 100%`，永遠塞得進容器，`overflow-x` 從不觸發，欄位只會被壓扁
- 詳情頁頁頭使用 `flex flex-wrap`，避免按鈕擠成一團
- 同一列多個按鈕需加 `flex-wrap gap-2` 讓窄螢幕自動換行
- 篩選列控制項在手機給 `w-full sm:w-auto`（或 `flex-1 sm:flex-none`），避免 inline `style="width:auto"` 硬擠成一團
- 分頁列一律用標準 pattern：外層 `flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between`，
  手機 `flex sm:hidden` 的 `‹ N / M ›` 簡化 pager + 桌機 `hidden sm:flex pagination` 完整頁碼列。
  頁碼列表走各清單頁檔案內的 `buildPageNumbers(current, total)`（`-1` = 省略號）。
  **注意 `page-link` 的 `.disabled` 只是樣式、不會擋 click**，換頁方法必須自行夾住邊界

### 欄位多的清單：兩種選擇

| 方式 | 寫法 | 適用 |
|---|---|---|
| A. 逐欄隱藏 | `<th>` / `<td>` 掛 `hidden md:table-cell` / `hidden lg:table-cell` / `hidden xl:table-cell` | 次要欄位在手機可以捨棄（user / vendor / payment 等清單） |
| B. 橫向捲動 | `<table class="table table-hover table-sticky-first mb-0 min-w-[…]">` | 每一欄手機也都要看得到（出缺勤紀錄） |
| B'. 橫向捲動 ＋ 釘操作欄 | 再加 `table-sticky-last` | 最後一欄是「操作」按鈕（款項統計的待撥款清單） |

`.table-sticky-first`（定義於 [tailwind.css](../Admin/src/tailwind.css) `@layer components` 的 Tables 區塊）把**第一欄釘在左側**，
橫向捲動到右半邊時仍看得出這列是誰。內部切 `border-collapse: separate`（collapse 下 sticky 儲存格邊框不會繪製），
並補上 sticky 儲存格的 hover 底色（不透明背景會蓋掉 `.table-hover` 的整列變色）。

**`.table-sticky-last`（2026-09 新增）** 與前者對稱，把**最後一欄釘在右側**。
用於最後一欄是「操作」的橫向捲動表格 —— 那欄放的是使用者要按的按鈕，
擺在捲動區最右側等於**預設看不到、每看一列都要先往右捲才點得到**（款項統計的待撥款清單踩過）。
兩者可同時掛（識別欄釘左、操作欄釘右）。

> ⚠ `tfoot` 的合計列常用 `colspan` 合併儲存格，那會讓「最後一個 `td`」不是視覺上的最後一欄，
> sticky 定位到合併後的格子，右下角就會出現一塊沒有背景的空白。
> 故 `.table-sticky-last` 對 `tfoot tr td` 一律 `position: static` ＋ 給底色（合計列本來就不需要釘）。

| 頁面類型 | RWD 寬度 | 範例 |
|---|---|---|
| A. 簡單主檔 | `col-12 col-lg-8 col-xl-6` | department / job-title / permission / insurance-bracket / project |
| B. 複雜主檔 | `col-12 col-xl-8` | user / role / payroll |
| C. 申請表（無明細） | `col-12 col-lg-10 col-xl-8` | leave-request / overtime-request |
| C. 申請表（有明細） | `col-12 col-xl-10` | payment / travel / advance / write-off |
| D. 詳情頁 | `col-12 col-xl-10` | advance-detail / write-off-detail / write-off-overview |
| E. 審核頁 | `col-12 col-lg-10 col-xl-8` | approval-task-review |
| G. 設定頁 | `col-12 col-md-6 col-xl-4`（多欄並排） | settings |

### 頁頭結構

**主檔 / 申請表單（簡單型）：**

```html
<div class="flex items-center gap-2 mb-6">
  <a routerLink="/admin/<list>" class="btn btn-sm btn-outline-secondary">
    <svg class="sa-icon"><use href="/assets/icons/sprite.svg#arrow-left"></use></svg>
  </a>
  <h4 class="mb-0">{{ title }}</h4>
</div>
```

**詳情頁 / 含狀態的頁面（含 badge + 操作按鈕）：**

```html
<div class="flex flex-wrap items-center justify-between gap-2 mb-6">
  <div class="flex items-center gap-2 flex-wrap">
    <a routerLink="/admin/<list>" class="btn btn-sm btn-outline-secondary">
      <svg class="sa-icon"><use href="/assets/icons/sprite.svg#arrow-left"></use></svg>
    </a>
    <h4 class="mb-0">{{ title }} {{ requestNo }}</h4>
    <span [class]="'badge ' + statusClass">{{ statusLabel }}</span>
  </div>
  <div class="flex flex-wrap gap-2">
    <!-- 操作按鈕 -->
  </div>
</div>
```

### 錯誤訊息列

```html
@if (errorMsg()) {
  <div appScrollIntoView class="alert alert-danger flex items-center gap-2 mb-6 py-2" role="alert">
    <svg class="sa-icon" style="stroke: currentColor"><use href="/assets/icons/sprite.svg#alert-triangle"></use></svg>
    {{ errorMsg() }}
  </div>
}
```

**`appScrollIntoView` 必加**（[shared/directives/scroll-into-view.directive.ts](../Admin/src/app/shared/directives/scroll-into-view.directive.ts)）：這個錯誤列固定顯示在頁面最上方，但送出/儲存按鈕通常在表單很下面；沒有這個指令，使用者捲到底點送出、驗證沒過時訊息跳在頂部使用者看不到，會誤以為「按了沒反應」（2026-07 數位研發部請款申請回報過此問題）。此指令掛載時自動 `scrollIntoView({behavior:'smooth', block:'start'})`，全站表單頁（不含列表頁）一律加上。

### 報表 / 列表搜尋列（Toolbar Filter Pattern）

> **單一真相來源**：所有報表（出缺勤紀錄、加班紀錄、款項統計、專案水位表…）與需要多條件篩選的列表頁，**搜尋列一律採用此緊湊單列樣式**。**禁止再使用** 雙列 grid + 欄位上方 label 的舊版佈局。

#### 結構規則

- 容器：`<div class="px-4 py-3 border-b">` 放在卡片 `card-body p-0` 內最上方
- 內層：**單一**橫列 `<div class="flex flex-wrap items-center gap-2">`，所有控件依「**篩選欄位 → 時段模式 pill → 日期/年月控件 → 篩選按鈕**」順序排列
- **不得**使用欄位上方 `<label>`、不得使用 grid 佈局、不得多列堆疊（週期區間提示除外，見下）
- 全部 select 用 `class="form-select"`、日期 input 用 `class="form-control"`，**統一**搭配 inline 寬度：

  ```html
  style="width: auto; min-width: 120px"   <!-- 一般 select（年份/月份/狀態）-->
  style="width: auto; min-width: 140px"   <!-- 中等 select（付款狀態類）-->
  style="width: auto; min-width: 160px"   <!-- 較長 select（員工/專案）-->
  style="width: auto; min-width: 150px"   <!-- 日期 input -->
  ```

- 篩選按鈕固定為 `<button class="btn btn-primary" (click)="search()">篩選</button>`，**不**加 `w-full`

#### 關鍵字搜尋框

需要關鍵字搜尋的列表頁（專案管理、廠商管理…），搜尋框放在同一橫列的**篩選按鈕之前**，樣式固定如下：搜尋 icon 疊在 input 內左側、input 加 `ps-9` 讓出 icon 空間、支援 Enter 送出：

```html
<div class="flex items-center gap-2" style="max-width: 480px">
  <div class="relative flex-1">
    <svg class="sa-icon absolute left-3 top-1/2 -translate-y-1/2 text-muted" style="stroke: currentColor; width: 16px; height: 16px">
      <use href="/assets/icons/sprite.svg#search"></use>
    </svg>
    <input type="text" class="form-control ps-9" placeholder="搜尋廠商名稱／統編／…"
           [(ngModel)]="searchInput" (keydown.enter)="doSearch()">
  </div>
  <button class="btn btn-primary" (click)="doSearch()">篩選</button>
</div>
```

- placeholder 一律列出**實際會被比對的欄位**，以全形頓號「／」分隔，結尾加刪節號
- 關鍵字**送到後端**做 SQL `LIKE` 比對（不在前端 filter），輸入值 `searchInput` 與已送出的 `searchTerm` signal 分離，按下「篩選」／Enter 才同步
- 查無資料時空狀態文案要區分「查無符合「{{ searchTerm() }}」的…」與「尚無…資料。」

#### 時段模式 pill（日 / 週 / 月）

```html
<div class="inline-flex border rounded-md overflow-hidden">
  <button type="button" class="px-3 py-1.5 text-sm"
          [class.bg-primary]="filterMode()==='day'" [class.text-white]="filterMode()==='day'"
          (click)="filterMode.set('day')">日</button>
  <button type="button" class="px-3 py-1.5 text-sm border-l border-r"
          [class.bg-primary]="filterMode()==='week'" [class.text-white]="filterMode()==='week'"
          (click)="filterMode.set('week')">週</button>
  <button type="button" class="px-3 py-1.5 text-sm"
          [class.bg-primary]="filterMode()==='month'" [class.text-white]="filterMode()==='month'"
          (click)="filterMode.set('month')">月</button>
</div>
```

- 不需要的頁面（如專案水位表）省略整個 pill
- **禁止**前面加「時段：」label

#### 週模式：左右翻頁 + 本週

```html
<button type="button" class="btn btn-outline px-2" title="上一週" (click)="shiftWeek(-7)">‹</button>
<input type="date" class="form-control" style="width: auto; min-width: 150px"
       [ngModel]="selectedWeekDate()" (ngModelChange)="selectedWeekDate.set($event)" />
<button type="button" class="btn btn-outline px-2" title="下一週" (click)="shiftWeek(7)">›</button>
<button type="button" class="btn btn-outline whitespace-nowrap" title="回到本週" (click)="resetToThisWeek()">本週</button>
```

#### 週次區間提示

放在主橫列**外**、`px-4 py-3 border-b` 容器內、僅 week 模式顯示：

```html
@if (filterMode() === 'week' && weekRange(); as r) {
  <div class="text-xs text-muted mt-2">第 {{ r.weekNumber }} 週（{{ r.dateFrom }} 一 ~ {{ r.dateTo }} 日）</div>
}
```

#### 完整骨架範例

```html
<div class="card border-0 shadow-sm">
  <div class="card-body p-0">

    <div class="px-4 py-3 border-b">
      <div class="flex flex-wrap items-center gap-2">
        <!-- 1. 頁面專屬篩選（員工 / 專案 / 狀態 …）-->
        <select class="form-select" style="width: auto; min-width: 160px"
                [ngModel]="selectedEmployeeId()" (ngModelChange)="selectedEmployeeId.set($event)">
          <option value="">全部員工</option>
          @for (emp of employees(); track emp.id) {
            <option [value]="emp.id">{{ emp.code }} {{ emp.name }}</option>
          }
        </select>

        <!-- 2. 時段模式 pill（不需要時可省略）-->
        <div class="inline-flex border rounded-md overflow-hidden">
          <button type="button" class="px-3 py-1.5 text-sm"
                  [class.bg-primary]="filterMode()==='day'" [class.text-white]="filterMode()==='day'"
                  (click)="filterMode.set('day')">日</button>
          <!-- 週 / 月 同上 -->
        </div>

        <!-- 3. 依 mode 顯示日期 / 年月 -->
        @if (filterMode() === 'day') {
          <input type="date" class="form-control" style="width: auto; min-width: 150px"
                 [ngModel]="selectedDate()" (ngModelChange)="selectedDate.set($event)" />
        } @else if (filterMode() === 'week') {
          <!-- 上週 / 日期 / 下週 / 本週 -->
        } @else {
          <select class="form-select" style="width: auto; min-width: 120px" ...>年份</select>
          <select class="form-select" style="width: auto; min-width: 120px" ...>月份</select>
        }

        <!-- 4. 篩選按鈕（最後）-->
        <button class="btn btn-primary" (click)="search()">篩選</button>
      </div>

      @if (filterMode() === 'week' && weekRange(); as r) {
        <div class="text-xs text-muted mt-2">第 {{ r.weekNumber }} 週（{{ r.dateFrom }} 一 ~ {{ r.dateTo }} 日）</div>
      }
    </div>

    <!-- 表格 / 分頁 -->
  </div>
</div>
```

#### 已套用此 pattern 的頁面

- [專案水位表](../Admin/src/app/features/admin/reports/pages/project-water-level/project-water-level.html) — 不需時段切換，最簡形式
- [出缺勤紀錄](../Admin/src/app/features/admin/reports/pages/attendance-report/attendance-report.html) — 員工 + 時段
- [加班紀錄](../Admin/src/app/features/admin/reports/pages/overtime-report/overtime-report.html) — 員工 + 專案 + 時段
- [款項統計](../Admin/src/app/features/admin/reports/pages/payment-report/payment-report.html) — 付款狀態 + 時段
- [廠商管理](../Admin/src/app/features/admin/vendors/pages/vendor-list/vendor-list.html) — 只有關鍵字搜尋框的最簡形式（搜尋 icon 疊在 input 內、`(keydown.enter)` 送出）+ 分頁

> 新增報表 / 多條件列表頁時，**必須**先讀其中一份（推薦：加班紀錄，覆蓋最完整）作為範本，依此規範佈局，禁止自行設計 toolbar 樣式。

### 空值欄位的顯示（`—`）

清單 / 詳情頁顯示「可能沒有值」的欄位時，一律以 `|| '—'` 遞補，**不要**讓儲存格空白 —— 空白看起來像壞掉或載入失敗：

```html
<td class="font-monospace small">{{ r.requestNo || '—' }}</td>
```

**已套用：申請單號**。單號自 2026-09 起改於**送簽時**才產生（見
[backend-design.md §4.5](backend-design.md)），草稿的 `requestNo` 為 `null`，故 8 種申請的
model 皆宣告為 `requestNo: string | null`：

- **清單頁**單號欄 → `{{ r.requestNo || '—' }}`
- **詳情頁**標題 → `{{ r.requestNo || '（送簽後取號）' }}`（標題位置需要說明狀態，比破折號清楚）
- **PDF service** → 內文 `${r.requestNo || '—'}`；**檔名以 id 遞補**（`經費預支申請表-${r.requestNo || r.id}.pdf`），
  否則草稿匯出會產生 `經費預支申請表-.pdf` 並互相覆蓋
- 只服務「已送簽單」的畫面（簽核作業列表 / 詳情、款項統計報表、母單下拉選項）**維持非空型別**，不加 fallback

### 列表分頁（Pagination）

> **單一真相來源**：需要分頁的列表頁（專案管理、廠商管理…）一律採下列結構，**禁止**自行設計分頁列或改用前端切片。

- **後端分頁**：呼叫 `service.getPaged(page, pageSize, …)`，回 `PagedResult<T>`（[shared/models/paged-result.model.ts](../Admin/src/app/shared/models/paged-result.model.ts)）。每頁筆數以元件常數 `readonly PAGE_SIZE = 20` 宣告
- **狀態組合**：`page` / 篩選條件 / `refresh` 皆為 signal，用 `toObservable(computed(() => ({...})))` + `switchMap` 串成單一 `toSignal` 結果，再 `computed` 拆出 `items` / `totalCount` / `totalPages`
- 按「篩選」時 **必須** `this.page.set(1)`，否則會停在超出範圍的頁碼看到空清單
- 刪除當頁最後一筆且非第 1 頁時退回前一頁（`if (items().length === 1 && page() > 1) page.update(p => p - 1)`），避免停在空白頁
- 頁碼省略以 `buildPageNumbers(current, total)` 產生（`-1` 代表 `…`），總頁數 ≤ 9 時全列
- **版面**：分頁列放在 `card-body` 內、表格 `table-responsive` 之後，`@if (totalPages() > 1)` 才顯示；手機顯示 `‹ n / m ›` 精簡版，`sm:` 以上顯示完整頁碼 `ul.pagination`

```html
@if (totalPages() > 1) {
  <div class="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between px-4 py-3 border-t">
    <span class="text-muted small text-center sm:text-left">共 {{ totalCount() }} 筆，第 {{ page() }} / {{ totalPages() }} 頁</span>
    <div class="flex sm:hidden items-center gap-1">…精簡版…</div>
    <ul class="hidden sm:flex pagination mb-0">…頁碼…</ul>
  </div>
}
```

已套用：[專案管理](../Admin/src/app/features/admin/projects/pages/project-list/project-list.html)、[廠商管理](../Admin/src/app/features/admin/vendors/pages/vendor-list/vendor-list.html)（推薦以廠商管理為範本，最精簡）。

**報表頁簡化版**：報表頁（出缺勤 / 加班 / 款項統計）改用「共 N 筆，第 x / y 頁 + 上一頁 / 下一頁」兩顆按鈕的簡化列，
狀態以 `currentPage` / `totalCount` / `totalPages` 三個 signal + `goToPage()` 表達（篩選走使用者主動點「篩選」，
不走 `toObservable` + `switchMap` 串流）。同樣遵守「按篩選必須 `currentPage.set(1)`」。
已套用：[加班紀錄](../Admin/src/app/features/admin/reports/pages/overtime-report/overtime-report.html)（範本）、
[出缺勤紀錄](../Admin/src/app/features/admin/reports/pages/attendance-report/attendance-report.html)。

#### 權限差異化篩選控件（依部門 / 權限顯示）

同一列表的篩選控件可依使用者身分決定是否渲染 —— 以 `computed()` 判定後用 `@if` 包住該控件，**不要**改用 disabled 或隱藏 option：

```html
@if (canSeeApplicantFilter()) {
  <select class="form-select form-select-sm w-auto"
          [value]="submittedByFilter()"
          (change)="setSubmittedByFilter($any($event.target).value)"
          aria-label="篩選申請人">
    <option value="">全部申請人</option>
    @for (a of applicantOptions(); track a.id) { <option [value]="a.id">{{ a.name }}</option> }
  </select>
}
```

規則：

- 判定 signal 命名 `canSeeXxxFilter`，**必須**與後端同一份部門 / 權限判定同步（例：申請人下拉 ↔ `DepartmentCodes.FinancialAndAbove` ↔ `FINANCIAL_AND_ABOVE_DEPT_CODES`）
- 下拉選項來源若是受限端點（如 `/approval-tasks/applicants` 非財務體系回 403），**只在判定為 true 時才發請求**（`switchMap(allowed => allowed ? api : of([]))`），避免非授權者觸發 403
- 前端隱藏只是 UI，後端**必須**同時忽略或拒絕該篩選參數
- **篩選列與頁籤的關係**：與狀態無關的篩選（類型、申請人）應**各頁籤常駐**；只有在特定狀態才有意義的篩選（如撥款 / 退款）才綁該頁籤。判斷基準是「這個篩選在這個狀態下篩得出東西嗎」，不是「當初是在哪個頁籤做的」。
- 已採用：[簽核作業列表](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-list/approval-task-list.html) —— 全部類型下拉（所有人）＋ 申請人下拉（僅財務體系部門 / Superadmin）**5 個頁籤常駐**；撥款退款子篩選另加 `activeTab() === 'approved'` 條件（其他狀態的單尚未進入撥款階段）

#### 即時篩選列的日期區間（起 ~ 迄）

**清單頁**（非報表頁）要篩日期時，用「起 ~ 迄」兩個 `<input type="date">`，**不套報表頁的日 / 週 / 月 pill**（那組綁「篩選」按鈕，
而清單頁的篩選列是改值即時重查）。控件比照同列其他控件用 `form-control-sm w-auto`，前面掛欄位名（如「申請日期」）、
中間以 `~` 分隔，兩邊皆設 `aria-label`；已設值時才顯示「清除」鈕：

```html
<div class="flex items-center gap-1">
  <span class="text-muted small whitespace-nowrap">申請日期</span>
  <input type="date" class="form-control form-control-sm w-auto"
         [value]="dateFromFilter()" (change)="setDateFromFilter($any($event.target).value)"
         aria-label="申請日期起日" />
  <span class="text-muted small">~</span>
  <input type="date" class="form-control form-control-sm w-auto"
         [value]="dateToFilter()" (change)="setDateToFilter($any($event.target).value)"
         aria-label="申請日期迄日" />
  @if (hasDateFilter()) {
    <button type="button" class="btn btn-sm btn-outline-secondary whitespace-nowrap" (click)="clearDateFilter()">清除</button>
  }
</div>
```

規則：

- 兩個 setter 與其他篩選一樣**必須 `page.set(1)`**，並把 signal 併進 `combineLatest` 串流（不另外寫 loader）
- **可單邊帶**（只填起日或只填迄日），起迄顛倒不擋、不跳錯，自然查無資料
- **迄日含當日**：日期只到「日」，後端一律以 `< DATEADD(day, 1, @DateTo)` 表達，前端不做 +1
- 篩選基準欄位要與該列表**顯示的日期欄同一個值**（申請單類一律「申請日期」＝ `submittedAt`，見 §7.1.4），否則會出現「畫面上日期在區間內卻被篩掉」
- 切換頁籤時比照其他篩選一併清空
- 已採用：[簽核作業列表](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-list/approval-task-list.html)（5 個頁籤常駐）

---

## 4. 卡片元件

所有區塊用統一卡片樣式。**禁止自製 panel / box**。

### 標準卡片

```html
<div class="card border-0 shadow-sm mb-4">
  <div class="card-header bg-transparent border-bottom flex items-center gap-2 fw-600">
    <svg class="sa-icon text-primary" style="stroke: currentColor">
      <use href="/assets/icons/sprite.svg#ICON"></use>
    </svg>
    卡片標題
  </div>
  <div class="card-body">
    <div class="row g-3">
      <!-- 表單欄位 / 內容 -->
    </div>
  </div>
</div>
```

關鍵：
- `border-0 shadow-sm` — 無邊框、淡陰影
- `card-header` 必含 icon（左）+ 標題（右），`fw-600`
- 連續多張卡片之間 `mb-4`，最後一張不加 margin
- 卡片內 row gutter `g-3`；外層 layout row gutter `g-4`

### 卡片分組與排序

**一般申請表單（payment / leave / travel / overtime / advance）：**

1. 狀態提示卡（條件式，唯讀時顯示）
2. 基本資訊卡（所有表單欄位 + 備註）
3. 明細表格卡（如有：發票/費用/預算）
4. **指定審核者卡（獨立卡片，icon `#users`）**
5. 簽核流程（`<app-approval-timeline>`）

**沖銷申請表單（write-off / travel-write-off）：**

1. 主單選擇卡
2. 上傳發票卡
3. 花費明細表格卡
4. 沖銷備註卡
5. **指定審核者卡（獨立卡片）**

> 指定審核者一律為**獨立卡片**，不得內嵌於其他卡片中。

**指定審核者共用元件（[`<app-designated-reviewers-picker>`](../Admin/src/app/shared/components/designated-reviewers-picker/designated-reviewers-picker.ts)）：**
- 一條流程可有**多個**「申請人指定審核」步驟；元件依流程的 designated steps（`useApplicantDesignated=true`）分組，每步一個區塊。
- Inputs：`designatedSteps`（含 `stepOrder` / `designatedRequiresDepartment` / **`designatedJobTitleIds`**）、`users`（`UserLookup`，含 `departmentId` / `jobTitleId`）、`jobTitles`、`departments`、`initial`（編輯回填的 `DesignatedReviewer[]`，含 `approvalStepOrder` / `selectedDepartmentId`）。
- 每區塊可多列（可新增 / 刪除），人員候選有三種模式：
  1. `designatedRequiresDepartment=true` → 「先選部門→依部門篩人→選人」
  2. `designatedRequiresDepartment=false` 且**無**限定職稱 → 「先選職稱→再選人」
  3. **有限定職稱**（`designatedJobTitleIds` 非空，例外指定審核專用）→ 人員一律限縮在這些職稱內；部門模式為「該部門 ∩ 限定職稱」，非部門模式則**隱藏職稱下拉**、直接列全公司符合職稱者，且候選為空時顯示「查無符合限定職稱的人員」
- **人員候選單一真相**：`PickerEntry.candidateUsers`（原 `filteredUsers` / `departmentFilteredUsers` 兩欄已合併），由 `_candidatesFor(group, entry)` 計算、`_refreshEntry(group, entry, mode)` 寫入；`mode='reset'`＝使用者主動改條件則清空已選人員，`mode='keep'`＝程式帶入（回填 / 部門自動帶入）僅在落選時清空。新增過濾條件時只改 `_candidatesFor` 一處。
- 使用表單：11 支申請表單全數套用（改班申請 2026-11-04 補上，比照銷假表單，流程含指定步驟才顯示卡片、唯讀模式改列名單）。
- Output `reviewersChange`：`DesignatedReviewerPayload[]`（`reviewerId` / `stepOrder` 列序 / `approvalStepOrder` 所屬步驟 / `selectedDepartmentId`）；**ngOnChanges 重建群組後會立即 emit**，確保編輯回填未互動也有 payload（送出 / 驗證才不會誤判為空）。**命名刻意避開原生 `change` 事件**（見 §17 命名規範說明），舊名 `change` 曾在 zoneless 全域事件代理下偶發收到原生 Event 物件導致 `TypeError`。
- Output `suppressedStepsChange`：`number[]`，回報被抑制（部門最高層級 → 自動略過）的指定步驟 `stepOrder`；父表單送出驗證時對這些步驟**不要求**審核者。
- **多步驟連動行為（三項）**：
  1. **連動閘控**：第一個指定步驟未選好前，其後步驟下拉 / 新增鈕 disabled（提示「請先完成第一個指定審核步驟」）。
  2. **部門帶入**（僅 `designatedRequiresDepartment=true`）：第一個步驟所選部門自動帶入其後步驟部門下拉；使用者手動改過的列（`deptManuallyChanged`）不覆寫。
  3. **部門最高層級自動略過**：第一個步驟（部門模式）首列選到「所選部門中 `UserLookup.jobTitleLevel` 最小」的人 → 其後步驟整組 disable + 顯示「已指定部門最高層級，後續指定審核步驟將自動略過」，且 `_buildPayload()` 不輸出被抑制步驟（後端為權威判定）。
- **9 種申請表單 + 預審申請共 10 個表單一律使用此共用元件**（不再各自實作）；`UserLookup` 需含 `jobTitleLevel`（由 `GET /users/lookup` 提供）。
- 父表單（範本 [payment-form](../Admin/src/app/features/admin/payment-requests/pages/payment-form/payment-form.ts)）以 `(reviewersChange)` 存 payload、`(suppressedStepsChange)` 存被抑制步驟；`_buildFormData()` 直接 `JSON.stringify` 進 `designatedReviewers` 欄位；送出驗證「每個 designated step 至少 1 位（被抑制者除外）」。

**簽核流程時間軸共用元件（[`<app-approval-timeline>`](../Admin/src/app/shared/components/approval-timeline.ts)）：**
- Inputs：`flow` / `approvalRecords` / `currentStepOrder` / `status` / `currentRoundNo`（追加預支批次）/ **`stepReviewers`**。
- **關卡名稱一律帶人名**：`上層級：張三（發展三部 · 專案經理）`、`指定審核：李四（…）、王五（…）`、`總監（總監室）：蔡志堅（…）`。「上層級」「指定審核」本身不是人名，不接人名就完全看不出誰要簽。多人以「、」相接，升級指派掛紫色「升級審核」badge；該關無人可簽則接紅字「：查無可簽核人員」。
- 每個關卡四種狀態，缺一就會讓人看不出「誰簽過、這關輪到誰」：
  1. **已簽核** —— 綠 ✓ / 紅 ✗ 圓圈 + 審核者姓名、代理 / 升級審核 badge、時間（到秒）、結果與簽核意見；關卡名稱**不**重複列人名（下方已是實際簽核者）。
  2. **審核中** —— 藍色圓圈 + 「審核中…」；該關無人可簽時再補一行紅字「這一關沒有人簽得到，請聯絡管理員調整簽核流程或人員職稱」。
  3. **已跳過** —— 序號小於目前關卡卻無簽核紀錄者（送單時被跳過不留 `ApprovalRecord`），灰字「已跳過」，與「尚未輪到」區分；關卡名稱**不**列人名（這張單不會再回頭走）。
  4. **尚未輪到** —— 灰圈 + 關卡名稱 + 人名（誰會簽後面幾關，送出當下就看得到）。
- `stepReviewers` 來源一律是 `ApprovalTask.stepReviewers`（後端 `GET /approval-tasks/{appType}/{id}` 於 pending 時逐關解析），**前端不自行推算誰能簽**；detail 頁綁 `task.stepReviewers ?? []`，form 頁存在 `stepReviewers` 欄位。後端沒帶回時（非 pending 單）一律不顯示人名，也不誤報「查無可簽核人員」。
- **退回 / 拒絕歷程**（2026-11）：Input `returnHistory`（detail 頁綁 `task.returnHistory ?? []`），由子元件 [`<app-step-return-history>`](../Admin/src/app/shared/components/return-history.ts) 畫在**每一關的內容下方**（左側黃色細線、標題「歷次退回」、結果 · 審核者（部門 · 職稱）· 時間 + 原因），以 `stepOrder` / `roundNo` 篩出該關；`currentRecord` 為本輪該關紀錄，若是退回 / 拒絕則略過歷程最新一筆避免重複；該關無資料不渲染。
- 清單（請款申請 / 簽核作業）狀態欄另掛「曾退回 N 次」徽章（`bg-warning-subtle text-warning-emphasis`，`returnCount` 為 0 / 缺值不顯示）。
- ⚠ [approval-task-review](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-review/approval-task-review.html) 另有一份**內嵌**時間軸（審核頁需與審核表單同頁佈局），改動時**兩處必須同步**。

---

## 5. Tab UI（Pill Button Pattern）

**禁止使用 ng-bootstrap NgbNav**。一律使用 Tailwind pill button：

### 標準 Tab 結構

參考 [approval-task-list.html](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-list/approval-task-list.html) 與 [user-form.html:45-57](../Admin/src/app/features/admin/users/pages/user-form/user-form.html#L45-L57)：

```html
<div class="flex gap-1 mb-4">
  <button type="button" class="btn btn-sm"
          [class]="activeTab() === 'tab1' ? 'btn-primary' : 'btn-outline-secondary'"
          (click)="switchTab('tab1')">頁籤 1</button>
  <button type="button" class="btn btn-sm"
          [class]="activeTab() === 'tab2' ? 'btn-primary' : 'btn-outline-secondary'"
          (click)="switchTab('tab2')">頁籤 2</button>
</div>

@if (activeTab() === 'tab1') {
  <!-- Tab 1 內容 -->
} @else if (activeTab() === 'tab2') {
  <!-- Tab 2 內容 -->
}
```

### TS 端

```typescript
activeTab = signal<'tab1' | 'tab2'>('tab1');
switchTab(tab: 'tab1' | 'tab2') {
  this.activeTab.set(tab);
  // optional: lazy load
}
```

### 個人清單「進行中 / 已結案」頁籤（2026-11）

六個個人申請清單（請款 / 預支 / 預支沖銷 / 出差請款 / 出差預支 / 出差預支沖銷）共用 [`<app-closed-list-tabs>`](../Admin/src/app/shared/components/closed-list-tabs.ts)：
放在頁首與清單卡片之間，`[active]` / `[hint]`（已結案頁籤旁的判定說明）/ `(tabChange)`。各清單頁以 `activeTab` signal 併入分頁 `computed`，
切頁籤回第 1 頁並以 `router.navigate([], {queryParams: {tab}, replaceUrl: true})` 寫進網址（`?tab=closed`），初值讀 `route.snapshot`；
service `getPaged(page, pageSize, closed)` 一律帶 `closed`。空清單文字依頁籤顯示「尚無進行中 / 已結案的 XX」。

### 主頁籤 + 子狀態列（兩層 pill）

當某個頁籤本身是一個「範圍」，範圍內還要再切狀態時，用**兩層 pill** 表達層級，不要把子狀態攤平成更多主頁籤（主頁籤列會爆量，且「範圍」與「狀態」兩個維度混在同一列會讓使用者以為它們互斥）。

- **主層**：實心 `btn-primary`（選中）/ `btn-outline-secondary`（未選）—— 即上方標準結構
- **子層**：外框 `btn-outline-primary`（選中）/ `btn-outline-secondary`（未選），置於主頁籤列下方、篩選列同一行

```html
@if (activeTab() === 'director') {
  <div class="flex gap-1">
    <button class="btn btn-sm"
            [class]="directorStatus() === 'pending' ? 'btn-outline-primary' : 'btn-outline-secondary'"
            (click)="setDirectorStatus('pending')">
      <svg class="sa-icon me-1" style="stroke: currentColor"><use href="/assets/icons/sprite.svg#clock"></use></svg>
      待簽核
    </button>
    <!-- … 其餘子狀態同樣結構，icon 要嘛全給要嘛全不給 -->
  </div>
}
```

TS 端**兩個維度各一個 signal**（不要合併成複合字串），切主頁籤時重置子狀態、切子狀態時只回第一頁：

```typescript
type TaskTab = 'pending' | 'approved' | 'rejected' | 'returned' | 'director';
type DirectorStatus = 'pending' | 'approved' | 'returned' | 'rejected';

activeTab      = signal<TaskTab>('pending');
directorStatus = signal<DirectorStatus>('pending');

switchTab(tab: TaskTab) {
  this.activeTab.set(tab);
  this.directorStatus.set('pending');   // 主頁籤切換 → 子狀態回預設
  /* … 其餘篩選一併重置 … */
}
setDirectorStatus(s: DirectorStatus) {
  this.directorStatus.set(s);
  this.page.set(1);                     // 子狀態切換只回第一頁，保留類型 / 申請人篩選
}
```

送 API 時在 `switchMap` 內把兩個維度拆成兩個 query param（`scope` + `status`），**不要組成 `director_approved` 這種複合字串** —— 後端會被迫用前綴判斷，且該參數若同時拿去和 DB 欄位等值比對就會靜默回空。

已採用：[approval-task-list](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-list/) 的「總監室簽核」頁籤（四種子狀態）。

### 多 Tab 共用同一 form 的場景

當多 Tab 同屬一張表單（user-form 為例），三個 Tab 共用同一個 `<form>` 與單次 `(ngSubmit)`，切 tab 不丟資料：

```html
<form [formGroup]="form" (ngSubmit)="submit()">
  <!-- tab 切換列 -->
  <div class="flex gap-1 mb-4">...</div>

  @if (activeTab() === 'basic') { <!-- Tab 1 卡片 --> }
  @else if (activeTab() === 'hr') { <!-- Tab 2 卡片 --> }
  @else if (activeTab() === 'dependents') { <!-- Tab 3 卡片 --> }

  <!-- submit / cancel 按鈕 -->
</form>
```

---

## 6. 表單規範

### 欄位排版

```html
<div class="row g-3">
  <div class="col-12 col-md-6">
    <label class="form-label fw-500">姓名 <span class="text-danger">*</span></label>
    <input type="text" class="form-control" formControlName="name" placeholder="請輸入姓名">
    @if (form.get('name')?.invalid && form.get('name')?.touched) {
      <div class="text-danger small mt-1">請輸入姓名。</div>
    }
  </div>
</div>
```

關鍵：
- Label 用 `form-label fw-500`，必填以 `<span class="text-danger">*</span>` 標示
- 卡片內 row gutter `g-3`
- 欄位之間 `mb-4`，最後一個 `mb-0`
- 卡片之間 `mt-6`
- 錯誤訊息：`text-danger small mt-1`，僅當 `invalid && touched` 顯示

### 欄位寬度（col-md-N）

| 欄位類型 | 寬度 |
|---|---|
| 短文字（姓名 / Email） | `col-12 col-md-6` |
| 長文字（地址 / 備註） | `col-12` |
| 短數字（年齡 / 數量） | `col-12 col-md-3` |
| 中數字（金額） | `col-12 col-md-4` |
| 日期 / 下拉 | `col-12 col-md-6` |
| 三欄並排（如年/月/日） | `col-12 col-md-4` |

### 控件樣式

| 控件 | class |
|---|---|
| Input | `form-control` |
| Select | `form-select` |
| Textarea | `form-control`（自動多行） |
| Checkbox | `form-check-input`（外包 `form-check`） |
| Radio | `form-check-input`（外包 `form-check`，name 統一）|
| 小尺寸（明細表格內） | 加 `form-control-sm` / `form-select-sm` |

### Radio 群組範例

```html
<label class="form-label fw-500">角色 <span class="text-danger">*</span></label>
<div class="flex flex-wrap gap-4 mt-1">
  @for (role of roles(); track role.id) {
    <div class="form-check">
      <input class="form-check-input" type="radio"
             name="roleId"
             [id]="'role-' + role.id"
             [value]="role.id"
             formControlName="roleId">
      <label class="form-check-label" [for]="'role-' + role.id">{{ role.name }}</label>
    </div>
  }
</div>
```

> ⚠ **選項數量不可控時一律改用 `form-select` 下拉，不可平鋪 radio**：radio 群組只適用於選項固定且少量（角色、是 / 否、類型切換）的情境。若選項來自資料庫且筆數會成長（如「全部未結案專案」可達數百筆），平鋪會撐爆版面 —— 改用下拉；需要多選時改為[明細列表（FormArray）](#7-明細列表formarray)，每列一個下拉。加班申請的關聯專案即由 radio 平鋪改為此形式。
>
> **選「專案」一律用 [`<app-project-typeahead>`](#61-專案-autocompleteapp-project-typeahead)，不要用原生 `<select>`**（專案可達數百筆，下拉無法搜尋）。其他筆數會成長的主檔（廠商等）同理用 `NgbTypeahead`，見 §6.1 與 §11.5.4。

### 條件式欄位

當欄位依其他欄位狀態決定是否顯示，使用 `@if` 控制流：

```html
@if (form.value.isIndigenous === true) {
  <div class="col-12">
    <label class="form-label fw-500">原住民證明文件</label>
    <!-- 上傳區塊 -->
  </div>
}
```

### 日期欄位回填（`<input type="date">`，**重要**）

後端 DTO 的日期欄位一律是 `DateTime?`，`Api/Program.cs` 未掛任何 date-only 轉換器，序列化出來是 **`"2026-03-24T00:00:00"`（含時間）**；而 `<input type="date">` **只接受 `yyyy-MM-dd`**，收到帶時間的字串會被瀏覽器判為非法值 → **輸入框顯示空白**（但 FormControl 內部仍是原字串，使用者會誤以為資料掉了）。

編輯模式回填日期一律用字串切割：

```ts
// ✅ 唯一寫法（全站 30+ 處慣例）
startDate:   r.startDate?.toString().slice(0, 10) ?? '',
invoiceDate: item.invoiceDate?.toString().slice(0, 10) ?? '',
```

**禁止**：

```ts
// ❌ toISOString() 會轉 UTC，台北 +8 的午夜被換算成前一日 → 日期少一天
startDate: new Date(r.startDate).toISOString().split('T')[0],

// ❌ instanceof Date 三元式：model 常誤標成 Date，runtime 實際是 string，
//    永遠走 else 分支，沒切時間就空白
startDate: r.startDate instanceof Date ? r.startDate.toISOString().split('T')[0] : String(r.startDate),
```

model 的日期欄位型別**標 `string` 不標 `Date`**（與 runtime 一致），避免又寫出 `instanceof Date` 分支。若同一個 model 同時用於讀取與送出而型別衝突，拆成 `XxxRequest`（讀）與 `XxxRequestPayload`（送）兩個介面（見 `overtime-request.model.ts`）。

**送出端同理**：直接送表單的 `yyyy-MM-dd` 字串，不要包成 `new Date(...)`。後端 `DateTime` / `DateTime?` 可正常解析純日期字串（已實測：送 `"2026-03-24"` → DB 存 `2026-03-24T00:00:00`，無位移），包成 `Date` 反而多一層 UTC 轉換風險。

同一條規則也適用於**用日期組其他字串**的場合（如出缺勤報表把 `recordDate` 併上時分秒送出）：

```ts
// ❌ "2026-08-12T00:00:00" 無時區標記 → 以本地時間解析 → toISOString 轉 UTC → 退回前一天
const dateStr = new Date(record.rawRecordDate).toISOString().substring(0, 10);
// ✅
const dateStr = record.rawRecordDate.slice(0, 10);
```

> 歷史：commit `7ce86bcb`（生日／到職日／離職日時區偏移少一天）確立不得經 `Date` 物件轉換；後續預支沖銷 / 出差預支沖銷 / 出差請款三張單因漏做截斷，導致單據退回修正後重新編輯時發票日期與出差起訖日全空白。

### 日期欄位的合理範圍（`min` / `max`，**申請表單必加**）

`<input type="date">` 的年份欄可以打任意 4 位數。使用者把民國年當西元年輸入（115 → 西元 0115 年）時，
畫面看起來只差在年份，後果卻是整張單失效。故 **11 支申請表單的每一個日期欄位一律掛 `min` / `max`**：

```ts
import {MAX_REQUEST_DATE, MIN_REQUEST_DATE} from '@shared/utils/date-bounds';

  /** 日期欄位合理範圍：擋民國年誤植（見 shared/utils/date-bounds.ts） */
  readonly minDate = MIN_REQUEST_DATE;
  readonly maxDate = MAX_REQUEST_DATE;
```

```html
<input type="date" class="form-control" formControlName="overtimeDate"
       [min]="minDate" [max]="maxDate">
```

- **範圍的單一真相是 [`shared/utils/date-bounds.ts`](../Admin/src/app/shared/utils/date-bounds.ts)**（今日 ±3 年），
  不可在各表單自行算日期。子女出生日期另有一組 `MIN_CHILD_BIRTH_DATE` / `MAX_CHILD_BIRTH_DATE`（過去 3 年內、不得晚於今日）。
- **不加 Angular validator**：形式上更嚴謹，但表單既有的錯誤訊息區塊是逐欄手寫的
  （`@if (control.invalid && touched) { 請選擇加班日期。}`），多一種 error 會顯示錯誤的文案；
  而多數送出按鈕綁 `[disabled]="form.invalid"`，沒有對應訊息時只會變成「按鈕莫名反灰」。
- **真正的守門在兩端**：行動裝置的原生日期選擇器直接轉不到範圍外的年份（本案的根治點，
  當事人正是用 iOS 的 LINE 內建瀏覽器操作）；桌機仍可硬打，由後端
  [`RequestDateGuard`](../Api/Common/RequestDateGuard.cs) 以同一組數字回 400，訊息直接由 toastr 呈現。
- 超出範圍時 `.form-control:out-of-range` 會即時給紅框（tailwind.css）。用 `:out-of-range` 而非 `:invalid` ——
  後者連「必填但還沒填」都會中，一進表單就整片紅。

> 歷史：2026-09 一張加班單的加班日期存成 `0115-09-06`，打卡頁以「加班日期 = 今日」撈單撈不到，
> 員工當天完全無法打加班卡；單子已核准（只有草稿能編輯）本人也改不掉，只能直接改 DB。
> 另有一個辨識陷阱：iOS 日期選擇器對 1582 年前的日期改用儒略曆呈現，
> 同一筆資料清單頁顯示 `0115-09-06`、編輯頁卻顯示「115年9月7日」，差一天，讓誤植更難被認出。

### 日期多選 chips（逐日勾選）

在有限日期區間內做**多選、可不連續**的日期勾選時（如假日執行活動的參與人員參與日期），以 `btn btn-sm rounded-pill` toggle 按鈕逐日產生 chips，不用多個 `<input type="date">`：

```html
<div class="flex flex-wrap gap-1 mt-2">
  @for (chip of dayChips(); track chip.date) {
    <button type="button" class="btn btn-sm rounded-pill"
            [class.btn-danger]="chip.isHoliday && isDateSelected(entry, chip.date)"
            [class.btn-outline-danger]="chip.isHoliday && !isDateSelected(entry, chip.date)"
            [class.btn-primary]="!chip.isHoliday && isDateSelected(entry, chip.date)"
            [class.btn-outline-secondary]="!chip.isHoliday && !isDateSelected(entry, chip.date)"
            (click)="toggleDate(entry, chip.date)">
      {{ chip.label }}@if (chip.isHoliday) { <span class="ms-1">假</span> }
    </button>
  }
</div>
```

關鍵：
- chips 由區間逐日產生（signal），label 格式 `M/d(週X)`；區間變更時重建並**剪除已勾選但落出新區間的日期**
- 特殊日（假日）用 danger 系列標示並附「假」字；一般日用 primary（選取）/ outline-secondary（未選）
- 「未勾選＝預設行為」（如全程參與）時，卡片上方需固定註記說明，每列附即時 summary（`text-muted small`，如「已選 N 天（假日 M 天）」）
- 防呆：區間超過 **92 天**時停用 chips 並顯示警告文字（`text-warning small`），視為預設行為
- 唯讀模式改為純文字顯示已勾日期清單（`M/d、M/d`）或預設行為文字

實例：`leave-revocation-form.html` 逐日銷假 chips（單純兩態 toggle）。

**變體：chip 四態循環（帶時段）** — 每個勾選日除了「選 / 不選」還要再分時段時（如假日執行活動的參與人員可指定全天 / 上半天 / 下半天），**不新增下拉或額外按鈕**，改讓同一顆 chip 循環：**未選 → 全天 → 上午 → 下午 → 未選**。

```html
<button type="button" class="btn btn-sm rounded-pill"
        [class.btn-danger]="chip.isHoliday && isDateSelected(entry, chip.date)"
        [class.btn-outline-danger]="chip.isHoliday && !isDateSelected(entry, chip.date)"
        [class.btn-primary]="!chip.isHoliday && isDateSelected(entry, chip.date)"
        [class.btn-outline-secondary]="!chip.isHoliday && !isDateSelected(entry, chip.date)"
        [attr.aria-label]="chip.label + ' ' + (slotOf(entry, chip.date) ? slotLabel[slotOf(entry, chip.date)!] : '未選')"
        (click)="cycleDate(entry, chip.date)">
  {{ chip.label }}@if (chip.isHoliday) { <span class="ms-1">假</span> }
  @if (slotOf(entry, chip.date); as slot) {
    @if (slot !== 'full') {
      <span class="badge bg-white text-dark ms-1 align-middle"
            style="font-size:.65rem; padding:.1rem .3rem; font-weight:600">{{ slotLabel[slot] }}</span>
    }
  }
</button>
```

關鍵：
- **色系完全沿用基礎 pattern**（假日 danger / 平日 primary，選中實心 / 未選 outline），時段不佔用色彩語意
- 「全天」＝純色 chip 無後綴，視覺與兩態 pattern 完全相同；只有半天才疊一顆白底小 pill（`badge bg-white text-dark`），在 danger / primary 兩種底色上對比皆足夠，不需新 token、不需自訂 CSS class
- 循環表以 `Record<Slot, Slot | null>` 常數表達（`null`＝下一態是取消勾選），不用 if/else 串接
- summary 與唯讀文字改為**加權天數**：「已選 2 天（假日 1.5 天）」、「8/2、8/3 上午、8/4 下午」；天數格式化統一走 model 的 `formatParticipantDays()`（整數不補小數、半天顯示一位）
- 卡片上方說明需明寫循環順序：「點擊日期依序切換 **全天 → 上午 → 下午 → 取消**」
- 時段字面值與權重的單一真相放在 feature model（`ParticipantDaySlot` / `PARTICIPANT_SLOT_LABELS` / `participantSlotWeight`），需與後端 `Constants.cs` 的 `ParticipantDateSlots` 同步

實例：`holiday-travel-request-form.html` 參與執行人員卡片。

**變體：單一集合的逐日勾選（銷假）** — 不隸屬任何 FormArray 列、整張表單只有一組選取時，chips 直接掛在卡片 body，並在卡片 header 右側附「全選 / 全部取消勾選」按鈕：

```html
<div class="card-header ... flex items-center justify-between gap-2 fw-600">
  <div class="flex items-center gap-2"><svg …/> 選擇要取消的日期</div>
  @if (!isReadOnly && dayChips().length > 0) {
    <button type="button" class="btn btn-sm btn-outline-secondary" (click)="toggleAll()">
      {{ allSelected() ? '全部取消勾選' : '全選' }}
    </button>
  }
</div>
```

- chip label 帶單位資訊（`MM/dd (三) 8h`），選取態 `btn-primary` / 未選 `btn-outline-secondary`
- 底部即時 summary：`已選 N 天 / M 小時`，其下以 `text-muted`（`font-size:.75rem`）補一行規則說明
- 唯讀模式 chips 保留但 `[disabled]`，用來呈現「已取消的日期」清單
- 選取狀態以 `signal<Set<string>>` 保存，`selectedDays` / `selectedHours` / `allSelected` 皆為 `computed`

實例：`leave-revocation-form.html`「選擇要取消的日期」卡片。

---

### 6.1 專案 autocomplete / 下拉 combobox（`<app-project-typeahead>`）

> 共用元件：[shared/components/project-typeahead.ts](../Admin/src/app/shared/components/project-typeahead.ts)。**全站「選專案」一律用它，禁止再寫原生 `<select>`**（專案數百筆，下拉無法搜尋）。已套用：請款 / 預審 / 預支 / 出差預支 / 出差請款 / 假日執行活動 / 加班（FormArray 每列）七張申請表單、加班紀錄報表篩選、工時總表篩選、下班打卡視窗的佔比列。

**行為**：`NgbTypeahead` 包裝成 `ControlValueAccessor`，值 ＝ `projectId: number | null`。**同一欄位兼具 autocomplete 與下拉選單**（2026-10-16）：右側 ▼ 提示可下拉；**取得焦點 / 點欄位 / 點 ▼ 即列出全部專案**（`focus$` / `click$` 送空字串觸發，不會被已選專案的顯示文字篩掉，故已選定時點一下即可直接換選；清單已開著時再點不重送，以免洗掉正在打的篩選），彈出層高度上限 20rem 捲動（tailwind.css）。打字則 `debounceTime(150)`、`code` / `name` 不分大小寫 `includes`、最多 50 筆（`MAX_TYPED_RESULTS`）。`[editable]="false"`（只能從清單選）、打字後與已選專案不符即清空值、blur 觸發 touched。顯示格式 `code - name（部門）`；彈出層 `container="body"`（不被 `table-responsive` 切掉，z-index 高於 modal，見 tailwind.css `ngb-typeahead-window`）。

**Inputs**

| Input | 型別 | 說明 |
|---|---|---|
| `projects` | `{id, code, name, departmentName?}[]` | 候選清單，**由呼叫端載入**（元件內不打 API）。可晚於 `writeValue` 抵達，元件會自動重新解析顯示文字 |
| `excludeIds` | `number[]` | 排除的專案 id（加班多列互斥，見 §7.5.1） |
| `placeholder` | `string` | 預設「輸入案號或專案名稱搜尋…」；載入中可傳「載入中…」 |
| `size` | `'sm' \| 'md'` | `sm` 用於明細表格內（`form-control-sm`） |
| `allowClear` | `boolean` | 顯示 × 清除鈕。**選填欄位（不關聯專案）與報表篩選（空 ＝ 全部專案）使用**；必填欄位不開 |
| `invalid` | `boolean` | 套 `is-invalid` 紅框。傳 `!!(ctrl.invalid && ctrl.touched)` |

支援 `setDisabledState`（`form.disable()` 時輸入框一併 disabled）。

**用法**

```html
<!-- 必填 -->
<app-project-typeahead formControlName="projectId" [projects]="projects"
                       [invalid]="!!(form.get('projectId')?.invalid && form.get('projectId')?.touched)"
                       [placeholder]="loadingProjects ? '載入中…' : '輸入案號或專案名稱搜尋…'"/>
<!-- 選填：清空 ＝ null -->
<app-project-typeahead formControlName="projectId" [projects]="projects" [allowClear]="true"/>
<!-- 非 reactive form（報表篩選）：ngModel 同樣可用，值為 number | null -->
<app-project-typeahead [projects]="projects()" [allowClear]="true"
                       [ngModel]="projectId()" (ngModelChange)="projectId.set($event)"/>
```

**不變的部分**：唯讀顯示（`projectCode - projectName` 純文字）、空清單提示（「您目前可申請的專案清單為空…」）、必填驗證訊息（`text-danger small mt-1`）、後端驗證，皆沿用原表單寫法，不由元件負責。

**何時不用**：選項固定且少於約 10 筆（角色、類型）仍用 `form-select` / radio；非專案的長清單（廠商）沿用 §11.5.4 的 `NgbTypeahead` 寫法，不為單一主檔再抽元件。

## 7. 明細列表（FormArray）

明細列表（發票項目、費用明細、HR 多筆紀錄、**加班申請關聯專案**等）一律以 `<table>` + `FormArray` 實作。

### 7.1 表格結構

```html
<div class="table-responsive">
  <table class="table table-sm align-middle mb-0">
    <thead class="table-light">
      <tr>
        <th class="w-10">#</th>
        <th>欄位 1</th>
        <th>欄位 2</th>
        <th class="text-right w-12">金額</th>
        <th class="w-10"></th>  <!-- 刪除按鈕欄 -->
      </tr>
    </thead>
    <tbody>
      @for (item of itemArray.controls; track $index; let i = $index) {
        <tr [formGroup]="$any(item)">
          <td class="align-middle">{{ i + 1 }}</td>
          <td>
            <input type="text" class="form-control form-control-sm" formControlName="field1">
          </td>
          <td>
            <input type="text" class="form-control form-control-sm" formControlName="field2">
          </td>
          <td class="text-right">
            <input type="number" class="form-control form-control-sm text-right" formControlName="amount">
          </td>
          <td class="text-right align-middle">
            <button type="button" class="btn btn-sm btn-ghost-danger inline-flex items-center"
                    (click)="removeItem(i)">
              <svg class="sa-icon" style="stroke:currentColor">
                <use href="/assets/icons/sprite.svg#x"></use>
              </svg>
            </button>
          </td>
        </tr>
      } @empty {
        <tr>
          <td colspan="5" class="text-center text-muted py-4 small">尚無明細，請點擊「新增」</td>
        </tr>
      }
    </tbody>
  </table>
</div>

<button type="button" class="btn btn-sm btn-outline-primary inline-flex items-center mt-3"
        (click)="addItem()">
  <svg class="sa-icon me-1" style="stroke:currentColor">
    <use href="/assets/icons/sprite.svg#plus"></use>
  </svg>
  新增
</button>
```

### 7.1.1 分組欄（同組第二列起留白）

當明細分屬多個群組（分類、批次…）時，最左欄顯示群組名，**同組第二列起留白**，不用 `rowspan`（`rowspan` 與 `@for` 難以共存，且列數變動時易錯位）。判斷式一律做成 component method，不在 template 內比對前一列。

```html
<th style="width:130px">批次</th>
...
@for (item of r.items; track item.id; let i = $index) {
  <td class="small">
    @if (isFirstOfRound(r, i)) {
      <span class="fw-500">{{ roundLabel(item.roundNo) }}</span>
      @if (roundDate(r, item.roundNo); as d) {
        <div class="text-muted">{{ d | date:'yyyy-MM-dd' }}</div>
      }
    }
  </td>
```
```ts
isFirstOfRound(r: AdvanceRequest, index: number): boolean {
  return index === 0 || r.items[index - 1].roundNo !== r.items[index].roundNo;
}
```

**已採用**：預支申請「批次」欄（[advance-detail](../Admin/src/app/features/admin/advance-requests/pages/advance-detail/advance-detail.html) / [approval-task-review](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-review/approval-task-review.html) 預支明細 / [advance-pdf.service](../Admin/src/app/features/admin/advance-requests/services/advance-pdf.service.ts) 的 `bodyRows`）；PDF 的「分類」欄沿用同一慣例。

> **加欄位別忘 tfoot**：`<tfoot>` 合計列的 `colspan` 必須同步 +1；PDF 的 `autoTable` 則要同時改 `head`、`columnStyles` 各欄寬（總和維持 1.0）與合計列的 `colSpan`。
>
> **標籤文字做成單一真相**：批次標籤 `roundLabel(n)` 定義在 [advance-request.model.ts](../Admin/src/app/features/admin/advance-requests/models/advance-request.model.ts)，detail / form / PDF / 簽核作業頁 / approval-timeline 五處共用，不各寫一套。

### 7.1.2 欄寬標準（px）

> 上方骨架用 `w-10` / `w-12` 只是示意；**專案實務一律用 inline `style="min-width:Npx"` / `style="width:Npx"`**，因為明細表包在 `table-responsive` 內、欄數多，Tailwind 的 `w-*` 無法表達「至少多寬、可再撐開」。新表格請直接沿用下表數值，不要另訂。

- **固定小欄用 `width`**（不需要被內容撐開）：項次 `48px`（容納雙位數；2026-10 起項次一律唯讀自動編號，見 §7.1.5）、刪除鈕欄 `40px`、per-row 檔案欄 `72px`、僅圖示的檔案欄 `40px`、分組欄（批次）`130px`
- **其餘用 `min-width`**：金額欄 `150px`（七位數 + 千分位不被擠壓，**明細表內最寬的欄**）、日期 `120px`、發票號碼 / 項目說明 `130px`、分類 `90px`、備註 `80px`、數量/單位 `70px`

| 欄位 | 寬度 | 屬性 |
|---|---|---|
| 批次（分組欄） | 130px | `width` |
| 分類 | 90px | `min-width` |
| 項次（唯讀，自動編號） | **48px** | `width` |
| 發票號碼 | 130px | `min-width` |
| 發票日期 | 120px | `min-width` |
| 項目說明 | 130px | `min-width` |
| **金額（單價 / 總價 / 現金 / 支票）** | **150px** | `min-width` |
| 數量/單位 | 70px | `min-width` |
| 備註 | 80px | `min-width` |
| 支票已支付（checkbox） | 110px | `width` |
| 檔案（per-row 上傳／預覽） | **72px** | `width` |
| 檔案（僅圖示，無上傳鈕） | 40px | `width` |
| 刪除鈕欄 | **40px** | `width` |

**檔案欄的 72px 是下限**：已上傳狀態要並排「預覽 + 移除」兩顆 `btn btn-sm p-1`，該情境下 icon 必須用 `sa-icon sa-icon-1x`（18px）而非預設 20px，否則兩顆按鈕塞不進 72px 扣掉 `table-sm` cell padding 後的 64px。

> **72px 的前提是 file input 真的被藏起來**：per-row 上傳鈕的 `<input type="file">` 必須加 Tailwind 的 `class="hidden"`。2026-08 曾在 [advance-form](../Admin/src/app/features/admin/advance-requests/pages/advance-form/advance-form.html) 寫成 Bootstrap 的 `d-none`，而 Bootstrap CSS 已於 2026-02 移除、`tailwind.css` 只重定義了帶斷點的 `.d-md-none` 之類，無前綴的 `.d-none` 根本不存在 —— 該欄整個渲染出原生檔案輸入框（約 240px），把整張明細表撐開、其餘欄位被壓縮。詳見 §12.6。

**已套用**（2026-08，預支 / 預支沖銷全系列）：[advance-form](../Admin/src/app/features/admin/advance-requests/pages/advance-form/advance-form.html) / [advance-detail](../Admin/src/app/features/admin/advance-requests/pages/advance-detail/advance-detail.html) / [write-off-form](../Admin/src/app/features/admin/write-off-requests/pages/write-off-form/write-off-form.html)（唯讀預支明細 + 編輯實際花費明細兩張表）/ [write-off-detail](../Admin/src/app/features/admin/write-off-requests/pages/write-off-detail/write-off-detail.html) / [write-off-overview](../Admin/src/app/features/admin/write-off-requests/pages/write-off-overview/write-off-overview.html)（兩張表）。

> 明細表沒有共用元件，每張表各自維護 `<th>`；**改欄寬時同一系列的表要一起改**，否則詳情頁與編輯頁欄位對不齊。

### 7.1.3 欄位順序標準

明細表的欄位順序**跨申請單一致**，不因單別自訂。基準順序（有該欄才出現，沒有就跳過）：

```
檔案 → 發票號碼 → 發票日期 → 分類 → 項次 → 項目說明 → 單價 → 數量/單位 → 總價 → 現金 → 支票 → 備註 → 刪除鈕
```

- **發票欄（發票號碼 / 發票日期）一律緊接在檔案欄之後、分類之前**，不放表尾。理由是操作動線：上傳單據 → OCR 回填 → 就地核對號碼與日期，三件事在視線同一區塊完成；擺到 `備註` 後面會讓使用者在寬表裡左右來回。
- **備註永遠是最後一個資料欄**（刪除鈕欄除外）。
- 分組欄（如沖銷的「批次」）例外，置於最左。

> **改順序＝改四處**：form / detail / [approval-task-review](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-review/approval-task-review.html) 的該類型明細表 / PDF service，四處要一起動，且每處的 `<tfoot>` colspan 與 PDF `columnStyles` 索引都要跟著重算（見 §7.1.1 的提醒）。
>
> **已套用**：2026-08 出差請款（TPR）從「發票欄置尾」改為與請款 / 預支沖銷一致的置前 —— [travel-payment-form](../Admin/src/app/features/admin/travel-payment-requests/pages/travel-payment-form/travel-payment-form.html) / [travel-payment-detail](../Admin/src/app/features/admin/travel-payment-requests/pages/travel-payment-detail/travel-payment-detail.html) / approval-task-review 的 `travel_payment` 區塊 / [travel-payment-pdf.service.ts](../Admin/src/app/features/admin/travel-payment-requests/services/travel-payment-pdf.service.ts)。成因是該單 clone 自出差預支（無發票欄）後把兩欄接在既有欄位尾巴，而非比照請款系列。

### 7.1.4 申請日期欄（送簽後才有值）

「申請日期」＝**送簽日**（後端 `submittedAt`），不是建立草稿的 `createdAt`。草稿還沒有這個值，
顯示規則與「單號」完全一致：

| 位置 | 欄名 / 標籤 | 綁定 | 草稿顯示 |
|---|---|---|---|
| 各申請清單頁 | **一律「申請日期」**（不用「建立時間 / 申請時間」） | `submittedAt` | `—` |
| 詳情頁資訊卡 | 申請日期 | `submittedAt` | `（送簽後產生）` |
| 簽核作業清單 / 詳情 | 申請日期（清單欄位**與日期區間篩選**同基準） | `task.submittedAt` | 不適用（草稿不進簽核） |
| 列印 PDF | 申請日期 / 簽名欄「申請者」格日期 | `submittedAt` | 不適用 |
| 款項統計報表 | 申請日期（欄位**與日期區間篩選**同基準） | `submittedAt` | 不適用（報表排除草稿） |

```html
<!-- 清單頁 -->
<td class="text-muted small hidden lg:table-cell">
  {{ r.submittedAt ? (r.submittedAt | date:'yyyy-MM-dd') : '—' }}
</td>

<!-- 詳情頁 -->
<div class="text-muted small">申請日期</div>
<div class="fw-500">{{ r.submittedAt ? (r.submittedAt | date:'yyyy-MM-dd') : '（送簽後產生）' }}</div>
```

> `createdAt` 仍保留在 model 上（建立草稿時間），但**不再用於任何「申請日期」的顯示**。
> 主檔類清單（廠商 / 職稱 / 角色 / 簽核流程設定）的「建立時間」欄不是申請單，維持 `createdAt` 不動。

### 7.1.5 項次自動編號（2026-10 hotfix）

帳務類明細（預支 / 出差預支 / 出差請款 / 預支沖銷 / 出差預支沖銷）的「項次」**一律由系統依列序自動編號 1、2、3…，同仁不可輸入**：

- **編輯中的表單**：項次欄顯示 `{{ i + 1 }}`（純文字、無 input），刪列後自然重排，不需另寫 renumber。
- **送出 payload**：`seqNo` 一律以列序寫入（`itemsMeta.length + 1` 或 `idx + 1`），不再讀 FormControl；`seqNo` 控制項保留只為載入舊資料。
- **預支追加批次整張單連續編號**：`advance-form` 的 `seqOffset` ＝ 前面所有批次的明細筆數（`r.items.filter(x => x.roundNo < supplementRound).length`），追加批次顯示與送出都加上這個偏移。
- **唯讀 / 詳情 / 簽核作業詳情頁 / PDF 一律顯示 DB 存的值**（與已列印紙本一致）；存的是 `0`（2026-10 前的沖銷單沒有項次欄、一律存 0）時退回列序 `i + 1`，寫法 `{{ item.seqNo || (i + 1) }}` / `String(item.seqNo || idx + 1)`。
- 後端 `SeqNo` 不驗證、不重算（舊客戶端送來的值照存）。
- **請款（InvoiceItem）沒有 `SeqNo` 欄位，項次純顯示 `i + 1`**（2026-10-12 補上）：表單 / 詳情頁 / 簽核作業詳情頁 / PDF 四處皆依列序顯示、不入庫。可行的前提是讀取一律 `ORDER BY ii.Id` 且存檔為整批替換（依表單列序重新 insert），故列序即穩定的項次；日後若改成逐列 upsert 或換排序鍵，須改為入庫。預審仍無項次欄。

### 7.2 ⚠ 刪除按鈕標準（**重要**）

> **2026-05-09 起，所有明細列表的刪除按鈕一律統一為以下 pattern**。
> 範例參考：[travel-payment-form.html:285-288](../Admin/src/app/features/admin/travel-payment-requests/pages/travel-payment-form/travel-payment-form.html#L285-L288)、[user-form.html](../Admin/src/app/features/admin/users/pages/user-form/user-form.html)（HR Tab 9 個明細）

```html
<button type="button" class="btn btn-sm btn-ghost-danger inline-flex items-center"
        (click)="removeXxx(i)">
  <svg class="sa-icon" style="stroke:currentColor">
    <use href="/assets/icons/sprite.svg#x"></use>
  </svg>
</button>
```

特徵：
- Class **必為** `btn btn-sm btn-ghost-danger inline-flex items-center`（**禁用** `btn-outline-danger`、`btn-danger`）
- Icon **必為** `sprite.svg#x`（**禁用** `#trash`、`#trash-2`、`#delete`）
- SVG 一律加 `style="stroke:currentColor"`，確保 ghost-danger 紅色生效
- **純 icon-only**（無文字），靠 `aria-label` 或 tooltip 提供無障礙語意（若需要）

### 7.3 與其他「刪除按鈕」的差異

| 用途 | 樣式 | 範例 |
|---|---|---|
| 明細列表 row 刪除（icon-only） | `btn-ghost-danger` + `#x` | 上方 7.2 |
| 上傳檔案區塊「刪除檔案」（文字按鈕） | `btn-outline-danger` + 純文字 | `<button class="btn btn-sm btn-outline-danger">刪除頭像</button>` |
| 列表頁刪除主檔（破壞性，需確認） | `btn-danger` + 圖示 + 文字 | 通常配合 confirm modal |

> **常見錯誤**：誤把明細刪除做成 `btn-outline-danger` + 文字「刪除」，視覺過於搶眼。明細刪除應**低調**（ghost）。

### 7.4 TS 端 FormArray pattern

參考 [payment-form.ts:128-260](../Admin/src/app/features/admin/payment-requests/pages/payment-form/payment-form.ts)：

```typescript
form = this.fb.group({
  // ... 其他欄位
  invoices: this.fb.array([]),
});

get invoiceArray(): FormArray { return this.form.get('invoices') as FormArray; }
get invoiceControls(): AbstractControl[] { return this.invoiceArray.controls; }

private _invoiceGroup(item?: { id?: string; field1: string; amount: number }) {
  return this.fb.group({
    id:     [item?.id ?? null],
    field1: [item?.field1 ?? '', Validators.required],
    amount: [item?.amount ?? 0,  Validators.required],   // 下限視業務而定，見下方說明
  });
}

addItem() { this.invoiceArray.push(this._invoiceGroup()); }
removeItem(i: number) { this.invoiceArray.removeAt(i); }
```

> **金額欄要不要加 `Validators.min(0)`，看該張單有沒有「負向列」的業務需求**：
> **請款 / 預審**的明細金額**允許負數**（2026-09 解除限制），折讓、退款、扣款直接以負數列表達，
> 不必另開欄位或拆單；TS 端不掛 `min(0)`、HTML 的 `<input type="number">` 也不帶 `min="0"`，
> 兩處要一起拿掉（只拿掉其中一處，桌機瀏覽器的 spinner 或行動裝置鍵盤仍會擋）。
> 總額一律由 `reduce` 加總（前端）與 `Sum()`（後端）推得，負數天然正確，不需另做處理。
> **預支 / 出差 / 兩張沖銷**的 `unitPrice` 仍維持 `min(0)`（該類單無負向列語意，負值只會是誤植）。


### 7.5 載入後資料回填

```typescript
loadData(items: Item[]) {
  this.invoiceArray.clear();
  items.forEach(it => this.invoiceArray.push(this._invoiceGroup(it)));
}
```

明細列含日期欄位時，**格式轉換放在呼叫端**（builder 只收已格式化好的 string），寫法見 [§6 日期欄位回填](#日期欄位回填input-typedate重要)：

```typescript
items.forEach(it => this.invoiceArray.push(
  this._invoiceGroup(..., it.invoiceDate?.toString().slice(0, 10) ?? '')
));
```

### 7.5.1 下拉排除已選項目（互斥專案 autocomplete）

明細每列都要從**同一份清單**挑一個不重複的項目時（如加班申請的關聯專案：一列一專案、同單不可重複），每列的選擇器必須排除其他列已選過的值 —— 前端先擋掉，後端仍須保留重複驗證。專案一律用 [`<app-project-typeahead>`](#61-專案-autocompleteapp-project-typeahead)，以 `excludeIds` 傳入「其他列已選的 id」：

```ts
/** 第 index 列要排除的專案 id：其他列已選過的（後端亦擋重複專案） */
excludedProjectIds(index: number): number[] {
  return this.projectControls
      .filter((_, i) => i !== index)
      .map(g => g.get('projectId')!.value as number | null)
      .filter((v): v is number => v != null);
}
```

```html
<app-project-typeahead size="sm" formControlName="projectId"
                       [projects]="projects" [excludeIds]="excludedProjectIds(i)"/>
```

> 目前該列已選的值**不會**被自己排除（`filter((_, i) => i !== index)`）；元件顯示文字取自 `projects` 全清單，不受 `excludeIds` 影響，故已選值不會變空白。

### 7.5.2 明細合計顯示於表頭欄位

明細各列的數值需要在表單上方以「總計」呈現時（如加班申請的預估總時數 = 各專案時數加總），該欄改為**唯讀顯示 + 說明文字**，不可留成可編輯的 input（否則會出現兩個真相）：

```html
<label class="form-label fw-500">預估總時數（小時）</label>
<p class="form-control-plaintext fw-600 mb-0">{{ totalHours() | number:'1.1-1' }} h</p>
<div class="form-text">由下方各專案時數自動加總，不可直接編輯。</div>
```

`FormArray` 的值變動**無法用 `computed()` 追蹤**，須訂閱 `valueChanges`（與 §7.4 的 `project-form` 合計寫法一致）：

```ts
this.projectsArray.valueChanges.subscribe(() => this.recomputeTotalHours());

private recomputeTotalHours() {
  const sum = this.projectControls.reduce((acc, g) => acc + (+(g.get('estimatedHours')!.value ?? 0) || 0), 0);
  this.totalHours.set(Math.round(sum * 10) / 10);   // 對齊後端 decimal(5,1)
}
```

### 7.6 撥款明細（InstallmentsTable 共用元件 + 編輯版）

4 種有撥款的申請類型（請款 / 預支 / 出差預支 / 出差請款）共用以下 UI 模式：

#### 唯讀顯示版本（[`<app-installments-table>`](../Admin/src/app/shared/components/installments-table.ts)）

申請表單頁、詳情頁、列表頁皆引用此共用元件。**樣式對齊其他 detail 卡片**：

```html
<div class="card border-0 shadow-sm mb-6">
  <div class="card-header bg-transparent border-bottom flex items-center justify-between gap-2 fw-600 flex-wrap">
    <div class="flex items-center gap-2 flex-wrap">
      <svg class="sa-icon text-primary"><use href="...#credit-card"></use></svg>
      撥款明細
      <span class="badge ..."><!-- Unpaid / PartiallyPaid / FullyPaid --></span>
      <span class="text-muted small">已撥 X / Y 期</span>
    </div>
    <div class="text-muted small">撥款總額：已撥 / 總額 元</div>
  </div>
  <div class="card-body p-0">
    <div class="table-responsive">
      <table class="table table-sm mb-0"><!-- thead.table-light --></table>
    </div>
  </div>
</div>
```

**欄位**：期數 / 預計撥款日 / 實際撥款日 / 金額 / 備註 / 狀態（badge bg-success「已撥」or bg-secondary「未撥」）。已撥列底色加深（`bg-[--bg-base]`）。

**呼叫端**（一律不需外層 `mb-*` wrapper，元件內已含 `mb-6`）：
```html
<app-installments-table
  [installmentsInput]="r.installments"
  [paymentStatus]="r.paymentStatus"
  [totalAmount]="r.totalAmount" />
```

#### 編輯版本（[`<app-installments-editor>`](../Admin/src/app/shared/components/installments-editor.ts)）

**2026-07 抽出為共用元件**（原本寫在 approval-task-review 內部）。抽離原因：預支沖銷簽核頁需要**同一頁放兩個編輯器**（本單的差額撥款 + 關聯預支單的撥款明細），單一 `installmentsForm` 無法支撐。

兩種 `mode`：

| mode | 使用時機 | 差異 |
|------|---------|------|
| `review` | 待審核（pending）財務簽核當下 | 無「實際撥款日」欄、無儲存鈕；由外層審核表單於送出時一併帶出（`viewChild` → `editor.value()` / `editor.valid()`） |
| `manage` | 已核准（approved）後回來管理 | 多「實際撥款日」欄與「儲存撥款明細」按鈕，`(save)` 輸出 `InstallmentInput[]` 由父層 dispatch 到對應 service |

主要 input：`totalAmount`（應撥總額）/ `installments` / `title` / `totalLabel` / `hint` / `required` / `statusLabel` / `statusClass` / `message` / `error` / **`checkTotal`**。

**款別欄（2026-11-24，僅預支單）**：傳入 `checkTotal`（預支單月結合計，含 0）即啟用；`null`（預設）＝其他類型不顯示、`value()` 也不送 `paymentMethod`。
- 「期數」右側多一欄下拉（未分類 / 現金 / 月結），`style="min-width: 6.5rem"`（表格 auto layout 會把欄寬壓窄，只設 `<th>` 寬度「未分類」仍會截字）；**不隨已撥款列鎖定**（舊資料須能補標）。
- 表格上方對照列：現金 / 月結各自「已排 / 合計（已撥）」＋未分類金額，不一致時黃字「僅提示，仍可儲存」——**不影響「儲存撥款明細」按鈕狀態**。
- 新增一期的預設款別：只有現金或只有月結的預支單直接帶入，兩者皆有則留白。
- 對照計算共用 [`shared/utils/installment-payment-method.ts`](../Admin/src/app/shared/utils/installment-payment-method.ts)（`summarizeByPaymentMethod` / `defaultPaymentMethod`），唯讀表 `<app-installments-table [checkTotal]>` 亦同（多「款別」欄＋對照列）。
- **預支單的 `totalAmount` / `checkTotal` 一律傳後端的應撥總額**（`payableTotal` / `payableCheckTotal`，沖銷頁為 `advancePayable*`，fallback `grandTotal` / `checkTotal`），編輯器 `totalLabel="應撥總額"`；唯讀表另傳 `[budgetTotal]`＝預支總額，兩者不同時加註說明（2026-11-24）。
- 呼叫端：簽核頁本單編輯器傳 `task.advanceDetail ? task.advanceDetail.checkTotal : null`（只對 advance 啟用）、沖銷簽核頁關聯預支編輯器傳 `advanceCheckTotal ?? 0`。

> **預支沖銷的 `totalAmount` 不是整單金額**，而是 `refundDue`＝本次沖銷造成的超支增額（後端 `WriteOffRefundCalculator` 算好帶回；2026-11-23 起只算現金超支、全數補撥同仁，月結不計）。`refundDue = 0` 時整個撥款區塊不顯示。

UI 行為規範（5 種申請類型一致）：

| 元件 | 規則 |
|------|------|
| **「+ 新增一期」按鈕** | 僅 `SUM(已填金額) ≥ 申請總額` 時禁用。⚠️ **不可再加 `FullyPaid` 條件**（見下方警告） |
| **「儲存撥款明細」按鈕** | 僅 `SUM ≠ 申請總額` 時禁用。⚠️ 同上 |
| **金額 input** | `min="1" step="1"`（整數，≥ 1）；`[attr.max]="installmentRowMax(task, i)"` 動態 = 申請總額 − 其他列已填 |
| **預計撥款日 / 實際撥款日 / 金額 / 備註 input** | 已撥款列（`isInstallmentLocked(row)`）：`[attr.readonly]="true"` + `[class.bg-light]="true"` |
| **刪除按鈕（⨯）** | 已撥款列：完全隱藏；只剩 1 列時也隱藏 |
| **「編輯」/「取消」鈕（2026-10-21）** | 僅 `manage` mode 的已撥款列，放在刪除鈕同一格（`btn-link`）。「編輯」只解鎖該列實際撥款日（`editingIds` signal 記原值，「取消」還原），清空時該格 `is-invalid` 且「儲存撥款明細」禁用（`editingPaidAtValid()`）；更正中顯示黃字提示「儲存後會重新發送已撥款通知」。`rebuild()` 重載時清空編輯狀態 |
| **剩餘額度 hint** | 在標題列顯示「剩餘 X 元」，即時反映 `申請總額 − installmentsSum()` |

**元件內部 helpers 命名**：
- `canAddRow()` — 是否可新增
- `sumValid()` — SUM 是否等於應撥總額
- `rowMax(index)` — 單列金額 max（剩餘額度）
- `isLocked(row)` — 列是否已鎖定

**父層取值 API**（`review` mode 由外層表單送出時用）：`value()` / `valid()` / `sum()` / `markAllAsTouched()`。

> ⚠️ **禁止用 `paymentStatus === 'FullyPaid'` 當禁用條件**（2026-07 移除）：**追加預支**核准後申請總額會變大，原本 FullyPaid 的單必須能補一期把新增金額排入。若沿用 FullyPaid 鎖定，財務端湊不到 `SUM == 總額`，而後端在財務步驟又強制必填撥款明細 → **整張單卡死無法核准**。已撥款列的保護改由 `isInstallmentLocked(row)`（欄位 readonly + 隱藏刪除鈕）與後端 `InstallmentValidator` 負責，兩者已足夠。

> 後端 `InstallmentValidator.Validate` 提供等同的伺服端防線（序號連續、SUM == 總額、已撥款列不可刪、僅實際撥款日可更正或清空（2026-11-10 起可清空，清空＝該期退回未撥款）），前端為 UX，後端為強制驗證。

### 7.7 沖銷金額摘要（[`<app-write-off-summary>`](../Admin/src/app/shared/components/write-off-summary.ts)）

預支沖銷的「沖銷資訊」卡片金額區，**詳情頁與簽核頁共用同一份呈現**（2026-07 取代原本兩處各自硬寫的 4 格摘要）。

版面：左右兩張小表 + 下方餘額列。

| 區塊 | 內容 |
|------|------|
| 左：**預支批次** | 第 1 次 / 第 2 次…（`AdvanceRequestItem.RoundNo`，標籤共用 [`roundLabel()`](../Admin/src/app/features/admin/advance-requests/models/advance-request.model.ts)）+ 預支日期 + 金額，footer 為「預支加總」 |
| 右：**已沖銷** | 第 1/2/3… 次沖銷（`WriteOffRecord.WriteOffNo`）+ 單號 + 金額，本單標 `本單` badge 並套底色，footer 為「已沖銷加總」 |
| 下：**餘額列** | 本次沖銷 / 待沖銷餘額（負數為 `text-red`）/ 本次應撥差額（`refundDue > 0` 才顯示；2026-11-23 起 `refundDue` 只算現金超支，下方灰字固定「現金沖銷超出現金預支，公司須補撥給同仁（月結另列、不計）」） |

Input：`advanceRounds` / `writeOffHistory` / `currentGrandTotal` / `refundDue` / `advanceReturnedTotal`（他單已核准繳回，後端帶回）/ `currentReturnedAmount`（本單繳回）。加總一律由陣列 `reduce` 推導，不吃任何快取欄位。

**2026-10 底部新增「結清對帳」四行表**：原始預支金額 / 實際費用核銷 / 現金・匯款繳回 / **尚未結清金額**（**2026-11-23 起現金與月結分開、不互抵**：「現金・匯款繳回」列顯示 `cashDifference()` ＝ 現金預支 − 現金核銷（正＝申請人應繳回、負＝公司應補撥，負數 `text-red`），實際已繳回另列「已繳回」子列；尚未結清 `unsettled()` ＝ 現金差額 − 已繳回，已核准讀後端 `ledger.outstanding`。表尾灰字「月結差額」＝ 月結預支 − 月結核銷、不含現金，不掛警示）。≠ 0 以 `text-warning` + 「未結清」badge 警示（**只警示、不擋結案**）。已沖銷歷史列若該次有繳回，金額下方以小字「繳回 N（yyyy-MM-dd）」呈現（日期取 `WriteOffRound.returnedAt`）。沖銷清單頁金額欄同樣以小字「繳回 N」標示（純匯回單金額為 0，不標會看不出有繳回）。**預支單詳情頁**於「結案與退款資訊」卡之前有「沖銷與繳回紀錄」卡：一張沖銷一列（次別 / 單號 / 狀態 badge / 費用核銷 / 同仁繳回 / 繳回日期 / 匯款證明 eye 鈕開 file-preview-modal），非已核准列 `text-muted`，表尾「已核准合計」與「尚未結清」（同 `unsettled()` 的警示樣式）。**尚未結清為負且公司已補撥足額**（`overspendSettled()`：`unsettled < 0 && overspendPaidTotal ≥ −unsettled`）時改為 `text-green` + `badge bg-success-subtle text-success`「已結清（yyyy-MM-dd 已撥匯）」，`write-off-summary`（inputs `overspendPaidTotal` / `overspendLastPaidAt`）與預支詳情卡同判準。

**同仁匯回預支餘額（現金／匯款繳回）**：
- 唯讀呈現統一用 [`<app-write-off-returned-info>`](../Admin/src/app/shared/components/write-off-returned-info.ts)（金額 / 日期 / 證明檔），詳情頁、彙總頁（每張沖銷單卡內）、簽核頁共用；`amount` 為空或 0 整塊不顯示，點證明檔 emit `(preview)` 由父層開 `file-preview-modal`。
- 表單（write-off-form）在「附件」卡上方有獨立卡片「同仁匯回預支餘額」：金額（min 0）+ 匯款／繳回日期（`min`/`max` 取 `date-bounds`）+ **單張證明上傳**（見 §12.1b）。**最右欄為唯讀「匯款資訊」**（2026-10-21，公司收款帳戶兩組：雅比斯國際創意策略 / 疆界地域美學，戶名＋分行＋帳號，寫死於 HTML、帳號以 `font-monospace` 呈現），四欄 `col-12 col-md-6 col-lg-3`。**繳回金額不計入沖銷金額**；金額 > 0 時前端先擋「需日期與證明」，後端再驗一次。**費用明細與繳回至少擇一**（getter `hasContent` 控儲存／送出按鈕）：純匯回時明細可為 0 列，明細空列提示會說明；詳情頁明細表 `@empty` 顯示「無費用明細（僅匯回預支餘額）」。

### 7.7.1 分類小計 / 預支 vs 沖銷對照表（2026-10-21）

客戶要「快速比對預支與沖銷差異」，預支 / 預支沖銷的明細下方一律掛 [`<app-category-subtotals>`](../Admin/src/app/shared/components/category-subtotals.ts)（加總純函式 [`sumByCategory()`](../Admin/src/app/shared/utils/category-subtotals.ts)：依 `ITEM_CATEGORIES` 排序、未知分類其後、空白併為「未分類」置末）。

| 模式 | 條件 | 呈現 |
|---|---|---|
| 單欄 | 只給 `advanceItems` **或** 只給 `currentItems` | 分類｜小計＋合計（預支表單 / 詳情 / 簽核頁；尚未選預支單的沖銷表單） |
| 對照 | `advanceItems` 與 `currentItems` 都給 | 分類｜預支｜前次沖銷（有前次才顯示）｜本次沖銷｜差額＋合計；差額 = 預支 − 前次 − 本次，>0 `text-green`、<0 `text-red` |

- 前次沖銷以 `priorHistory`（整份 `writeOffHistory`）傳入，**不要**在模板內即時 `map` 出新陣列（Angular 會因每輪產生新參照而報 NG0100）。
- **「前次」的定義單一真相為 `priorWriteOffRounds()`**（approval-task.model.ts）：只取 `writeOffNo` 排在本單之前者（同號比 Id）；history 無本單（新增表單）時全部算前次。前次沖銷卡、分類對照表、沖銷 PDF 三處共用 —— 只排除 `isCurrent` 會在檢視第 1 次沖銷時把較晚的第 2 次也列為「前次」。狀態文字一律走 `writeOffRoundStatus()`（含預支 PDF 的逐張沖銷表）。
- 表單端的「本次」資料由 `form.valueChanges` 寫入 signal 快照（`itemsSnap` / `currentItemsSnap`），輸入即時更新。
- 樣式比照 `write-off-summary`：`border rounded overflow-x-auto` + `table table-sm small`，對照表加 `min-w-[420px]` 讓手機橫向捲動。

相關共用元件：
- [`<app-advance-items-readonly>`](../Admin/src/app/shared/components/advance-items-readonly.ts)（`items` / `rounds` / `title`）：預支費用明細唯讀表（批次欄 + `isFirstOfRound` 留白 + 含追加 badge + 合計），沖銷表單 / 沖銷詳情 / 簽核頁（write_off）共用。
- [`<app-prior-write-offs>`](../Admin/src/app/shared/components/prior-write-offs.ts)（`history`）：「前次沖銷紀錄」卡，一張沖銷一列（次別｜單號｜狀態 badge｜金額｜繳回），點列展開明細（發票號碼 / 分類 / 項目 / 總價 / 現金 / 支票）；無前次沖銷整張卡不顯示。
- **沖銷狀態 badge 單一真相** `writeOffRoundStatus(round)`（[approval-task.model.ts](../Admin/src/app/features/admin/approval-tasks/models/approval-task.model.ts)）：approved→已核准（success-subtle）／pending 且 `financePassed`→財務已審（info-subtle）／pending→審核中（warning-subtle）／returned→退回修改（warning-subtle）／draft→草稿（secondary-subtle）。`write-off-summary` 已沖銷列、`prior-write-offs`、沖銷 PDF 狀態文字共用；badge 僅標示，**不改變已沖銷加總**。
- 沖銷 PDF 於本次明細前列「前次沖銷紀錄」；逐張沖銷明細表畫法抽成 [`drawWriteOffTable()`](../Admin/src/app/shared/services/pdf-write-off-table.ts)，預支 PDF 與沖銷 PDF 共用。

### 7.8 支票已支付欄（預支沖銷明細）

支票由公司**直接付給廠商**，不是撥給員工的錢，因此不進撥款分期，改以沖銷明細的勾選註記。

- **簽核頁整欄對所有審核者顯示**（2026-07 改：原本非財務體系整欄不渲染，改為欄位照常顯示、checkbox `disabled` 反白），可否操作靠 `canMarkCheckPaid(task)`
- **可勾範圍＝財務管理部**（`FINANCE_STEP_DEPT_CODES`，比對**登入者自身部門**）**或 Superadmin**。2026-07 收窄：原本用 `auth.isFinanceDept()`（`FINANCIAL_AND_ABOVE_DEPT_CODES`，含總監室 / 會計室 / Jabez HQ）導致財務管理部以外的人也能勾，現與撥款日 / 撥款明細 / 結案同範圍
- 簽核頁（財務管理部 / Superadmin，單子 pending 或 approved）：checkbox 可勾，變更即呼叫 `PATCH /write-off-requests/{id}/check-payments`，樂觀更新不重載整頁
- 簽核頁（非財務管理部，或單子非 pending / approved）：同一顆 checkbox `disabled` 反白，仍顯示已勾狀態；依 §8.5 綁 `[title]` 說明原因，原因收斂在 `checkPaidDisabledHint(task)`（空字串＝可勾），title 文字由 `checkPaidTitle(task, item)` 產出（已勾選改顯示勾選日期與勾選人）
- 詳情頁 / 彙總頁：唯讀顯示 `✓`（`title` 帶勾選日期與勾選人）或 `—`
- `checkAmount === 0` 的列一律顯示 `—` 且不可勾（後端同步擋下）
- 表尾統計：`已支付 N / M 筆`

> ⚠️ 沖銷單被**退回修改**後申請人重填明細時，`UpdateAsync` 會整批取代 items，支票支付註記將被清空。實務上退回發生在財務核准前，可接受。

### 7.9 金額三欄連動（總價 = 現金 + 支票）

**預支沖銷申請**（[write-off-form](../Admin/src/app/features/admin/write-off-requests/pages/write-off-form/write-off-form.ts) 實際花費明細）與**預支申請**（[advance-form](../Admin/src/app/features/admin/advance-requests/pages/advance-form/advance-form.ts) 預算明細，含追加批次）的明細，**總價 = 現金 + 支票**，三欄輸入其中兩欄自動算出第三欄（`onAmountInput(ctrl, 'total' | 'cash' | 'check')` 綁在三個 input 的 `(input)`）。兩表單共用同一套規則，改一邊須同步改另一邊。

推算哪一欄取決於該列的總價是否**已確立**（`_pinnedTotals: Set<列 id>`）：

| 總價狀態 | 何時進入 | 輸入現金 | 輸入支票 |
|---|---|---|---|
| **已確立** | 單價×數量（`calcTotal` → `setTotal`）/ 手動輸入總價 / OCR 帶入（僅沖銷）/ 編輯・追加模式回填（`_itemGroup` 中 `totalPrice > 0`） | 推算支票 = 總價 − 現金 | 推算現金 = 總價 − 支票 |
| **未確立** | 「手動新增行」/「新增項目」的空白列 | 推算總價 = 現金 + 支票 | 同左 |

- **總價不會被現金 / 支票反推變小**（已確立時），否則單價×數量 算出的總價會被打壞
- 單價 / 數量 變動時**保留支票金額**，差額由現金吸收（支票為 0 時 ＝ 現金等於總價，與舊行為相同）
- 推算值一律 `Math.max(0, …)` 不為負；被 0 截斷時（如支票 > 總價）以 `amountWarnings`（`Map<列 id, string>`，比照 §12.5c 的 `invoiceWarnings` 樣式與刪列清理）顯示紅字提示，**僅提示、不阻擋送出**
- 所有推算寫入用 `setValue(v, {emitEvent: false})`，避免連鎖觸發
- 表頭下方固定一行 `text-muted small` 說明：「總價 = 現金 + 支票，任兩欄輸入後自動算出第三欄」（預支申請的唯讀模式 `isReadOnly` 不顯示）

### 7.10 清單分組母層 + 彙總頁（預支沖銷）

[write-off-list](../Admin/src/app/features/admin/write-off-requests/pages/write-off-list/write-off-list.html) 依 `advanceRequestId` 把同一張預支單的沖銷單 group 起來：**單筆直接畫一般列，≥ 2 筆才畫母層摘要列**（預設收合，點列切換展開；子列以 `border-l-2 border-[var(--forest)]` 標示縮排）。

母層列的規則：

- **操作欄有「檢視」**（icon `#eye`），連到彙總頁 `['by-advance', advanceRequestId]`；因為整列本身是 toggle，連結必須 `(click)="$event.stopPropagation()"`，否則點檢視會順帶收合群組
- 母層列不可用 `colspan` 蓋掉尾端欄位——尾欄要放操作鈕時，中間空白欄逐格補 `<td>`，且 `hidden lg:table-cell` 的欄位（如建立時間）空白 td 要**帶上同一組 class**，否則窄螢幕欄數對不齊
- 母層金額欄顯示「已沖銷 / 預支總額」，狀態 / 時間欄留白（群組沒有單一狀態）
- **「專案 / 活動名稱」欄（2026-11）**：三行 —— 專案代號（monospace）/ 專案名稱（`text-muted small`）/ 預支單的活動名稱（`small`）。同一專案常有多張預支單，只列專案時整頁看起來都一樣、分不出是哪個活動的沖銷；母層列、單筆列、子列三處同一寫法，資料為清單既有的 `activityName`

彙總頁（[write-off-overview](../Admin/src/app/features/admin/write-off-requests/pages/write-off-overview/)）走**詳情頁版型**（`col-12 col-xl-10`）：預支資訊卡 → 沖銷單一覽表卡 → 預支費用明細卡 → `<app-installments-table>`（預支撥款）→ 逐張沖銷單卡（明細 / 附件 / 該次差額撥款 `<app-installments-table>`）。共用元件維持 card 結構，故一律放在卡片**外層同級**，不塞進 `card-body`（避免卡中卡）。

### 7.11 單月薪資明細（[`<app-payroll-detail-card>`](../Admin/src/app/shared/components/payroll-detail-card.ts)）

「應發項目 / 扣款項目（+ 本月請假紀錄）」的唯讀薪資明細，2026-08 從 `payroll-form` 抽出成共用元件，供兩處使用：

| 使用者 | 頁面 | `showNetSalary` |
|---|---|---|
| 人事（`payroll:read`） | `/admin/payroll/{id}` 薪資調整頁 | `false`（該頁另有可即時預覽的「實領薪資」卡片，會隨表單輸入變動） |
| 一般員工 | 個人資訊 →「過往薪資」Tab 展開列 | `true`（表尾附「實領薪水」列＋育嬰留停負數警語） |

- 結構同其他 detail 卡片：`card border-0 shadow-sm` + `card-header` + `card-body p-0` + `table table-hover`。
- 分區列用 `<tr class="table-light">`＋`text-primary`（應發，icon `#plus-circle`）／`text-danger`（扣款，icon `#minus-circle`）。
- 加給、各假別扣薪、勞退自提**有值才顯示該列**（`@if`），避免一堆 0 的雜訊。
- 假別中文與時數格式一律 import [`LEAVE_TYPE_LABELS` / `formatLeaveDuration`](../Admin/src/app/features/admin/leave-requests/models/leave-request.model.ts)，不在元件內另抄一份對照表。

> 展開列的用法：`<td colspan="欄數" class="p-4 bg-[var(--bg-elevated)]">` 內放此元件，讓明細與清單列在視覺上分層。

---

## 8. 按鈕規範

### 8.1 顏色語意

| 用途 | Class | 範例 |
|---|---|---|
| 主要動作（送出 / 建立 / 更新） | `btn btn-primary` | 「建立」「更新」「送出申請」 |
| 次要動作（取消 / 返回） | `btn btn-outline-secondary` | 「取消」「返回列表」 |
| 危險動作（刪除主檔） | `btn btn-danger` | 「刪除員工」 |
| 明細刪除（icon-only） | `btn btn-ghost-danger inline-flex items-center` | FormArray row 移除 |
| 文字刪除（檔案上傳區塊） | `btn btn-outline-danger` | 「刪除頭像」 |
| 補強提示動作 | `btn btn-outline-info` | 「寄出帳號通知」 |
| 編輯（warning 語意） | `btn btn-warning` | 「編輯」 |

### 8.2 按鈕尺寸

| 場景 | Class |
|---|---|
| 預設大小（表單底部主按鈕） | （不加 size class）|
| 卡片內次要按鈕 | `btn-sm` |
| 表格 row 內按鈕 | `btn-sm` |
| 大型 Hero CTA | `btn-lg`（少用）|

### 8.3 主要按鈕位置

**主檔表單底部：**

```html
<div class="mt-6 flex gap-2">
  <button type="submit" class="btn btn-primary">{{ isEdit ? '更新' : '建立' }}</button>
  <a routerLink="/admin/<list>" class="btn btn-outline-secondary">取消</a>
</div>
```

**申請表單底部（編輯模式）：**

```html
<div class="mt-6 flex gap-2">
  <button type="submit" class="btn btn-outline-secondary">{{ isEdit ? '儲存' : '儲存草稿' }}</button>
  <button type="button" class="btn btn-primary" (click)="submitForApproval()">送出申請</button>
  <a routerLink="/admin/<list>" class="btn btn-outline-secondary">取消</a>
</div>
```

**申請表單底部（唯讀模式）：**

```html
<div class="mt-6">
  <a routerLink="/admin/<list>" class="btn btn-outline-secondary">返回列表</a>
</div>
```

### 8.4 載入中狀態

按鈕呼叫非同步動作時，使用 `[disabled]` + spinner：

```html
<button type="button" class="btn btn-primary"
        [disabled]="submitting()"
        (click)="submit()">
  @if (submitting()) {
    <span class="inline-block w-4 h-4 border-2 border-current border-t-transparent rounded-full animate-spin me-1"></span>
    處理中…
  } @else {
    送出
  }
</button>
```

### 8.4.3 打卡處理中 / 未完成遮罩（2026-11）

打卡頁（`dashboard`）的四個打卡動作不適用上面的「按鈕 disabled + spinner」：按下到真正送出要 4–12 秒（定位＋挑戰碼最短停留），
而下班打卡的確認視窗一按就關，使用者會以為已完成而鎖屏 / 切走，請求根本沒送出。故以 `punchState` signal 控制全畫面遮罩：

- **`working`**：spinner ＋「○○處理中…」＋紅字「看到『○○成功』前，請勿關閉或離開此頁面。」
- **`failed`**：「○○未完成」＋原因（後端訊息或取不到定位），**須按「我知道了」才關閉**，不可用會自動消失的 toast。
- 成功：直接收掉遮罩，沿用成功 toast 與今日卡片。

遮罩 `z-index: 1075`（高於頁面、低於 toast 1080），`role="alertdialog"`。只有「未完成就離開會造成實質損失」的動作才用，一般表單送出仍走 §8.4 / §8.4.1。

### 8.4.1 申請表單「儲存 / 送出」必須有 in-flight 鎖（**重要**）

申請表單的儲存 / 送出會做 multipart 上傳（發票、附件），一送好幾秒。
**按鈕在請求期間必須 disabled + spinner**，否則畫面毫無反應，使用者會再按一次，
**每按一次就是一個 POST，同一張單會被建立多筆**（2026-08 預支沖銷實際踩過）。

三個要點缺一不可：

```ts
/** 儲存 / 送出進行中（鎖按鈕 + spinner） */
saving = signal(false);

submitForApproval() {
  if (this.saving()) return;                     // ① 方法層再擋一次（連點的第二下可能早於變更偵測）
  this.saving.set(true);
  const save$ = this.editId                      // ② 判斷依據是「後端已有這張單的 id」，不是路由模式旗標 isEdit
    ? this.service.update(this.editId, fd)
    : this.service.create(fd);
  save$.subscribe({
    next: saved => {
      this.editId = saved.id;                    // ③ create 成功立刻記住 id
      this.service.submit(saved.id).subscribe({  //    → 後續 submit 失敗時重送走 update，不會再建一張新單
        next:  () => { this.saving.set(false); this._onSubmitted([...]); },
        error: err => { this.saving.set(false); this.errorMsg.set((err.error?.message ?? '送出失敗') + '（草稿已保留，修正後可直接再送出）'); },
      });
    },
    error: err => { this.saving.set(false); this.errorMsg.set(err.error?.message ?? '儲存失敗'); },
  });
}
```

- `isEdit` 只用於「標題 / 版面呈現」，**不可**在 create 成功後翻轉（會讓新增模式的預支單選擇區塊整塊換掉）
- 錯誤時務必 `saving.set(false)`，否則按鈕永久鎖死
- **11 支申請表單已全數套用**（請款 / 預支（含追加批次）/ 出差預支 / 出差請款 / 預支沖銷 / 出差預支沖銷 / 請假 / 銷假 / 加班 / 假日執行活動 / 預審）。新增申請表單時比照辦理
  - **簽核作業詳情頁的「提交審核」同樣要鎖**（2026-09 補）：後端雖有 `ApprovalStatus != "pending"` 守門，但連按的兩個請求會在第一個 commit 前一起讀到 pending，
    同一關卡因此寫入**兩筆 ApprovalRecord**（實際發生過：同一位總監相隔 1.1 秒的兩筆 step3 紀錄），PDF 簽名欄與簽核時間軸會出現重複簽章。
    `submitting` signal + 方法層 `if (this.submitting()) return;`，**成功後導頁不解鎖**、只在錯誤時 `set(false)`
  - 銷假表單的鎖寫在 `canSave` getter（`!this.saving() && …`），兩個方法都走該 getter，效果相同
  - 預支的「新增追加批次」是 `POST /advance-requests/{id}/supplements` 建立即送簽的單一請求，連按同樣會建出兩個批次，故 `_submitSupplement()` 內也上鎖

### 8.4.2 表單內按 Enter 不得直接送出

申請表單為 `<form [formGroup] (ngSubmit)="save()">` + `type="submit"` 的儲存鈕，
瀏覽器預設**在任一 `<input>` 按 Enter 就會觸發 ngSubmit**，使用者打完金額順手按 Enter
就會建立草稿並跳回列表，只看到頁面莫名跳走，誤以為資料沒存到而重做一次。

```html
<form [formGroup]="form" (ngSubmit)="save()" (keydown.enter)="onEnterKey($event)">
```

```ts
/** 表單內按 Enter 不送出（textarea 換行不受影響） */
onEnterKey(event: Event) {
  const tag = (event.target as HTMLElement)?.tagName;
  if (tag !== 'TEXTAREA') event.preventDefault();
}
```

### 8.5 disabled 必須說明原因

當按鈕的 `[disabled]` 來自**業務條件**（而非單純 loading）時，必須同時綁 `[title]` 說明原因，
否則使用者只看到一顆灰掉的按鈕、無從得知要先做什麼。

把原因收斂成一個 `computed`（回傳空字串代表可按），而非在 template 內寫多層三元式：

```ts
/** 加班開始 disabled 時的原因提示 */
overtimeStartHint = computed<string>(() => {
  const r = this.todayRecord();
  if (r?.overtimeStartTime) return '今日已打加班開始卡';
  if (this.approvedRequests().length === 0) return '今日無已核准的加班申請單';
  if (!r?.clockOutTime && !r?.canOvertimeWithoutClockOut) return '請先打下班卡（今日為上班日）';
  return '';
});
```

```html
<button class="btn btn-outline-primary"
        [disabled]="!canOvertimeStart()"
        [title]="overtimeStartHint()"
        (click)="onOvertimeStartClick()">加班開始</button>
```

範例：dashboard 打卡四鈕（`features/dashboard/pages/dashboard/`）。
條件牽涉後端業務規則時，**由後端回一個結論旗標**（如 `canOvertimeWithoutClockOut`），
前端不重組規則，避免前後端判定漂移。

**打卡送出流程（防機器人打卡，2026-10）**：四鈕共用 `performAction()`，按下後
`Promise.all([取 GPS, 取挑戰碼, 取 Turnstile token])` → **GPS 必填（2026-11 恢復；2026-10-11～11 月初曾為選填）**：取不到即 error toast 並中止、不送出（右欄定位卡顯示紅色
「無法取得定位，未完成打卡」＋開啟定位權限的說明）；`_getGps()` 先高精度 8 秒、失敗再以
`enableHighAccuracy:false` + `maximumAge:300000` 降級一次（地下室改用 Wi-Fi／基地台定位），`PERMISSION_DENIED` 不重試 → 挑戰碼停留不足 `minWaitMs`
時以「收到回應」起算補等（+300ms 緩衝）→ 送出時帶 `challengeToken`、`turnstileToken` 與 `accuracy`。
Turnstile 走 `shared/services/turnstile.service.ts`：script **第一次呼叫才動態載入**、每次 render 新 widget 取得 token 後立即 remove
（token 只能驗證一次）、`appearance: 'interaction-only'`（容器 `#turnstileBox` 平常為空，Cloudflare 起疑才浮出勾選框）；
**載入失敗 / 逾時（15 秒）/ sitekey 為空一律回 null、不在前端擋**，由後端 `Turnstile:Mode` 決定。
sitekey 在 `environment*.ts` 的 `turnstileSiteKey`；`staticwebapp.config.json` 的 CSP 須於 `script-src` / `frame-src` / `connect-src`
放行 `https://challenges.cloudflare.com`，漏了 widget 會被靜默擋下。
期間 `loading` 一律 true（按鈕 disabled），收尾放在 `finally`。前端先擋 GPS 只為給明確指引，
真正的防線在後端 `AttendancePunchGuard`，見 [business/attendance-clock-rules.md §防機器人打卡](business/attendance-clock-rules.md#防機器人打卡2026-10-hotfix)。

### 8.6 列印 PDF 按鈕的顯示條件

**8 種紙本單**（請款 / 預審 / 預支 / 預支沖銷 / 出差預支 / 出差預支沖銷 / 出差請款 / 假日執行活動）
的申請詳情頁，列印按鈕一律：

```html
<!-- 紙本流程：主管簽核完畢後即印出紙本寄回會計室，故送出（非草稿）後就能列印 -->
@if (r.approvalStatus !== 'draft') {
  <button class="btn btn-outline-secondary inline-flex items-center gap-1"
          (click)="printXxx()" [disabled]="pdfLoading()"> … </button>
}
```

- **不可收緊成 `=== 'approved'`**：送出成功彈窗（[submit-success-modal.ts](../Admin/src/app/shared/components/submit-success-modal.ts)）明寫「請於**單位主管簽核完畢後**，再印出<單別>連同紙本單據寄回會計室」——紙本要在流程**中途（pending）**印，收緊會直接擋掉紙本流程。
- **draft 不可印**：草稿還沒有單號以外的簽核事實，印出來是張空白單。
- **未簽的關卡在簽名欄留白**：`buildDynamicSignBlocks` 依 `flow.steps` 產生欄位、有 `ApprovalRecord` 的才填簽章與日期，pending 印出來就是「已簽的有章、未簽的留白」。
- **PDF service 內不可再放狀態閘**：`printXxx()` 只擋資料不足（如 `if (!task.paymentDetail) return;`），不得再寫 `task.status !== 'approved'` —— 否則按鈕看得到、按了沒反應（此坑已於 2026-08 在 `payment-pdf.service.ts` 踩過）。
- **簽核作業頁（[approval-task-review](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-review/approval-task-review.html)）的列印按鈕放在頁首、不綁 `task.status`**（2026-09 改）：
  原本 8 個按鈕全擠在 `@else if (task.status === 'approved')` 分支裡，審核者在**待審 / 退回修改中 / 已拒絕**三個階段完全看不到列印——
  而「主管簽完就印紙本寄回會計室」正是**待審階段**要做的事，等於整條紙本流程在審核者側被擋掉。
  簽核台上的單必為非草稿，故頁首那組按鈕**只判 `applicationType` 與該類型的 detail 是否載回**，不再加狀態條件；
  已核准分支裡只留「返回列表」。同理，兼作檢視頁的 [payment-form](../Admin/src/app/features/admin/payment-requests/pages/payment-form/payment-form.html) /
  [pre-review-form](../Admin/src/app/features/admin/pre-review-requests/pages/pre-review-form/pre-review-form.html) 也把列印從「已核准」卡片搬到頁首，條件為 `approvalStatus !== 'draft'`。
- **預審申請 2026-09 起併入紙本規則**：詳情頁條件由 `=== 'approved'` 改為 `!== 'draft'`，與其餘 7 種一致。
- **簽核作業頁另補上出差預支 / 假日執行活動兩種列印**（2026-09）：原本只有 6 種，審核者印不到這兩張；
  兩者共用 `TravelRequest`（`travelDetail.travelRequestId`）但版面不同，故分別走 `TravelPdfService` / `HolidayTravelPdfService`，
  資料各自以 `TravelRequestService` / `HolidayTravelRequestService` 的 `getById` 取回。

### 8.7 列印 PDF 的共同表頭：單號（右上角）

每一種紙本單的 PDF **都要印出自己的單號**，位置一律在標題同一列的右上角，樣式固定：

```ts
// ── 單號（右上角）──
doc.setFont(F, 'normal');
doc.setFontSize(9.5);
doc.setTextColor(...CIS.textMuted);
doc.text(`單號：${r.requestNo || '—'}`, pw - mx, y, { align: 'right' });
doc.setTextColor(...CIS.textPrimary);
```

- 兩張沖銷單例外，改以表頭資訊列的 `lv()` 呈現**兩個**單號（`沖銷單號` + `關聯預支單號` / `關聯出差單號`），
  因為紙本要能一眼對回母單
- **`requestNo` 為 `null`（草稿）時印 `—`**，見上方「空值欄位的顯示」
- **新增申請類型的 PDF 時，這段是必抄項**：2026-09 發現預支申請（[advance-pdf.service.ts](../Admin/src/app/features/admin/advance-requests/services/advance-pdf.service.ts)）
  是 8 種紙本單裡唯一漏掉的一張 —— 紙本寄回會計室後無法對回系統單號

### 8.8 PDF 中文字型：subset 必須涵蓋 Big5 第一 + 第二字面（**重要**）

PDF 中文走 [pdf-core.service.ts](../Admin/src/app/shared/services/pdf-core.service.ts) 載入的
`assets/fonts/NotoSansTC-{Regular,Bold}.subset.ttf`，由
[Admin/scripts/generate-charset.py](../Admin/scripts/generate-charset.py) 產生字集、
[Admin/scripts/subset-fonts.sh](../Admin/scripts/subset-fonts.sh) 執行子集化（需 `pip install fonttools brotli`）。

**字集必須同時包含 Big5 Level 1（`A440`–`C67E`）與 Level 2（`C940`–`F9D5`）**，共約 13,000 字。

> **歷史教訓（2026-09）**：原字集只收 Level 1（約 5,800 字），而**姓名罕用字多落在 Level 2** ——
> 例如「闓」（U+95D3 / Big5 `F16D`）。字型缺字時 jsPDF **不會印方框、不會報錯，而是整個字消失**，
> 「劉闓毅」印成「劉毅」，從程式與畫面上都看不出異常，只有拿到紙本的人才會發現。
> 擴充後單一字型檔 1.9 MB → 4.6 MB。**jsPDF 嵌入 PDF 時會再自行子集化（只嵌入實際用到的字）**，
> 故 PDF 不會變成 9 MB —— 實測同一張預支申請表（嵌 Regular + Bold 兩套）約 95 KB → 365 KB。
> 代價是首次列印時多下載一次字型（之後走瀏覽器快取），換掉「紙本姓名少一個字」這種拿到紙才會發現的錯。

- **改字集後必須重跑 `bash scripts/subset-fonts.sh`（或 `npm run subset-fonts`）並把 `.subset.ttf` 一起進版控**，
  只改 `generate-charset.py` 不會有任何效果
- 驗證方式：`TTFont(...).getBestCmap()` 內要找得到該字碼，且 `glyf[g].numberOfContours > 0`

#### 8.8.1 字型 URL 必須帶版本戳（cache busting）

字型放在 Angular `assets`，**原樣複製、檔名不帶 content hash**，加上 `PdfCoreService.loadFonts()`
又在 SPA 生命週期內單例快取，所以「換了字集、檔名沒換」時瀏覽器會繼續用舊字型 ——
而缺字的表現是**整個字消失、不報錯**，使用者只會看到「明明修好了，印出來還是少一個字」。

作法：[pdf-core.service.ts](../Admin/src/app/shared/services/pdf-core.service.ts) 的
`FONT_SUBSET_VERSION`（兩個 `.subset.ttf` 的內容短雜湊）以 `?v=` 附在兩個字型 URL 後，
**由 `npm run subset-fonts` 自動改寫該常數**，不靠人記得手動 +1（會忘記的正是這一步）。

```ts
const FONT_SUBSET_VERSION = '7688aa67';   // 由 npm run subset-fonts 自動蓋章，勿手改
fetch(`/assets/fonts/NotoSansTC-Regular.subset.ttf?v=${FONT_SUBSET_VERSION}`)
```

- 改完字集跑一次 `npm run subset-fonts`，**三樣東西一起進版控**：`*.subset.ttf`、`tc-charset.txt`、`pdf-core.service.ts`
- 雜湊沒變＝字型沒變，重跑不會產生雜訊 diff（冪等）
- 這個 pattern 只適用於「內容會變、檔名固定」的 `assets`；經由 bundler 引用的資源 Angular 已自帶 hash

> **歷史教訓（2026-09-18）**：Big5 第二字面的字集修正（`398e9025`）上線後，
> 同一位員工「高蘇貞瑋」的出差請款單仍印成「高蘇貞」，預支單卻正常。
> 兩支 PDF service 的姓名繪製程式碼逐字相同、姓名同樣取自 `Users.Name`，
> 差別只在那次列印載到的是新字型還是快取的舊字型 —— 沒有 cache busting 時，
> 這種 bug 會表現成「同一個人、不同單別、時好時壞」，很容易誤判成後端資料問題。


---

## 8.6 即時試算卡片（Live Estimate Card）

表單欄位變動後由後端即時算出金額 / 天數並回顯的區塊（目前唯一採用：加班申請的「加班費試算」）。**不是** `alert`，也不是獨立 `card` —— 它屬於所在卡片的一部分，用 `border rounded p-4 bg-light-subtle` 內嵌。

**結構（由上而下）**

| 區 | 內容 | 樣式 |
|---|---|---|
| 標題列 | 左「{項目}試算」+ 右狀態（`計算中…` / 唯讀時的 `核准快照` badge） | `flex items-center justify-between mb-3`，標題 `fw-600` |
| 分段明細 | `table table-sm`，一列一段（算式 / 數量 / 金額） | 包 `table-responsive` |
| 結果列 | 金額大字 + 條件 badge + 補充說明 | `flex flex-wrap items-baseline gap-4`，金額 `fs-4 fw-600 text-primary` |
| 警示 | 超出上限 / 前置資料缺漏 → `alert-warning`；業務衝突 → `alert-danger` | `alert ... flex items-center gap-2 py-2`，icon `#alert-triangle` |
| 註腳 | 金額何時、以什麼身分生效 | `form-text mt-2` |

**規則**

1. **一定要顯示算式，不能只給總額** —— 使用者看到單一數字不會相信，看到「2h ×1.34 + 6h ×1.67」才會。分段明細不是裝飾。
2. **請求要節流**：`takeUntilDestroyed + debounceTime(300) + distinctUntilChanged + switchMap + catchError(() => of(null))`，範式比照 [user-form.ts](../Admin/src/app/features/admin/users/pages/user-form/user-form.ts) 的「底薪 → 勞健保級距 lookup」。`distinctUntilChanged` 必須逐欄比對試算輸入，否則無關欄位的每次鍵入都會打一次 API。
3. **失敗靜默**：`catchError` 回 `null` 讓卡片退回「請先填寫…」提示，不要跳 toastr —— 使用者還在填表，這不是錯誤。
4. **唯讀模式顯示快照、不重新試算**：已送出 / 已核准的單顯示後端存的金額並標「核准快照」badge，加註「日後調薪不會回溯變動」。重新試算會讓畫面金額與實發金額不一致。
5. **前置資料缺漏不擋送出**：改以 `alert-warning` 說明（例：「尚未設定底薪，無法試算，請洽人事」），送出鍵維持可用。

### 8.6.1 不能給金額時，給級距（Tier Chips）

規則 1 的「一定要顯示算式」預設**閱讀者是金額的權利人**（申請人看自己的加班費）。當同一份資料要給
**非權利人**看時（簽核詳情頁的審核者是全公司每一位主管），金額本身就是外洩面 ——
金額 ÷ 時數 = 時薪 × 加權倍率 → 反推得出底薪。此時**不是把算式藏起來，而是只留算式、拿掉金額**。

現行唯一案例：[approval-task-review](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-review/)
的加班申請區塊（2026-09 由「`NT$ 4,350` 總額」改為級距 chips）。

```html
@if (d.compensationType === 'pay') {
  <div class="col-12 col-md-4">
    <div class="text-muted small mb-1">計酬級距</div>
    @if (d.hourTiers && d.hourTiers.length > 0) {
      <div class="flex flex-wrap items-center gap-1">
        @for (t of d.hourTiers; track $index) {
          <span class="badge bg-[--bg-base] text-[--text-muted] font-monospace">
            {{ t.hours | number:'1.1-1' }} 小時 × {{ t.multiplier | number:'1.2-2' }}
          </span>
        }
      </div>
      <div class="text-muted text-xs mt-1">計酬 N 小時｜平日/假日加班｜超出上限 X 小時不計酬</div>
    } @else { <span class="text-muted">—</span> }
  </div>
}
```

四個要點：

1. **這不是 §8.6 的試算卡片**，是 §4 標準卡片內的 `row g-3` 欄位格 —— 不要套 `border rounded p-4 bg-light-subtle` 與 `table table-sm`。
2. **chip 用中性色** `bg-[--bg-base] text-[--text-muted] font-monospace`（同卡片專案代碼 chip 的既有寫法），
   **不要用 `bg-primary-subtle`** —— 正上方的「補償方式」badge 已經是它，撞色會分不出主從。
3. **欄寬 `col-12 col-md-4`**：md 以上版面與其他欄一致，手機獨占一列 —— 假日最多 3 段級距，半寬會擠成三行。
4. **數字位數固定**：`number:'1.1-1'`（`2` → `2.0 小時`）、`number:'1.2-2'`（`1.34` / `1.67` / `2.67` 對齊）。
5. **級距必須由後端算**（`OvertimePayCalculator.SplitHourTiers`），前端不得 copy 一份倍率表 —— 見
   [backend-design.md 純函式 static helper](backend-design.md)。

## 9. 狀態提示卡

申請類頁面在送出後或唯讀模式顯示。**使用 `@if/@else if` 鏈式**，不用 `@switch`。

| 狀態 | 背景色 | 文字色 | Icon |
|---|---|---|---|
| pending | `bg-[rgba(13,110,253,0.08)]` | `text-primary` | `#clock` |
| returned | `bg-[rgba(255,193,7,0.08)]` | `text-warning` | `#alert-triangle` |
| approved | `bg-[rgba(37,162,68,0.08)]` | `text-success` | `#check-circle` |
| rejected | `bg-[rgba(220,53,69,0.08)]` | `text-danger` | `#x-circle` |

文案統一：「此申請{狀態描述}，不可再修改。」

範例：

```html
@if (status === 'pending') {
  <div class="card border-0 shadow-sm mb-4 bg-[rgba(13,110,253,0.08)]">
    <div class="card-body flex items-center gap-2 text-primary">
      <svg class="sa-icon" style="stroke: currentColor"><use href="/assets/icons/sprite.svg#clock"></use></svg>
      此申請審核中，不可再修改。
    </div>
  </div>
} @else if (status === 'approved') {
  <!-- ... -->
}
```

### 9.1 列表雙徽章模式（審核狀態 + 業務狀態）

列表頁的「簽核狀態」欄當需要同時呈現**審核進度**與**後續業務進度**時，採雙徽章排版：

- 左：審核狀態徽章（沿用 `APPROVAL_STATUS_CLASSES`）
- 右：業務狀態徽章（透過 component method 計算，只在特定 `approvalStatus` 下出現）

包在 `<div class="flex flex-wrap items-center gap-1">` 中，窄螢幕會自動換行；不顯示第二徽章時版面不變。

**已採用範例：**

| 列表 | 業務狀態 | 觸發條件 |
|---|---|---|
| [advance-list](../Admin/src/app/features/admin/advance-requests/pages/advance-list/advance-list.html) | `已結案` | `isClosed === true` |
| [advance-list](../Admin/src/app/features/admin/advance-requests/pages/advance-list/advance-list.html)（單號欄） | `含追加` | `currentRoundNo > 1`；不在狀態欄，直接跟在單號後（`ms-1`、`font-size:.7rem`） |
| [payment-list](../Admin/src/app/features/admin/payment-requests/pages/payment-list/payment-list.html) | `待撥款` / `已撥款` | `approvalStatus ∈ {pending, approved}`，再依 `paidAt` 是否填入決定 |
| [approval-task-list](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-list/approval-task-list.html) | `待撥款` / `已撥款` | `status ∈ {pending, approved}`，per-type 取 `paymentDetail.paidAt / advanceDetail.paidAt / …`；write_off / travel_write_off 僅超支才顯示；leave / overtime / holiday_travel 永不顯示 |
| [approval-task-list](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-list/approval-task-list.html) | `已結案` | `isClosed(t)`：`advance` 看 `advanceDetail.isClosed`、`travel` 看 `travelDetail.isClosed`（**與 advance-list / travel 詳情同一真相 `AdvanceRequest.IsClosed` / `TravelRequest.IsClosed`、同一 class `bg-elevated text-secondary`**）；`holiday_travel` 共用 TravelRequest 但不走沖銷、永不結案故排除；狀態欄因此可能同時出現三個徽章（審核狀態 + 撥款 + 已結案），排版沿用同一 `flex flex-wrap gap-1` 容器 |

**「結案資訊」卡片＝共用元件 [`<app-closure-info-card>`](../Admin/src/app/shared/components/closure-info-card.ts)**（2026-07 從 4 份重複 HTML 收斂）。欄位順序固定：結案狀態 / 結案時間 / 應退還差額 / 實際退款金額 / 預計退款日 / 退款日（未退款顯示「尚未退款」），`row g-3` + `col-6 col-md-3`，card header icon `#check-circle`。

| input | 用途 |
|---|---|
| `isClosed` / `closedAt` / `refundAmount` / `refundedAmount` / `estimatedRefundDate` / `refundedAt` | 六個資料欄位 |
| `title` | 預設「結案資訊」；兩種沖銷頁傳「預支單結案資訊」/「出差單結案資訊」以標明是**關聯母單**的狀態 |
| `cardClass` | 間距：detail 頁 `mb-6`（預設）、簽核頁 `mt-6` |
| `showRefund` | 沖銷頁傳 `false`：同一組金額 / 日期在沖銷頁已以**「撥款」語彙**呈現（差額撥款分期 + 已核准卡片 + 出差沖銷的預計撥款日 / 撥款日 / 撥款金額），兩種標籤並存會語意混淆，故該頁只留結案狀態 |
| `alwaysShow` | 沖銷頁傳 `true`：未結案時也要看得到「未結案」badge（`bg-warning-subtle text-warning-emphasis`）。其他頁沿用「六欄全空則整卡不渲染」 |

已採用：[advance-detail](../Admin/src/app/features/admin/advance-requests/pages/advance-detail/advance-detail.html)、[travel-detail](../Admin/src/app/features/admin/travel-requests/pages/travel-detail/travel-detail.html)、[write-off-detail](../Admin/src/app/features/admin/write-off-requests/pages/write-off-detail/write-off-detail.html)、[travel-write-off-detail](../Admin/src/app/features/admin/travel-write-off-requests/pages/travel-write-off-detail/travel-write-off-detail.html)、[approval-task-review](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-review/approval-task-review.html)。

簽核頁以 `closureInfo(task)` 供資料，另有兩個 helper 收斂 per-type 差異：`isRelatedClosure(task)`（是否為沖銷類 → 決定 `showRefund` / `alwaysShow`）與 `closureTitle(task)`。取值來源：`advance` / `travel` 為本單自身欄位；`write_off` 取 `advanceIsClosed` / `advanceClosedAt`、`travel_write_off` 取 `travelIsClosed` / `travelClosedAt`（沖銷單本身無結案概念，一律回傳資料讓 `alwaysShow` 決定呈現）。卡片置於申請資訊區與簽核流程時間軸之間，同頁「已核准」卡片**不再重複**列 advance / travel 的預計退款日 / 退款日。advance / travel 詳情頁與簽核頁頁首另掛「已結案（yyyy-MM-dd）」徽章。

業務狀態徽章建議色：

| 語意 | class |
|---|---|
| 進行中 / 待處理 | `bg-warning-subtle text-warning-emphasis` |
| 完成 / 已結束 | `bg-primary-subtle text-primary`（CIS 森林綠，與 success 綠形成深淺差別） |
| 唯讀資料標記（請假 / 分類 / 來源註記） | `bg-primary-subtle text-primary` |
| 異常 / 應處理（缺勤 / 未打卡 / 逾時工時） | `bg-danger-subtle text-danger` |
| 中性附註 | `bg-secondary-subtle text-secondary` |

出缺勤紀錄的徽章一覽（同列可能並存，色系刻意錯開）：

| 徽章 | 欄位 | class | 觸發 |
|---|---|---|---|
| 出差 | 日期 | `bg-info-subtle text-info` | `isBusinessTrip`（打卡時本人勾選） |
| 請假 | 請假 | `bg-primary-subtle text-primary` | `rowKind === 'leave'`（當日只有請假、無打卡） |
| 缺勤 | 請假 | `bg-danger-subtle text-danger` | `rowKind === 'absent'`（工作日無打卡且無請假） |
| 未打卡 | 請假 | `bg-danger-subtle text-danger` | `isMissingClockIn`（有應出勤時段卻無上班時間，例如只請半天卻整天沒打卡） |
| 系統補卡 | 上班 | `bg-warning-subtle text-warning-emphasis` | `isClockInAuto`（登入時系統代打） |
| 未打下班卡（待處理） | 下班 | `bg-danger-subtle text-danger` | `isMissingClockOut && !missingClockOutResolved`（系統補的下班卡 `isClockOutAuto`，或過去日期仍無下班卡；2026-10-07） |
| 未打下班卡（已註記） | 下班 | `bg-success-subtle text-success` | `isMissingClockOut && missingClockOutResolved`（HR 於編輯填了備註＝原因，下班欄下方綠色小字顯示「原因：…」） |
| 加班超時（待處理 / 已處理） | 加班結束 | 待處理 `bg-danger-subtle text-danger`、已認定・不認定 `bg-success-subtle text-success` | 後端 `overtimeExcess` 非 null（2026-11）。持 `reports-attendance:write` 且非本人的列，badge 為 `<button>`、點擊開「加班超時認定」視窗（認定結果 radio ＋ 確認主管 ＋ 原因，時數只顯示不可改）；其餘為純 `<span>`。數字一律讀後端、前端不重算 |
| 超過 9.5 小時 | 下班 | `bg-danger-subtle text-danger` | `isLongWorkday`（純前端 derived） |
| 颱風假 / 颱風假(上午) / 颱風假(下午) | 日期 | 給薪 `bg-warning-subtle text-warning-emphasis`；不給薪 `bg-danger-subtle text-danger` 且文字加「不給薪」 | `disasterSegment`（後端依員工工作地縣市判定；`clock` / `leave` 列也會帶，不只 `disaster` 虛擬列）；文字由 `disasterLabel(r)` 產生，畫面與 Excel 備註共用（2026-10） |

> **`rowKind` 是四種列的唯一判別依據**（`clock` / `leave` / `absent` / `disaster`）：請假、缺勤、颱風假列同樣 `id === null`，
> 不可再用 `id` 分辨（track key 亦因此分成 `a{id}` / `l{userId}_{date}` / `x{userId}_{date}` / `d{userId}_{date}` 四組）。
> `disaster` 虛擬列（本人工作日遇颱風假、無打卡無請假）：上下班留空、不可編輯（`canEditRow` 以 `id` 為空擋掉）、不標「缺勤」；
> 半天停班另一半仍有應出勤時段者照標「未打卡」。**畫面 map（`fetchData`）與 Excel map（`exportExcel`）是兩份獨立程式，新增欄位兩處都要補。**
> 「應出勤時段」（`expectedStart` / `expectedEnd`）刻意**不做成欄位**，改掛在上下班兩格的 tooltip ——
> 該表已 9 欄 + `min-w-[1040px]`，而絕大多數列都是恆定的 08:00–17:00，做成常駐欄是純雜訊。

> **「加班時數」欄（2026-11）**：接在加班結束之後，統表與個人模式皆有（統表因此為 10 欄、`min-w-[1120px]`），Excel 同步多一欄。
> 數字讀後端 `overtimeHours`、前端不重算；tooltip 依 `isOvertimeHoursSettled` 說明是「加班單結算時數」或「打卡起訖時數」。
> 有加班起訖但 `overtimeRequestStatus !== 'approved'` 時，該格下方掛 badge（null 紅「無加班單，不計時數」／pending 黃「加班單簽核中，尚未計入」），
> 編輯 Modal 填了加班起訖時同條件顯示 `alert-warning`（只提示不擋存）；文字由 `overtimeUncountedLabel()` 產生，畫面與 Excel 備註共用。

> **缺勤列的「補登」鈕（2026-12）**：虛擬列沒有 id、不掛編輯鈕，缺勤列改掛「圖示＋補登」文字鈕（`btn-sm btn-ghost-primary`，`canBackfillRow()`），
> 與編輯共用同一個 Modal：標題換成「補登出缺勤紀錄」、隱藏加班欄位、上下班時間與補登原因標 `*` 必填。請假 / 颱風假列不掛。

> **個人出缺勤（2026-11）共用同一個元件**：路由 `account/my-attendance` 以 `data: {selfMode: true}` 進入 `AttendanceReport`，
> 資料改走 `GET /me/attendances`，並以 `@if (!selfMode)` 收掉員工下拉 / 姓名欄 / 操作欄 / 匯出（8 欄、`min-w-[940px]`，空列 colspan 讀 `columnCount`）。
> 刻意不另寫一頁 —— 本頁的欄位 map 漏一欄會靜默顯示錯值，兩份 map 遲早對不起來。新增欄位或徽章時須一併確認個人模式該不該出現；
> 後端在此模式不回 HR 備註，故「未打下班卡」只有單一黃色提示（無紅 / 綠兩態）。入口在頭像下拉（`profile-dropdown.ts`），持 `attendances:read` 才顯示。

> ⚠️ `text-*-emphasis` 在 `tailwind.css` **只定義了 `text-warning-emphasis`**，配其他色時不可照抄 warning 的寫法，
> 一律改用上表既有組合。同一列可能並存多顆徽章時（例：出缺勤紀錄的「系統補卡」黃 + 「請假」綠），
> **必須挑不同色系**，否則兩顆同色徽章難以分辨。

#### 颱風假（天然災害停班）相關 UI 慣例（2026-10）

- **管理頁** `features/admin/disaster-days/`（選單「颱風假管理」、`disaster-days:read`，寫入動作 `disaster-days:write`；「立即抓取公告」鈕只給 Superadmin）：
  清單 inline 編輯時段（select）與給薪（`form-switch`）；**變更過去月份**（日期所屬月份早於本月）的給薪 / 時段 / 取消一律先跳 `<app-confirm-modal tone="warning">`，
  因薪資是即時重算、無月結快照，已發放月份會跟著變；取消確認後若失敗須 `load()` 重載，避免 switch / select 停在樂觀值。
- **待人工判斷**（部分鄉鎮、句型無法辨識的公告）以頁面頂端 `alert-warning` 醒目列出縣市 + 原文，資料來自最近一次抓取紀錄的 `manualItems`。
- **縣市代碼** 一律用共用 [taiwan-counties.ts](../Admin/src/app/shared/utils/taiwan-counties.ts) 的 `TAIWAN_COUNTIES`（與後端 `Constants.TaiwanCounties` 同步），部門 / 使用者表單的縣市下拉都從這裡取。
  使用者表單 `workCounty` 空字串＝清除覆寫（`buildFormData` 會略過 null，故明確送 `''`）。
- **打卡頁** 停班提示卡為 `alert-warning`，只提示、不鎖打卡鈕；請假列表 / 檢視頁的「颱風假退回 N 小時」用 `bg-warning-subtle text-warning-emphasis`。
- **薪資**：`<app-payroll-detail-card>` 於 `disasterUnpaidDays > 0` 時在扣款區顯示「颱風假扣薪（不給薪）N 天」；人事薪資 Excel 總表於「家庭照顧假扣薪」後插 2 欄，`rawNumberCols` 為 11/13/15/22/23/25/27/29/31/35/37。

### 9.2 跨列表一致性原則（**重要**）

**同一筆資料在不同列表頁出現時，審核狀態 + 業務狀態徽章的 label / CSS / status gate 必須完全一致**，否則使用者會看到同一筆東西呈現不同文字或顏色。

**Single Source of Truth 規則：**

1. **審核狀態 mapping**：只在 [payment-request.model.ts](../Admin/src/app/features/admin/payment-requests/models/payment-request.model.ts) 定義 `APPROVAL_STATUS_LABELS` / `APPROVAL_STATUS_CLASSES`。其他 feature model（如 [approval-task.model.ts](../Admin/src/app/features/admin/approval-tasks/models/approval-task.model.ts) 的 `TASK_STATUS_LABELS / TASK_STATUS_CLASSES`）以**直接賦值 re-export** 共用，禁止重複定義。
2. **業務狀態 mapping**（撥款 / 退款 / 結案 etc.）：同上，在來源 feature model 定義 `XXX_STATE_LABELS` / `XXX_STATE_CLASSES`，其他列表 re-export 使用。例如 `PAYMENT_STATE_LABELS` / `PAYMENT_STATE_CLASSES` 來自 payment-request.model。
3. **status gate（顯示時機）**：跨列表顯示同一筆資料的業務狀態徽章時，gate 條件必須一致。例如撥款徽章在 `payment-list` 是 `approvalStatus ∈ {pending, approved}`；簽核作業列表也須同樣 gate（即使 `pending` 在「待審核 tab」也要顯示「待撥款」黃徽章）。
4. **per-type 業務規則例外**：簽核作業列表因彙整多種申請類型，可保留 per-type 業務條件（如 write_off / travel_write_off 需「超支」才顯示徽章、holiday_travel 永不顯示等），但**徽章本身的 label/CSS 仍套用共用 mapping**。
5. **列舉值 → 中文 mapping**（假別、假別分類…）：同樣只在來源 feature model 定義，其他頁 `import` 共用。假別 `LEAVE_TYPE_LABELS`（17 種）的來源是 [leave-request.model.ts](../Admin/src/app/features/admin/leave-requests/models/leave-request.model.ts)；出缺勤紀錄原本自留一份只含 4 種的複本，導致婚假 / 公假 / 產假等直接顯示英文代碼 —— 這正是禁止重複定義的原因。

**Code Review 檢查點：**

- [ ] 新增列表頁顯示審核狀態徽章 → 是否從 `payment-request.model` import `APPROVAL_STATUS_LABELS / CLASSES`？（禁止自行另寫一份）
- [ ] 新增「待撥款 / 已撥款」徽章 → 是否從 `payment-request.model` import `PAYMENT_STATE_LABELS / CLASSES`？
- [ ] 顯示假別中文 → 是否從 `leave-request.model` import `LEAVE_TYPE_LABELS`？（禁止只列常用幾種）
- [ ] 同一筆資料的 status gate 條件是否與既有列表一致？

---

## 10. Icon 系統

### 10.1 SVG Sprite

所有 icon 統一從 `/assets/icons/sprite.svg` 引用。**禁止**直接內嵌 SVG path、引入 Font Awesome / Material Icons / Lucide。

```html
<svg class="sa-icon"><use href="/assets/icons/sprite.svg#NAME"></use></svg>
```

### 10.2 sa-icon 樣式

```css
/* 預設於 tailwind.css */
.sa-icon {
  width: 1em;
  height: 1em;
  stroke-width: 1.75;
  fill: none;
  stroke: currentColor;
}
```

實際渲染色彩跟隨 `currentColor`（即父元素的 `color`）。當父元素未控制顏色（例如 `btn-ghost-danger` 在 hover 才變色），明確 inline `style="stroke:currentColor"` 確保兼容。

### 10.3 常用 Icon 對照表

| 用途 | sprite name |
|---|---|
| 返回 / 上一頁 | `arrow-left` |
| 新增 | `plus` |
| 刪除（明細）| `x` |
| 編輯 | `edit-3` 或 `pencil` |
| 儲存 | `save` |
| 上傳 | `upload` |
| 下載 | `download` |
| 列印 | `printer` |
| 發送 / Email | `mail` |
| 警告 | `alert-triangle` |
| 錯誤 | `x-circle` |
| 成功 | `check-circle` |
| 資訊 | `info` |
| 鐘 / 等待 | `clock` |
| 使用者 | `user` |
| 多人 | `users` |
| 部門 / 公司 | `briefcase` 或 `building` |
| 文件 | `file-text` |
| 信用卡 / ID | `credit-card` |
| 地圖 | `map-pin` |
| 相機 | `camera` |
| 設定 | `settings` |
| 搜尋 | `search` |
| 篩選 | `filter` |

> 加新 icon 前先檢查 sprite.svg 是否已存在；不在則從 [Feather Icons](https://feathericons.com/) 抓 SVG 加入 sprite。

---

## 11. 通知（Toastr）

統一使用 `ngx-toastr`，**不得自製 alert / modal 替代**。

### 11.1 注入

```typescript
private toastr = inject(ToastrService);
```

### 11.2 使用

| 類型 | API | 用途 |
|---|---|---|
| 成功 | `toastr.success(msg)` | 「儲存成功」「已送出」 |
| 錯誤 | `toastr.error(msg)` | 「儲存失敗，請稍後再試」 |
| 警告 | `toastr.warning(msg)` | 「人事資料儲存失敗，基本資料已更新」 |
| 資訊 | `toastr.info(msg)` | 一般提示 |

### 11.3 訊息文案

- 結尾用「。」
- 錯誤訊息應給出**可行動建議**：「請稍後再試」「請聯絡管理員」
- 不要洩漏技術細節（HTTP status / SQL error 等）

---

## 11.5 Quick-Add Modal Pattern（下拉旁即時新增）

當下拉選單（lookup endpoint）對應的主檔資料**可能不齊全**，且使用者在當下表單就會需要新增（例如請款表單選不到廠商）時，採用此 pattern：在下拉旁加「+ 新增 XXX」按鈕，開啟 NgbModal 收集主檔欄位，儲存成功後**自動回填**到下拉。

### 11.5.1 已採用的 Quick-Add

| 父表單 | 主檔 | 元件 |
|---|---|---|
| `payment-form` 廠商請款 | `Vendor` | `vendors/components/vendor-quick-add-modal/` |

### 11.5.2 元件結構

- 獨立 standalone Component（**不與 routed form 共用**），檔名 `<resource>-quick-add-modal.{ts,html}`
- 注入 `NgbActiveModal`，由父元件透過 `NgbModal.open(MyModal, {...})` 開啟
- 表單欄位精簡：只收**最必要**的主檔欄位（其他可選欄位之後到管理頁編輯）
- `@Input() prefillName?: string`（選用）：父元件可把使用者於下拉輸入的字串帶入名稱欄
- `submit()` 成功 → `activeModal.close(<LookupDto>)`，失敗 → 顯示 `errorMsg` 並保留表單
- `cancel()` → `activeModal.dismiss()`

### 11.5.3 父元件接收

```typescript
openQuickAddVendor() {
  const ref = this.modal.open(VendorQuickAddModal, {
    centered: true, backdrop: 'static', keyboard: false, size: 'lg',
  });
  ref.closed.subscribe((newVendor: VendorLookup | undefined) => {
    if (!newVendor) return;
    this.vendors.update(list =>
      [...list, newVendor].sort((a, b) => a.name.localeCompare(b.name, 'zh-Hant'))
    );
    this.form.get('vendorId')!.setValue(newVendor.id);
  });
}
```

### 11.5.4 觸發按鈕樣式

輸入框（廠商為 `NgbTypeahead`，不是 `<select>`）與按鈕並排（`flex gap-2`），寫法照抄 [payment-form](../Admin/src/app/features/admin/payment-requests/pages/payment-form/payment-form.html)：

```html
<div class="flex gap-2">
  <input type="text" class="form-control"
         [ngbTypeahead]="vendorSearch"
         [resultFormatter]="vendorFormatter"
         [inputFormatter]="vendorInputFormatter"
         [editable]="false"
         [(ngModel)]="vendorTypeaheadModel"
         [ngModelOptions]="{standalone: true}"
         (selectItem)="onVendorSelect($event)"
         (input)="onVendorInput($event)"
         (blur)="onVendorBlur()"
         placeholder="輸入廠商名稱或統編搜尋…">
  <button type="button"
          class="btn btn-outline-primary inline-flex items-center gap-1 whitespace-nowrap"
          (click)="openQuickAddVendor()">
    <svg class="sa-icon"><use href="/assets/icons/sprite.svg#plus"></use></svg>
    新增廠商
  </button>
</div>
```

新增成功後除了 `setValue(newVendor.id)`，還要把 `vendorTypeaheadModel = newVendor`，輸入框才會回填名稱。

### 11.5.5 後端權限取捨

Quick-add 的 `POST /<resource>` 端點通常會把 admin CRUD 權限（如 `vendors:write`）強加給請款人。**判斷規則**：

- 若主檔對「資料品質」要求高（如部門 / 角色） → 維持 `:write` 權限門檻、按鈕用 `*appHasPermission` 隱藏
- 若主檔本來就由請款人實務上產生（如廠商） → POST 端點 `null`（任何登入者皆可），**所有列表/編輯 / 刪除仍要權限**

> 詳見 [docs/backend-design.md §13 輕量讀取端點模式](backend-design.md#13-輕量讀取端點模式lightweight-lookup-pattern)。

---

## 11.6 送出成功 Modal（`<app-submit-success-modal>`）

申請送出成功後的「申請成功」提醒視窗，一律開共用元件 [`shared/components/submit-success-modal.ts`](../Admin/src/app/shared/components/submit-success-modal.ts)。
**禁止**再於各頁內嵌 `<ng-template #successModal>`（此彈窗曾在 8 個表單樣板重複貼 8 份，2026-08 收斂）。

### 11.6.1 兩個 Input（擇一）

| Input | 用途 |
|---|---|
| `@Input() formType?: PaperFormApplicationType` | 走「印出紙本寄回會計室」流程的 **7 種財務單**，文案自動帶入單別名稱 |
| `@Input() message?: string` | 不走紙本流程者的自訂訊息（目前僅預審申請「預審申請已送出，等待審核中」） |

> 用 `@Input()` 而非 signal `input()`：`NgbModalRef` 只暴露 `componentInstance`，無法對 `InputSignal` 賦值。同 §11.5 的 `VendorQuickAddModal.prefillName`。

`formType` 的文案為：

> 請於單位主管簽核完畢後，再印出**{單別}**連同紙本單據寄回會計室進行行政財務流程。

**單別名稱單一真相** = [`approvals/models/approval.model.ts`](../Admin/src/app/features/admin/approvals/models/approval.model.ts) 的 `APPLICATION_FORM_NAMES`（請款單 / 預支單 / 出差請款單 / 預支沖銷單 / 出差預支沖銷單 / 出差預支單 / 假日執行活動單）。新增申請類型時，`APPLICATION_TYPE_LABELS` 與 `APPLICATION_FORM_NAMES` 兩張表一起補。

### 11.6.2 呼叫方式（兩種，差在關閉後的動作）

**表單頁**（8 支 `*-form`）：接 `ref.result`，關閉後導回列表 —— 統一收斂成 private `_onSubmitted(target)` helper：

```typescript
private _onSubmitted(target: unknown[]) {
  const ref = this.modal.open(SubmitSuccessModal, { centered: true, backdrop: 'static', keyboard: false });
  ref.componentInstance.formType = 'payment_request';
  ref.result.then(() => this.router.navigate(target))
            .catch(() => this.router.navigate(target));
}
```

**詳情頁**（6 支 `*-detail` 的草稿送出）：**不接** `ref.result`，關閉後留在原頁：

```typescript
this.service.submit(r.id).subscribe(updated => {
  this.request.set(updated);
  const ref = this.modal.open(SubmitSuccessModal, { centered: true, backdrop: 'static', keyboard: false });
  ref.componentInstance.formType = 'payment_request';
});
```

`write-off-detail` / `travel-write-off-detail` 送出前既有的 native `confirm(...)` 保留 —— 那是「送出前的破壞性確認」，與「送出後的成功提醒」語意不同，彈窗插在 confirm 通過後的 `next` 分支。

### 11.6.3 涵蓋範圍

| 申請 | 表單頁 | 詳情頁草稿送出 | `formType` |
|---|---|---|---|
| 請款 | ✓ | ✓ | `payment_request` |
| 預支 | ✓ | —（無 detail 送出鈕） | `advance` |
| 出差請款 | ✓ | ✓ | `travel_payment` |
| 預支沖銷 | ✓ | ✓（confirm 後） | `write_off` |
| 出差預支沖銷 | ✓ | ✓（confirm 後） | `travel_write_off` |
| 出差預支 | ✓ | ✓ | `travel` |
| 假日執行活動 | ✓ | ✓ | `holiday_travel` |
| 預審 | ✓（傳 `message`） | —（刻意不加） | — |

---

## 11.9 作廢操作（2026-12）

不可逆、需附原因的例外操作（目前為簽核詳情頁的「作廢」）一律沿用共用 `ConfirmModal`（`tone='warning'` + `reasonLabel` + `reasonRequired=true`），按鈕放頁首右側、`btn-outline-danger` + `#slash` icon；完成後以頁頂 `alert-warning` 卡呈現結果（作廢人 / 時間 / 原因）。狀態 badge 「已作廢」＝`bg-secondary-subtle text-secondary line-through`，各申請 model 的 `APPROVAL_STATUS_LABELS / CLASSES` 皆已含 `voided`，新增申請類型時須一併加上。

## 12. 檔案上傳規範

### 12.1 標準上傳區塊

```html
<div class="col-12">
  <label class="form-label fw-500">上傳檔案</label>
  @if (filePreview()) {
    <div class="mb-3">
      <img [src]="filePreview()" alt="預覽" class="max-h-48 rounded border">
    </div>
    <button type="button" class="btn btn-sm btn-outline-danger" (click)="onRemoveFile()">刪除檔案</button>
  } @else {
    <input type="file" class="form-control" accept="image/*,.pdf,.heic,.heif"
           (change)="onFileSelected($event)">
    <div class="text-muted small mt-1">支援 JPG / PNG / HEIC / PDF，最大 1 MB</div>
  }
</div>
```

### 12.1b 單張證明上傳卡（金額 + 日期 + 一張圖片／PDF）

預支沖銷「同仁匯回預支餘額」使用；與 §12.5b 的整單批次附件不同（那是多檔清單），此處**只收一個檔**，語意上是某個欄位的佐證：

- `<label class="btn btn-outline-secondary">` 包 upload icon + 隱藏 `<input type="file" accept="image/*,.heic,.heif,application/pdf">`；選檔後經 `ImageCompressionService.compress(raw, {maxSize: 1600})`（HEIC 轉 JPEG、圖檔壓縮、PDF 原檔通過），**轉不了即拒收**並 toastr，不得送原檔。
- 狀態四個 signal：新選的 `File`、其 blob 預覽網址、後端既有 `{name,url}`、`removeXxx` 旗標。已有檔時換成「縮圖（圖片才有）+ 檔名按鈕（開 `file-preview-modal`）+ `btn-ghost-danger` `#x` 移除」。
- multipart：`returnedAmount`（**update 一律帶 key**，`''`＝無）、`returnedAt`、`returnedProofFile`；清除既有檔送 `removeReturnedProof=true`（使用者按移除且沒換新檔、或金額已清空）。
- 驗證：金額 > 0 ⇒ 日期與證明（新檔或既有檔）皆必填，於 `save()` / `submitForApproval()` 前置檢查。

### 12.2 檔案壓縮（必要）

**所有圖檔上傳一律走** [image-compression.service.ts](../Admin/src/app/shared/services/image-compression.service.ts)：

```typescript
private imageCompression = inject(ImageCompressionService);

async onFileSelected(event: Event) {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];
  if (!file) return;

  const compressed = await this.imageCompression.compress(file, {
    maxSize: 1600,    // 證件 / 證明文件用 1600；avatar 用 800
    quality: 0.85,
  });

  if (compressed.size > 1024 * 1024) {
    this.toastr.error('上傳照片勿超過1MB');
    return;
  }

  this.fileSignal.set(compressed);
  // 產生本地預覽
  const reader = new FileReader();
  reader.onload = () => this.previewSignal.set(reader.result as string);
  reader.readAsDataURL(compressed);
}
```

行為：
- PDF（mime/副檔名）→ 直接回原檔不處理
- HEIC / HEIF → 走 [shared/utils/heic.ts](../Admin/src/app/shared/utils/heic.ts) 轉 JPEG（轉不了丟例外，**不得退回原檔**）
- 其餘圖檔 → Canvas 等比縮放至 maxSize × maxSize 內 + 輸出 JPEG quality

### 12.3 大小規範

| 檔案類型 | 上限 | maxSize 建議 |
|---|---|---|
| Avatar（頭像） | 1 MB | 800 |
| 簽名檔 | 1 MB | 800 |
| 證明文件（原住民 / 低收入 / 身心障礙 / 身分證 / 最高學歷） | 1 MB | 1600 |
| 發票 | 1 MB | 1600 |
| 整單批次附件（請款（廠商 / 一般）/ 預支沖銷） | 10 MB（後端安全網） | 1600（圖片自動壓縮，PDF 不壓） |

### 12.3a 整張單的上傳總量（100MB，2026-11）

含檔案的申請表單（請款 / 預支沖銷 / 出差預支沖銷 / 出差請款）一律經 [shared/utils/upload-error.ts](../Admin/src/app/shared/utils/upload-error.ts)：

- **送出前**：`const tooLarge = uploadTooLargeMessage(fd); if (tooLarge) { this.errorMsg.set(tooLarge); return; }` —— 緊接 `_buildFormData()` 之後、`saving.set(true)` 之前；超過上限直接說明並附目前 MB 數，不浪費一次上傳。
- **失敗時**：`this.errorMsg.set(saveErrorMessage(err, '儲存失敗，請稍後再試。'))` 取代 `err.error?.message || '…'`。後端有 `message` 照用；413 → 檔案過大；**status 0（連線被切斷）** → 提示可能是檔案過大或網路不穩、建議拆單。
- 起因：後端超過上限時會直接切斷連線，前端只會顯示通用的「儲存失敗，請稍後再試」，使用者完全不知道原因（2026-11-06，90 筆發票的預支沖銷）。上限數字與後端 `Api/Common/RequestBodyLimits.cs` 同步，見 [backend-design.md §12.2a](backend-design.md)。

### 12.4 file proxy 端點

需 `users:read` 權限的敏感 PII（HR 證明文件）一律走授權代理：

| 端點 | 容器 |
|---|---|
| `/files/indigenous-proofs/{fileName}` | indigenous-proofs |
| `/files/low-income-proofs/{fileName}` | low-income-proofs |
| `/files/disabled-proofs/{fileName}` | disabled-proofs |
| `/files/id-cards/{fileName}` | id-cards |
| `/files/education-proofs/{fileName}` | education-proofs |

只有**頭像**走公開路由：`/files/avatars/{fileName}`（topbar 顯示用，不帶 token）。

**簽名檔 `/files/signatures/{fileName}` 自 2026-10 起需登入**（原為公開）：檔名＝userId 可推導，公開等於任何人只要知道（或猜到）員工 Guid 就能下載全公司的簽名圖。登入即可、免特殊權限（簽核者列印 PDF 要印所有關卡的簽名）。前端兩條取用路徑：

- **`<img>` 顯示**（人員管理表單、個人資訊頁）→ 共用 directive [`AuthImageSrcDirective`](../Admin/src/app/shared/directives/auth-image-src.directive.ts)：`<img [appAuthSrc]="url" alt="...">`（**不要同時綁 `[src]`**）。內部以 HttpClient 取 blob → `createObjectURL`，換網址 / 銷毀時 revoke；`data:` / `blob:`（本機預覽）與非本站 API 網址原樣寫入、**不送 token**（interceptor 對任何 URL 都附 token，不可讓 token 送去第三方網域）。
- **PDF 簽名欄**（8 種紙本單共用）→ 全部經 [`PdfCoreService.loadSignatureImages`](../Admin/src/app/shared/services/pdf-core.service.ts)，該處改以 HttpClient 取 blob（原本是原生 `fetch`，不帶 Authorization，上線後會 401 → 簽名欄整個空白而**不報錯**）。**新增任何 PDF 時一律走這支，不可自行 `fetch` 簽名檔。**

廠商存摺封面（`/files/vendor-passbooks/{fileName}` → `vendor-passbooks` 容器）為**一般檔，需 JWT 但免特殊權限**：透過 `HttpClient` 走 Blob 代理（auth interceptor 自動附 Bearer），與 PII 同樣以 `URL.createObjectURL` 在新分頁開啟。

報價單（`quotes`）與整單批次附件（`request-attachments`）同為**一般檔，需 JWT 但免特殊權限**，但 blob name 含日期子路徑（`yyyy/MM/{guid}{ext}`），代理路由為 `/files/quotes/{*path}` / `/files/request-attachments/{*path}`（多段）。DB 存的是原始私有 blob URL，前端取用前**一律先過** [`resolveFileProxyUrl()`](../Admin/src/app/shared/services/pdf-core.service.ts)（把原始 blob URL 轉成代理路徑），再經 HttpClient（帶 JWT）下載。

> **鐵則：需 JWT 的檔案不可直接放 `<img [src]>` 或 `<iframe [src]>`。** `<img>` / `<a href>` / `<iframe>` 無法帶 Authorization header，會 401 破圖。
> - **公開容器**（僅 avatars）→ 直接 `<img [src]="apiUrl + '/files/...'">`。
> - **需 token 的容器**（signatures、PII、vendor-passbooks、quotes、request-attachments、以及員工自助 `/me/files/...`）→ 一律 `HttpClient` 下載 Blob（interceptor 帶 token）→ `URL.createObjectURL` 設給 `<img>` / `<iframe>` 或 `window.open` 開新分頁。
> 員工「個人資訊」唯讀頁 [my-profile](../Admin/src/app/features/account/pages/my-profile/) 即依此規則：頭像走公開 `/files/`，簽名檔用 `[appAuthSrc]`，身分證 / 學歷 / 三證明走 `/me/files/` blob 下載。
>
> **`FilePreviewModal` 預覽私有檔案**：modal 的 iframe / img 同樣不帶 JWT，故報價單 / 整單附件的「檢視」一律改用共用 [`FilePreviewLoader`](../Admin/src/app/shared/services/file-preview-loader.ts)（`resolveFileProxyUrl` → `HttpClient` 取 blob → `createObjectURL` → 回傳 `PreviewFileData`，關閉時 `revoke`），**不可**把原始 blob URL 直接丟進 modal。**歷史教訓（2026-06）**：預審 PDF 合併上傳檔曾因直接 `fetch()` 私有 blob URL 而 403 / CORS 靜默失敗（檔案沒被合併進去）；詳情頁 / 簽核頁的預覽亦同病，皆改走代理修正。

### 12.5b 整單批次附件（共用元件）

請款（廠商請款 / 一般請款）/ 預支沖銷表單明細下方支援批次上傳照片或文件，使用兩個共用元件：

- [`<app-attachments-upload>`](../Admin/src/app/shared/components/attachments-upload.ts)（可編輯）：`[existing]` 帶入既有附件、`[disabled]` 控制唯讀；內部自管新增 / 既有 / 刪除狀態，圖片以 `ImageCompressionService`（maxSize 1600）壓縮。父表單透過 `viewChild(AttachmentsUpload)` 取得實例，於 `_buildFormData()` 呼叫 `getMeta()`（JSON → `attachments` 欄位）與 `getNewFiles()`（檔案 → `attachmentFiles` 欄位）。請款兩種 type（vendor / general）皆帶附件。
- [`<app-attachments-list>`](../Admin/src/app/shared/components/attachments-list.ts)（唯讀）：`[attachments]` 帶入；用於申請詳情頁與簽核審核頁，逐項顯示檔名 + 檢視。附件存於私有 `request-attachments` 容器，「檢視」透過 [`FilePreviewLoader`](../Admin/src/app/shared/services/file-preview-loader.ts) 走 JWT 代理抓 blob 後再交 `FilePreviewModal`（見 §12.4 鐵則）。

### 12.5c 發票 OCR 上傳（一檔一列）

請款 / 預審申請 / 預支沖銷 / 出差請款 / 出差預支沖銷五個表單的明細，上傳發票 / 票根時走 OCR 自動辨識帶入欄位。共用 [`PaymentRequestService.ocrInvoice`](../Admin/src/app/features/admin/payment-requests/services/payment-request.service.ts)（`POST /invoice-ocr`，後端 Google Gemini；預審申請走 `QuoteOcrHandler` 的 `quoteOcr`）。

`onFilesSelected` 流程（五個表單同一 pattern）：

1. 多選檔案 → 逐檔 `_convertHeicIfNeeded`（iPhone HEIC/HEIF → JPEG）。六支表單的該方法只是薄包裝，一律呼叫 [shared/utils/heic.ts](../Admin/src/app/shared/utils/heic.ts) 的 `convertHeicIfNeeded`，**轉換失敗時 toastr 提示並拒收該檔（回 null 後 filter 掉）**。
   > ⚠ 2026-10 事故（PR-20261001-001）：原本各表單自帶一份只看副檔名、用 heic2any 0.0.4、失敗就 `return file` 的版本 ——
   > 新款 iPhone 的 HEIC 解不開時**靜默存入 HEIC 原檔**，之後預覽一律「無法預覽」。現行規則：
   > ① 判定看副檔名 / MIME / `ftyp` brand 三者（brand 清單同後端 `FileSignatureValidator`）；② heic-to（較新 libheif）為主、heic2any 為備援，皆 **dynamic import**（約 3 MB + 1.3 MB，只有碰到 HEIC 才下載）；
   > ③ 兩者都失敗才丟例外。**預覽 modal（`file-preview-modal.ts`）遇到 `.heic/.heif` 會先抓 bytes 轉 JPEG object URL 再顯示**（明細憑證走 `/files/{container}/{*path}` 代理取 bytes），救的是已存進去的歷史檔，關閉時 revoke。
   > ⚠ modal 內觸發轉檔的 `effect` **必須只相依 `file()`**，清除 / 轉檔一律包在 `untracked()` 裡：清除時會讀 `heicUrl()`，
   > 不包的話轉檔完成寫入 `heicUrl` 就會讓 effect 重跑、把剛轉好的圖清掉再轉 —— 無限循環、畫面永遠停在「轉換中」（2026-10 上線後實際踩到）。
   > 另有 60 秒逾時保險（`HEIC_PREVIEW_TIMEOUT_MS`），逾時改顯示「下載」。
2. 每檔先 push **一列 loading placeholder**（`ocrLoadingIds.add(id)` + `fileMap.set(id, file)` + `URL.createObjectURL` 預覽），即時回饋。
3. `Promise.all` 並行呼叫 `ocrInvoice`，回傳為陣列但**最多 1 筆**（一張圖只辨識一張發票/票根）：
   - 第 1 筆 patch 進 placeholder 那列；**不再展開多列**（2026-10-20 關閉「一張照片放多張發票一起辨識」：準確度低且一檔多列會存多份複本。多張請分開拍或一次多選上傳多個檔，webcam 連拍亦可）。後端 prompt 只辨識最清楚的一張、並以 `Take(1)` 截斷。
   - 陣列為空（沒辨識到）→ placeholder 留空供手動輸入。
4. `docType==='ticket'` 時各表單套用各自規則（`note='票號'`、出差請款另帶 `category='交通費'`）；金額帶入 `unitPrice/totalPrice`（+ 預支沖銷 `cashAmount`）、`quantity='1式'`。
5. `isAnyOcrPending` 控制送出按鈕禁用，存檔組 FormData 的逐列 `fileMap.get(id)` → `append('files')` 迴圈不變。**OCR 呼叫務必加前端逾時**（`.pipe(timeout(45000))`，略大於後端 Gemini 30 秒上限），否則請求卡住時 `ocrLoadingIds` 永不清除、`isAnyOcrPending` 恆為 true，會把「送出 / 儲存」按鈕**永久鎖住**且畫面無提示。同時 OCR 進行中**須在按鈕區顯示「辨識中…請稍候」hint**（避免使用者誤以為按鈕壞掉）。
6. **OCR 結算後（成功或失敗皆同）該列必須立即 `markAllAsTouched()`**（`finally` 區塊，依 `id` 找回該列 `FormGroup`；多列展開時每個新 push 的列也各自呼叫一次）。原因：`invoiceNo`/`itemName` 等必填欄位的紅框顯示條件是 `control.invalid && control.touched`，若 OCR 沒辨識到值導致欄位留白，使用者從未手動點過該欄位就不會顯示 `touched`，欄位不會顯示紅框、按鈕卻已因 `form.invalid` 鎖住——使用者完全看不出原因。五個共用此 OCR pattern 的表單（請款 / 預審申請 / 預支沖銷 / 出差請款 / 出差預支沖銷）皆須套用此規則，不可只修其中一個。
7. **買方抬頭/統編驗證**：OCR 結果含 `buyerName`/`buyerTaxId`/`sellerTaxId`，填值後對 `docType==='invoice'` 的列呼叫共用工具 [`validateInvoiceBuyer(buyerName, buyerTaxId, sellerTaxId)`](../Admin/src/app/shared/utils/invoice-buyer-validator.ts) 比對公司白名單（6 組抬頭＋統編）。**抬頭與統編需皆讀得到才判斷，任一缺漏即跳過不驗**（收銀機 / 二聯式 / 手寫讀不全）。**第三參數 `sellerTaxId` 必傳**：買方統編與賣方統編相同時代表 OCR 抄到「營業人蓋用統一發票專用章」，視同讀不到而不跳警告（手寫發票買受人統編潦草時最常發生）。不符時 `invoiceWarnings.set(rowId, msg)`（`invoiceWarnings = new Map<string,string>()`，key = 列 id），刪列時一併 `delete`。統編檢查碼不合、但與某組白名單**僅差 1 碼且抬頭相容**時視為手寫誤讀該組，同樣不跳警告；**抬頭相容另含「同長度僅差 1 個字」**（統編已完全命中白名單時，長中文公司名差 1 字幾乎必為 OCR 形近字誤讀，如「雅比斯」被讀成「羅比斯」；長度 ≥ 6 才適用）。**警告訊息一律帶出讀到的統編**，使用者才能自行判斷是 OCR 抓錯欄位還是真的開錯抬頭。（2026-12 起只剩「抬頭與統編不符」一種；「統編辨識不完整 / 不在白名單」改由下方買方統編欄位擋件呈現。）**警告僅顯示、不阻擋送出、不持久化**。警告列以 `<span class="inline-flex items-center gap-1">` 包 `sa-icon sa-icon-1x`（alert-triangle）＋訊息，**icon 與文字同一行**。

**買方統編欄位（2026-12；2026-12-08 改為警示不擋件）**：統編本身的對錯由每列的「買方統編」欄位處理，`validateInvoiceBuyer` 只剩「抬頭與統編不符」一種提醒。四支表單的明細 FormGroup 加 `buyerTaxId` / `noBuyerTaxIdReason`（後者僅供舊單唯讀顯示）兩個 control，**不掛驗證器**（原 `invoiceBuyerTaxIdValidator` 與「無統編」勾選已移除）；警示由元件以 `buyerTaxIdError(invoiceNo, buyerTaxId)` **即時**判斷（不等 touched）→ 紅框＋紅字＋「仍可送出」小字，統編正確時以 `companyTitleOf()` 顯示公司抬頭；OCR 填值時以 `resolveOcrBuyerTaxId()` 帶入統編；送出 payload 以 `...buyerTaxIdPayload(ctrl)`（`noBuyerTaxIdReason` 恆 null）。畫面由共用元件 [`<app-invoice-buyer-tax-id [group] [readonly]>`](../Admin/src/app/shared/components/invoice-buyer-tax-id.ts) 渲染在該列下方的子列（第一欄留空、其餘 colspan），是否渲染由 `InvoiceBuyerTaxId.shouldRender(ctrl, readonly)` 判斷（編輯：發票號碼為統一發票格式；唯讀：有值）。子列放在該發票所有從屬列（OCR 警告、金額警告）**之後**，主列掛 `[class.table-row-has-detail]`、子列 `class="table-detail-row"`（`tailwind.css`：主列不畫底線、由子列畫，子列才會視覺上歸屬上方那張發票，而不是被誤認為下一張的一部分）；子列第一格留空、其餘以 colspan 補滿到含刪除鈕那一欄（請款表為 8 欄，既有警告列的 colspan 7 少算一欄）。唯讀詳情頁 / 簽核頁在發票號碼儲存格內接 `<app-invoice-buyer-tax-id-note [submittedAt] [invoiceNo] [taxId] [reason]>`：「統編 XXXXXXXX」灰字、舊單「無統編：原因」，或統一發票缺 / 錯統編時紅字警示（只對草稿或 `BUYER_TAX_ID_SINCE` 2026-12-07 起送簽的單，避免上線前歷史發票整片反紅）。

**警告列附「確認無誤」checkbox**：容錯規則沒接住的誤判（OCR 讀成完全不同的公司名、統編抄到他欄等）由使用者自行放行 —— 元件上另備 `invoiceConfirmed = new Set<string>()`（key 同為列 id），勾選後該列警告由 `text-danger` 轉 `text-muted` 並在訊息前加「已確認無誤：」。**確認狀態與警告一樣純顯示**：不阻擋送出（本來就不擋）、不進 FormControl、不寫 DB、重開草稿不重現。`_checkBuyer()` 開頭須 `invoiceConfirmed.delete(rowId)`（同一列重新 OCR → 舊確認失效）、`removeItem()` 須比照 `invoiceWarnings` 一併 `delete`。四個表單皆須套用，不可只修其中一個。

> 一張照片只辨識一張；畫面中若有多張，只帶入最清楚的那張，其餘須另外拍攝上傳。辨識結果仍需人工核對（欄位皆可手動修改）。

#### 明細列下方警告列 pattern

在 `@for` 的明細 `<tr>` **之後**，插入一條條件式警告列（沿用既有錯誤樣式 `text-danger small` + `alert-triangle` icon），`colspan` 取該表實際欄數（請款 7 / 出差請款 11 / 預支沖銷 12 / 出差預支沖銷 10）；有 readonly 模式者加 `!isReadOnly` 守衛：

```html
</tr>
@if (invoiceWarnings.has(ctrl.get('id')?.value)) {
  <tr>
    <td colspan="<欄數>" class="small py-1 ps-3 border-0"
        [class.text-danger]="!invoiceConfirmed.has(ctrl.get('id')?.value)"
        [class.text-muted]="invoiceConfirmed.has(ctrl.get('id')?.value)">
      <span class="inline-flex items-center gap-3 flex-wrap">
        <span class="inline-flex items-center gap-1">
          <svg class="sa-icon sa-icon-1x" style="stroke:currentColor"><use href="/assets/icons/sprite.svg#alert-triangle"></use></svg>
          @if (invoiceConfirmed.has(ctrl.get('id')?.value)) { <span>已確認無誤：</span> }
          {{ invoiceWarnings.get(ctrl.get('id')?.value) }}
        </span>
        <span class="form-check mb-0">
          <input type="checkbox" class="form-check-input"
                 [id]="'invoiceConfirm-' + ctrl.get('id')?.value"
                 [checked]="invoiceConfirmed.has(ctrl.get('id')?.value)"
                 (change)="toggleInvoiceConfirm(ctrl.get('id')?.value, $event)">
          <label class="form-check-label" [for]="'invoiceConfirm-' + ctrl.get('id')?.value">確認無誤</label>
        </span>
      </span>
    </td>
  </tr>
}
```

> 只有買方警告列附 checkbox（人工放行有意義）；同檔的 `amountWarnings`（總價 ≠ 現金＋支票）維持純紅字列。

### 12.5d 用鏡頭拍攝（webcam，2026-10）

發票上傳區（請款 / 預支沖銷 / 出差請款 / 出差預支沖銷）與整單附件共用元件 `<app-attachments-upload>`（請款 / 預支沖銷 / 預審）的虛線上傳框下方，另有一顆 `btn btn-sm btn-outline-primary`「用鏡頭拍攝」（`camera` icon）。手機瀏覽器點上傳框本來就能選拍照，這顆按鈕主要讓**電腦**可以用 webcam 拍。

- 共用元件 [`webcam-capture-modal.ts`](../Admin/src/app/shared/components/webcam-capture-modal.ts)：呼叫端一律用 `openWebcamCapture(this.modal)`（回傳 `File[]`，取消時回 `[]`、不會 reject），按鈕以 `isWebcamSupported()` 判斷要不要顯示（不支援 `mediaDevices.getUserMedia` 或非 HTTPS 時隱藏）
- **連拍**：每張按「拍照」→ 縮圖列在下方（可逐張移除）→ 按「完成（N 張）」才一次交回；上限 20 張。拍出 `image/jpeg`（品質 0.92，盡量要 1920×1080），檔名 `webcam-yyyyMMdd-HHmmss-N.jpg`
- **拍好的檔案必須走與選檔相同的處理入口**：表單把 `onFilesSelected(event)` 拆成「取出 `File[]`」＋ `processInvoiceFiles(files)`（附件元件為 `processFiles`），選檔與拍照都呼叫後者 —— HEIC 轉檔、placeholder 列、OCR、壓縮全部只有一份
- ⚠ **鏡頭串流在完成 / 取消 / 換鏡頭 / destroy 時一律 `getTracks().forEach(t => t.stop())`**，等權限期間視窗已被關掉的話，拿到 stream 後也要立刻 stop。漏掉的話鏡頭指示燈會一直亮著，視訊會議等其他程式也拿不到鏡頭
- 有多支鏡頭時（外接 webcam、文件攝影機）顯示下拉切換；`enumerateDevices()` 必須在取得權限**之後**呼叫才拿得到鏡頭名稱
- 權限被拒 / 找不到鏡頭 / 鏡頭被占用的訊息顯示在 modal 內的 `alert-warning`，不用 toastr（使用者要看著說明去改設定）
- CSP 不管鏡頭權限；`staticwebapp.config.json` 若日後加上 `Permissions-Policy`，必須放行 `camera=(self)`，否則這顆按鈕會全部變成「沒有鏡頭使用權限」
- 筆電內建鏡頭多為 720p 定焦，辨識率比手機拍的差；拍不清楚時 OCR 失敗、欄位留空讓人手動填（與選檔相同）

### 12.5 外部 API 即時查詢欄位（blur 觸發 pattern）

某些欄位（如統編 → 廠商名稱）可在 blur 時打 API 自動帶入相關欄位，提升輸入速度。標準作法：

```typescript
onTaxIdBlur() {
  const taxIdCtrl = this.form.controls.taxId;
  const taxId     = (taxIdCtrl.value ?? '').trim();
  if (!taxId || taxIdCtrl.invalid) return;     // 格式不符不發 API
  if (this.looking()) return;                  // 防止重複觸發

  this.looking.set(true);
  this.vendorService.lookupByTaxId(taxId).subscribe({
    next: result => {
      this.looking.set(false);
      // 只填空欄位，避免覆寫使用者已輸入內容
      const patch: any = {};
      if (!this.form.controls.name.value)    patch.name    = result.name;
      if (!this.form.controls.address.value) patch.address = result.address;
      Object.keys(patch).length === 0
        ? this.toastr.info('已查到資料，但欄位皆已填寫，未覆寫。')
        : (this.form.patchValue(patch), this.toastr.success('已自動帶入'));
    },
    error: (err: HttpErrorResponse) => {
      this.looking.set(false);
      err.status === 404
        ? this.toastr.info('查無資料，請手動填寫')
        : this.toastr.error('查詢失敗，請稍後再試');
    },
  });
}
```

原則：
- 先驗證格式（pattern validator）通過再打 API，避免無效查詢
- 同一輪查詢進行中以 signal 旗標擋住重複觸發
- **不覆寫**使用者已填寫欄位（patch 前檢查 value）
- 三態 toast：成功 / 查無資料 / 系統錯誤

### 12.6 明細列內的 icon 觸發上傳（per-row）

明細表的檔案欄空間只有 72px，放不下 §12.1 那種全寬上傳區塊，一律改成「`<label class="btn">` 包 icon + 隱藏的 file input」，點 icon 等同點 input：

```html
<!-- 未上傳：只有一顆上傳 icon -->
<label class="btn btn-sm btn-outline-secondary mb-0" style="cursor:pointer">
  <svg class="sa-icon" style="stroke:currentColor"><use href="/assets/icons/sprite.svg#upload"></use></svg>
  <input type="file" class="hidden" accept=".jpg,.jpeg,.png,.heic,.heif,.pdf"
         (change)="onFileSelected($event, i)">
</label>

<!-- 已上傳：預覽 + 移除，icon 降為 sa-icon-1x 才塞得進 72px -->
<div class="flex items-center gap-1">
  <button type="button" class="btn btn-sm btn-ghost-primary p-1" (click)="openPreview(...)" [title]="fileName">
    <svg class="sa-icon sa-icon-1x" style="stroke:currentColor"><use href="/assets/icons/sprite.svg#file-text"></use></svg>
  </button>
  <button type="button" class="btn btn-sm btn-ghost-danger p-1" (click)="removeFile(i)">
    <svg class="sa-icon sa-icon-1x" style="stroke:currentColor"><use href="/assets/icons/sprite.svg#x"></use></svg>
  </button>
</div>
```

> **⚠ 隱藏 file input 一律用 Tailwind 的 `class="hidden"`，禁用 Bootstrap 的 `d-none`。**
> Bootstrap CSS 已於 2026-02 從專案移除（見 §1.2），`tailwind.css` 只手寫重定義了帶斷點的 `.d-sm-none` / `.d-md-none` 等，**無前綴的 `.d-none` 不存在**，寫了等於沒藏 —— 該格會完整渲染原生檔案輸入框（Chrome 約 240px），撐開整張 `table-responsive` 明細表並壓縮其他欄位。2026-08 已修正 [advance-form](../Admin/src/app/features/admin/advance-requests/pages/advance-form/advance-form.html)（全站唯一一處誤用）。同理，任何從 Bootstrap 範例複製來的 class 都要先確認 `tailwind.css` 有沒有對應定義。

檔名不另外顯示文字（欄寬不夠），只掛在 `[title]` 當 tooltip；預覽走 `<app-file-preview-modal>` 而非另開下載連結。

---

## 12.7a 頭像旋轉 90°

員工管理頭像卡（user-form）在「重設位置」旁有 `btn-outline-secondary`「旋轉 90°」鈕（`#rotate-cw` icon）。邏輯為 `rotateAvatar()`：
- 已有待上傳的新檔 → 直接旋轉該 `File`；
- 只有後端既有頭像 → 以 `HttpClient` 對 `/files/avatars/...` 代理網址取 blob（帶 JWT，不可用裸 `fetch`），旋轉後**當成新上傳檔**，存檔時走既有上傳流程；
- 旋轉實作在 `ImageCompressionService.rotate90()`（canvas 順時針 90° → JPEG `File`），完成後 `resetAvatarPosition()`（原拖曳座標在新方向上無意義）。

## 12.7 Excel 匯出（SheetJS 前端產檔）

Excel 一律**在前端產生**：後端只回 JSON（不設 `Content-Disposition`、不引入 ClosedXML / EPPlus），前端 `import * as XLSX from 'xlsx'` 組表後 `XLSX.writeFile(wb, 檔名)`。已採用：出缺勤 / 加班 / 款項統計三張報表 + **人事薪資總表**。

> **報表新增欄位三處同改（2026-10 加班報表「申請類別」為例）**：`OvertimeReportRow` 介面 + `fetchData()` 手動 map（漏 map 會靜默顯示預設值，`requestKind` 為 undefined 時一律顯示「正常申請」）+ `exportExcel()` 的 `wsData`（Excel 文字「正常申請／事後申請」）；空列 `colspan` 同步（`canSeeAmount ? 10 : 9`）。badge：事後申請 `bg-warning-subtle text-warning-emphasis`、正常申請 `bg-secondary-subtle text-secondary`。
>
> **「事後申請」badge（2026-10-19，取代原依日期推導的「補加班」）**：後端 DTO `requestKind`（`normal` / `post_hoc`，落欄位）為單一真相，表單標題單號旁、清單單號欄、簽核詳情單號旁皆掛 `badge bg-warning-subtle text-warning-emphasis`「事後申請」，簽核清單摘要前綴「事後申請・」，出缺勤報表加班開始欄另掛小 badge（`overtimeRequestKind`）。表單頂端「申請類別」二選一；事後申請時日期限昨天～今天，依 `GET /overtime-requests/post-hoc-context` 判資格（不符顯示 alert 並擋送出），起訖預填「應下班～下班卡」可改，結束可勾「隔日」。

### 12.7.1 資料來源二選一

| 情境 | 做法 |
|---|---|
| 列表**有分頁**（reports 三頁） | 匯出時**重打一次 API**取全量。後端須加 `?export=true` 旗標把 `pageSize` 上限放寬到模組常數（見 [backend-design.md §分頁](backend-design.md)），**禁止**只把 `pageSize` 送 9999 —— 後端仍夾到 100，Excel 會被靜默截斷 |
| API 本來就**不分頁**（人事薪資） | **直接讀已載入的 signal**，不再打 API。少一次往返，也不會有「畫面與檔案內容不一致」的時間差 |

### 12.7.2 兩種組表方式

- `XLSX.utils.json_to_sheet(rows)`：只有表頭 + 資料列時用（出缺勤 / 加班）。
- `XLSX.utils.aoa_to_sheet(aoa)`：需要**摘要列 / 合計列**時用（款項統計 / 人事薪資總表）。結構為 `[[摘要], [], [表頭], ...資料列, [合計列]]`。

### 12.7.3 合計列取值

合計列**一律取後端已算好的 Total 欄位**，不在前端重新加總 —— 否則畫面 summary card 與 Excel 會出現兩份真相。後端沒提供合計的欄（天數 / 比率 / 說明文字）留空字串。

### 12.7.4 格式化：只有 `!cols` 與 `cell.z` 有效

```ts
// 欄寬：中文字佔 2 格，不能直接用 header.length
const displayWidth = (t: string) => [...t].reduce((n, ch) => n + (ch.charCodeAt(0) > 0x2e80 ? 2 : 1), 0);
ws['!cols'] = headers.map(h => ({wch: Math.max(displayWidth(h) + 2, 10)}));

// 金額欄千分位；天數 / 比率維持 General
cell.z = '#,##0';
```

- ⚠️ **`cell.s`（字型 / 底色 / 對齊）在社群版 SheetJS 完全無效**，寫了也不會進檔案。[payment-report.ts](../Admin/src/app/features/admin/reports/pages/payment-report/payment-report.ts) 裡那段 `alignment: {wrapText: true}` 是無效程式碼，勿再複製。
- ⚠️ **天數 / 比率欄不要套 `'#,##0.##'`** —— 整數會顯示成「6.」多一個小數點。不指定 `z`（General）即可正確顯示 `6` 與 `1.5`。
- 金額一律寫入 **number 而非字串**，否則使用者無法在 Excel 直接 SUM。

### 12.7.5 按鈕與狀態

```html
<button class="btn btn-outline inline-flex items-center gap-1"
        [disabled]="exporting() || records().length === 0" (click)="exportExcel()">
  <svg class="sa-icon" style="stroke: currentColor"><use href="/assets/icons/sprite.svg#download"></use></svg>
  @if (exporting()) { 匯出中... } @else { 匯出 Excel }
</button>
```

固定 `btn btn-outline` + `download` icon + `exporting` signal 鎖；無資料時 `disabled` 而非隱藏。產檔以 `try / catch / finally` 包住，失敗吐 toastr error，`finally` 一定要解鎖。

---

## 11.7 共用確認對話框（`<app-confirm-modal>`）

[`shared/components/confirm-modal.ts`](../Admin/src/app/shared/components/confirm-modal.ts)。
專案原本**沒有**共用 confirm 元件，20+ 處都用原生 `window.confirm` —— 它無法附加輸入欄位、
樣式也跟系統不一致。四週彈性工時的下班打卡需要「確認 ＋ 視情況附一個必填原因」，
且規格明訂**不另開第二個視窗**，故建立此元件。

```ts
const ref = this.modal.open(ConfirmModal, {centered: true});
const ci = ref.componentInstance as ConfirmModal;
ci.title = '確認下班打卡';
ci.message = '目前出勤 8 小時 30 分';
ci.detail = '今日出勤未達應下班時間（18:00），尚差 30 分鐘。';
ci.reasonLabel = '早退原因';       // 有值才顯示原因欄位
ci.reasonRequired = true;          // false → 顯示「（選填）」
ci.tone = 'warning';               // 標題左側加驚嘆號 icon

try {
  const result: ConfirmModalResult = await ref.result;   // { confirmed, reason }
  // 按「確定」才會走到這裡
} catch {
  // 按「取消」或關閉 → dismiss() 會 reject，什麼都不做
}
```

使用點：下班打卡（早退／逾時原因）、**上班打卡遲到原因**（2026-10-06，`dashboard.ts` 的 `confirmAndClockIn()`，
未遲到時直接打卡不跳視窗，避免一般情況多一步）。

三個約定：
- **取消走 `dismiss()`**（reject），確定走 `close(result)`。呼叫端用 try/catch 區分，
  不要用 `result.confirmed` 判斷取消 —— 取消根本不會 resolve。
- 必填未填時**在 modal 內顯示錯誤、不關閉視窗**；使用者一開始輸入就把錯誤收掉。
- `reasonLabel` 為空字串時整個原因區塊不渲染，此時它就是一個單純的確認框，
  可用來取代既有的 `window.confirm`（逐步汰換，不必一次改完）。

---

### 11.7.1 下班打卡視窗（`<app-clock-out-modal>`）

下班打卡不再使用 `ConfirmModal`，改用 [dashboard/components/clock-out-modal](../Admin/src/app/features/dashboard/components/clock-out-modal/clock-out-modal.ts)（規格不允許跳兩個視窗）：上方沿用出勤時長說明與新制早退／逾時必填原因，下方為**專案工時佔比** FormArray（每列 `<app-project-typeahead>` ＋ 百分比 input ＋ 刪除鈕，「＋新增專案」；首列預設 100、新增列預填剩餘 %、同專案不可重複、合計須 ＝ 100% 否則紅字且鎖住確認鈕）。新舊制皆會跳窗。`initial` 帶入既有佔比即為編輯模式（打卡頁「今日專案工時」的「修改」鈕，無原因欄）。**原因欄的選項模式（2026-11-13）**：呼叫端帶 `reasonOptions`（逾時用，`OVERTIME_REASON_OPTIONS`）時，在 textarea 上方以 `form-check` radio（`flex flex-wrap gap-x-6 gap-y-2`）列出固定選項，textarea placeholder 改為「非以上請改填寫本欄位」，**選項與自填互斥、擇一即可**；結果的 `reason` 為選項文字或自填文字，另帶 `applyOvertime`（選了「加班」）供打卡頁於打卡成功後導向加班事後申請。未帶 `reasonOptions`（早退）維持純文字欄。用法同 ConfirmModal：`componentInstance` 塞欄位、`await ref.result`（取消 reject）。

**強制補填模式**（2026-10-16，系統補下班卡日，由 `dashboard/services/missing-allocation-prompt.service.ts` 於 `MainLayout.ngOnInit` 觸發）：`forced = true` 隱藏 X 與取消鈕，呼叫端須同時 `backdrop: 'static', keyboard: false`；`allocationLabel` 改標日期；`applyToRestCount > 0` 顯示「其餘 N 天套用相同佔比」，結果帶 `applyToRest`。強制視窗的三條守則：
- **一定要留逃生口**：只在「根本填不了」時才可關（`closable()`：專案清單載入完成卻是空的，含載入失敗），否則主檔出問題就把整站鎖死。
- **查詢失敗放行、送出失敗不放行**（比照 `WorkModeService` 的安全側）。
- **`MainLayout.ngOnDestroy` 要 `NgbModal.dismissAll()`**：登出或 token 失效導回登入頁時，無關閉鈕的視窗會殘留在登入頁上。

## 12.8 月曆格狀 UI（FullCalendar）

專案的月曆一律用 **FullCalendar `dayGridMonth`**（`@fullcalendar/angular`，peer 支援 Angular 12–21）。
FullCalendar v6 的 CSS 由 JS 自動注入，**不需要改 `angular.json`**。

**排班月曆一律用共用元件 [`<app-shift-month-calendar>`](../Admin/src/app/shared/components/shift-month-calendar/shift-month-calendar.ts)**
（2026-09-28 由個人排班頁抽出；個人排班 / 改班申請 / 簽核詳情頁三處共用），FullCalendar 細節全收在元件內：

| input / output | 說明 |
|---|---|
| `year` / `month`（required） | 顯示的月份。改值即 `gotoDate()` + `render()` |
| `days` | 每格附加資訊（`readOnly` / `holidayName` / 活動 / `lockReason` / `leaveLabel`）。活動讀 `activities[]`（2026-10-01）：同日多筆全列，每筆「名稱」＋小字「部門｜建立者」（各限一行 …），**參與人員放原生 `title`**；舊回應無 `activities` 時退回 `activityTitle` |
| `dayTypes` | 目前要呈現的日別（父層編輯中的狀態）；未給者取 `days[].dayType` |
| `changedFrom` | 改班異動格：key → 原日別，虛線框 + 「原：xx」 |
| `interactive` | false ＝ 唯讀檢視 |
| `(cellClick)` | `{key, cell}`；要不要切換由父層決定，被鎖的格子用共用的 `lockedCellMessage()` 出提示 |
| `leaveDates` / `(leaveClick)` | （2026-09-29）`leaveDates` 有值且**目前日別仍為上班日**的格子顯示「請假」小鈕（`--accent` 外框膠囊；滑鼠裝置平時 35% 淡化、hover 格子才完整顯示，觸控裝置恆顯示），點了 emit 日期字串、**不會**同時觸發 `cellClick`。哪些日子可請假由父層決定（個人排班頁＝**已儲存**為上班日 ∩ 今天以後 ∩ `leave-requests:write`，有未儲存變更時擋下並提示），父層導向 `/admin/leave-requests/new?date=yyyy-MM-dd` |

⚠ 格內按鈕是 `dayCellContent` 產生的原生 `<button>`：點擊以**元件 host 上的委派 click 監聽**接住（`closest('[data-leave-date]')`），
不能只靠 FullCalendar 的 `dateClick` —— 鍵盤（Enter / 空白鍵）觸發的 click 不走它的 pointer 事件；
`dateClick` 端則須反過來忽略落在按鈕上的點擊，否則按請假會順便把日別切掉。
請假表單接 `?date=` 時，**切換假別清空日期的邏輯要改成回到帶入日期**，否則使用者一選假別日期就不見了。

⚠ **格內 hover 提示一律用原生 `title`，不用 `ngbTooltip`**：格子內容是 `dayCellContent` 回傳的 HTML 字串，
Angular 指令不會被編譯；自刻 CSS popover 又會被 FullCalendar 格子的 overflow 裁掉。多行內容以 `\n` 分隔（瀏覽器會換行），
文字一律經 `escapeHtml`。限制：觸控裝置沒有 hover，看不到 title 內容。

⚠ 傳給 `changedFrom` / `dayTypes` 的物件**必須是穩定參考**（signal / computed / 自行快取）：
模板若每次變更偵測都回新物件，元件的 effect 會反覆重繪。

### 用法：借骨架，不用 event 模型

排班這類「一格一個狀態」的需求**不要塞進 FullCalendar 的 event**。做法是：

| 目的 | 掛鉤 |
|---|---|
| 每格上色 | `dayCellClassNames: (arg) => string[]`（回傳自訂 class，於元件 `.scss` 內定義） |
| 每格文字 | `dayCellContent: (arg) => ({html})` |
| 點擊切換 | `dateClick: (arg) => …`，`arg.dateStr` 已是 `yyyy-MM-dd` |
| 月份切換 | 頁面自備年／月下拉 + `headerToolbar: false`，切換走 `getApi().gotoDate()` |

狀態本身存在元件的 signal（`Record<yyyy-MM-dd, T>`），不存在 FullCalendar 裡。

### 四個踩過的坑

1. **重繪一定要走 `getApi().render()`**。換掉 options 物件（`{...o}`）**沒有用** ——
   `dayCellClassNames` / `dayCellContent` 是同一個函式參考，FullCalendar 比對後認定「沒變更」而不重繪。
   症狀很誤導：狀態、計數、按鈕 disabled 全部正確，**只有格子顏色停在舊值**。
   取 ref 用 `viewChild<FullCalendarComponent>('calendar')`。

2. **首次渲染吃 `initialDate`，之後才用 `gotoDate()`**。`ngOnInit` 的資料載入早於 view 就緒，
   此時 `viewChild()` 還是 `undefined`，只靠 `gotoDate` 會讓月曆停在「今天所在的月」而與資料對不上（整片格子查無日期）。
   ⚠ **同一個坑的變形（2026-09-28 事故）**：舊個人排班頁在載入中以 `@if (loading())` 把 `<full-calendar>` 拆掉，
   載入完才重建 —— 重建出來的新實例吃的是**寫死的預設月份** `initialDate`，而 `gotoDate` 在它就緒前就呼叫過了，
   於是選 12 月卻顯示 10 月的格子、12 月資料一格都對不上（客戶回報「12/25 行憲紀念日沒顯示」）。
   共用元件以 input 組 `initialDate`，且載入中不拆月曆。

3. **`.fc-daygrid-day-top` 不可 `display: none`**。`dayCellContent` 產生的 HTML 就渲染在這個容器裡面，
   藏掉它會讓整片格子只剩底色、日期與狀態文字全不見。要改版面請把它調成 `display: block; width: 100%`，
   並把 `.fc-daygrid-day-number` 的連結樣式拿掉（`color: inherit; text-decoration: none; padding: 0`）。

4. **手機必須橫向捲動，不要壓縮欄寬**。7 欄硬塞進 390px 時，長字串（如國定假日名稱
   「臺灣光復暨金門古寧頭大捷紀念日」）會一字一行，把列高撐到數百 px。
   做法同 §3 的表格方案 B：外層 `overflow-x: auto` ＋ **內層給 `min-width`**（排班頁用 `42rem`）——
   只包 wrapper 是沒有用的。格內長文另以 `-webkit-line-clamp: 2` 截斷，完整內容放 `title`。

### 前後月的對照格（2026-09-29）

個人排班頁把月格首尾的前後月日子也畫出來（`showNonCurrentDates: true`），因為「連續上班 12 天」與「14 天內 2 天例假」
都會跨月計算，同仁需要看得到月界另一側排了什麼。規則：

- 共用元件以 input `adjacentDays` 開關：**非 null 才顯示**，改班申請 / 簽核頁不傳就維持只看當月。
  `showNonCurrentDates` 只在 `ngOnInit` 決定一次，呼叫端要嘛一律給、要嘛一律不給。
- 前後月格子掛 `shift-cell--adjacent`：保留日別底色、整格 `opacity: 0.5`、`cursor: default`；
  日期寫成 `M/D`（避免與當月同號日混淆）；該月尚未定案者標「未排定」（`shift-cell--unknown`）。
  點擊不會 emit —— `meta` 只收當月，`onDateClick` 自然查無。
- 資料**與後端跨月檢核同一份**（`ShiftScheduleConstraintService.LoadAdjacentDaysAsync`），不在前端自行推算。

### 色彩

格子狀態一律引用 [tailwind.css](../Admin/src/tailwind.css) 的 CIS token（`--red` / `--green` / `--bg-elevated` / `--purple`），
不寫死色碼。**疊加性的標記**（如「主管排定的活動日」與日別狀態並存）用**左側色條**而不是換底色，
否則兩個維度會互相蓋掉。圖例與格子必須共用同一組色票。

---

## 12.9 可拖拉浮動視窗（`<app-draggable-window>`，2026-10）

**用途**：簽核人員要「一邊看這張單、一邊對照另一份資料」時使用（目前：預支單點開關聯預審單，對照當初核准的品項 / 金額）。
與 `NgbModal` 的差別：**無背景遮罩、不鎖頁面捲動、可同時開多個**，使用者可把視窗拖到旁邊對照。需要使用者專心完成一個動作的情境（確認 / 填寫）仍用 Modal（§11.7）。

**元件**：[shared/components/draggable-window.ts](../Admin/src/app/shared/components/draggable-window.ts)（不使用 `@angular/cdk`，手寫 pointer events，範本同頭像拖曳 `setPointerCapture`）

| 行為 | 規則 |
|---|---|
| 結構 | `position: fixed`；標題列（品牌綠）為拖拉把手，右上 `✕` 關閉；內容以 `<ng-content>` 投影，本體 `overflow: auto`、`max-height: min(70vh, 640px)` |
| 拖拉 | 標題列 `pointerdown` → `setPointerCapture` → `pointermove` 更新 x/y；夾在 viewport 內（標題列永遠留在畫面中，保證拖得回來）；`✕` 按鈕須 `stopPropagation` 避免觸發拖拉 |
| 置頂 | 點視窗任何位置 `bringToFront()`；模組層級 `registry` 陣列即 z 軸順序，`z-index = 1000 + index`（**刻意低於 ngb modal 1055 / 檔案預覽 1060**，視窗內開附件預覽時預覽疊在最上） |
| 多開 | 起始位置依已開視窗數錯開 24px（每 8 個循環）；父層用 `key` input 辨識「已開啟」，重複點擊只 `bringToFront()` 不重開 |
| 手機（< 640px） | 退化為全寬底部面板（`left:0; right:0; bottom:0`、圓角只留上緣），**不可拖拉**；`window:resize` 時重新判定 |
| 關閉 | 元件只 emit `closed`，由父層用 `@for` / `@if` 移除（元件銷毀時自動從 registry 移除並重排 z） |

**搭配元件**

- [`<app-pre-review-windows>`](../Admin/src/app/shared/components/linked-pre-reviews.ts)：視窗管理器。`open(id)` 以 `fetcher` input（`(id) => Observable<PreReviewRequest>`）取內容後開窗；同一張重複 open 只置頂；取內容失敗不開窗（錯誤訊息由全域 interceptor 提示）。**fetcher 依呼叫端授權路徑而定**：簽核頁 / 詳情頁一律走 `GET /approval-tasks/advance/{advanceId}/pre-reviews/{preReviewId}`（審核者沒有預審權限，授權經母單）；預支表單（申請人本人）可直接用 `PreReviewRequestService.getById`
- [`<app-linked-pre-reviews>`](../Admin/src/app/shared/components/linked-pre-reviews.ts)：預支單關聯預審單 chip 列（`PRV-xxx｜專案代號｜含稅 $N｜第N次`），點 chip 開窗；無關聯時整塊不渲染。用於簽核頁 `@case ('advance')`（基本資訊卡後獨立「關聯預審單」卡）與預支詳情頁（預支資訊卡內）
- [`<app-pre-review-items-readonly>`](../Admin/src/app/shared/components/pre-review-items-readonly.ts)：預審品項唯讀表（含未稅小計 / 稅金 / 含稅總計 + 報價單預覽 icon，內建 `FilePreviewLoader` 與預覽 modal）。**預審詳情頁、簽核頁 `pre_review`、浮動視窗三處共用**，只渲染 table，外層卡片由父層包。⚠ `totalAmount` 為**未稅小計**，含稅一律 `totalAmount + (taxAmount ?? 0)`

**預支表單的關聯預審單選擇**（[advance-form](../Admin/src/app/features/admin/advance-requests/pages/advance-form/)）：基本資訊卡內、專案欄下方獨立一塊「關聯預審單（選填，可複選）」—— 關鍵字篩選（單號 / 專案 / 預審說明，純前端 filter）+ checkbox 清單，每列顯示單號、專案、含稅總額、「已被 ADV-… 引用」小字與「檢視」鈕（開同一個浮動視窗）。**與專案欄互不連動**（可跨專案）。表單一律在 multipart 帶 `preReviewRequestIds`（JSON 數字陣列，可為 `[]`）。追加模式：先前批次已關聯者顯示為勾選且 disabled（標「第N次追加已關聯」），只送「本批次新選」的 id；編輯被退回的追加批次時，該批次自己的關聯可編輯。

**規則**

- 新增浮動視窗內容時，**視窗內不要再放會蓋掉整頁的元件**（Modal 以外）；附件預覽沿用 `<app-file-preview-modal>`
- 視窗內容的資料來源若需權限判斷，**授權一律經母單**（見 [backend-design.md](backend-design.md) 輕量端點 / `RequestViewAccess`），前端不可直接打只允許申請人本人的端點給審核者用

---

## 12.10 預支金額歷程（`<app-advance-settlement-ledger>`，2026-11）

**用途**：預支 / 出差預支「預支金額 → 撥款 → 各次沖銷 → 繳回 / 補撥 → 結案實際金額與差額」一眼看完；金額不同不擋，只把歷程與差額如何處理標清楚。

- 元件：`shared/components/advance-settlement-ledger.ts`，輸入 `[ledger]`（型別 `SettlementLedger`，定義於 `shared/models/settlement-ledger.model.ts`）、`title`、`cardClass`（detail 頁 `mb-6`、簽核頁 `mt-6`）。ledger 為 null（假日執行活動等）整張卡不渲染。
- **數字單一真相是後端 `settlementLedger`（只計已核准、前序依核准時間）**，前端不得自行重算累計或尚未結清。
- 上方三格：預支金額 / 實際金額（未結案顯示已核准沖銷並標「核銷中」，`pendingWriteOffTotal > 0` 另提示「另有 N 元沖銷簽核中」）/ 差額（`outstanding > 0` 同仁應繳回、`< 0` 公司應補撥、`= 0` 已結清；結案事件 note 有值如「差額未處理 N 元」以警示 badge 呈現，不擋結案）。
- 下方時間軸表格（手機橫向捲動，`min-width: 820px`）：日期 / 事項（kind badge）/ 單號 / 金額 / 累計預支 / 累計核銷 / 尚未結清。kind 對照 `SETTLEMENT_KIND_LABELS` / `SETTLEMENT_KIND_CLASSES`。
- 掛載：advance-detail（置於「沖銷與繳回紀錄」之前，該卡不再自算尚未結清）、write-off-overview、write-off-detail、travel-detail、travel-write-off-detail、approval-task-review（advance / write_off / travel / travel_write_off 四型，由 `settlementLedger(task)` 取值）。
- **差額只算現金側（2026-11-23，不與月結互抵）**：`outstanding` 與時間軸「尚未結清」欄＝現金側差額；月結差額讀 `checkDifference`，以灰字一行說明（文案單一真相 `checkDifferenceText()`，在 settlement-ledger.model.ts；未結案且尚有月結未核銷 →「月結尚有 N 元未核銷」），**不用警示色**。結案時 `outstanding ≠ 0` 才掛「結案時差額未處理」badge。
- `<app-write-off-summary>` 新增 `[ledger]`：本單與同預支單所有沖銷皆已核准時，「尚未結清」取 `ledger.outstanding`；有簽核中 / 草稿沖銷時仍以含該筆的試算呈現（審核者要看核准後的結果）。
- PDF：`shared/services/pdf-settlement-ledger.ts` 的 `drawSettlementLedger()`，預支 PDF 與出差預支 PDF 於撥款 / 沖銷段後、簽名欄前呼叫。
- 清單頁（預支、出差預支）：已結案且 `actualAmount` 有值時，金額下方小字「實際 N」。
- 款項統計：新增「實際金額」欄（僅預支 / 出差預支已結案有值）；「全部」類別合計預支類取實際金額、沖銷類（`writeoff` / `travel-writeoff`）不計入並標「已併入預支」，單選沖銷類別合計照常；畫面與 Excel 兩份 map 都要補欄位。
- **`RefundedAmount` 已是死欄位**（無人寫入）：結餘公式、沖銷 PDF、結案資訊卡一律不再使用或顯示。

---

## 13. 路由與 Lazy Loading

所有 feature 在 `app.routes.ts` 用 `loadComponent` / `loadChildren` lazy load：

```typescript
{
  path: 'admin/users',
  canActivate: [authGuard, permissionGuard],
  data: { permission: 'users:read' },
  loadChildren: () => import('./features/admin/users/users.routes').then(m => m.routes),
},
```

### 登入後首頁決策（landing redirect）

**規則：任何「回到主頁」一律指向 `/`，不得硬寫 `/dashboard`。**

`/dashboard`（打卡頁）自 2026-08 起需 `attendances:read`，不再是人人都進得去的頁面。若各處繼續硬指 `/dashboard`，沒有該權限的人會撞上 403 —— 而 403 頁的「回到主頁」按鈕本身也指向 `/dashboard`，形成 **403 → 回主頁 → 又 403** 的無窮迴圈。

改為由 `app.routes.ts` 的根路由當**唯一決策點**，實際落點集中在 [`resolveLandingUrl()`](../Admin/src/app/core/auth/utils/landing.ts)：

```typescript
// app.routes.ts —— Angular 支援 function 形式的 redirectTo，在 injection context 內執行
{
  path: '',
  pathMatch: 'full',
  redirectTo: () => {
    const auth = inject(AuthService);
    return auth.isLoggedIn() ? resolveLandingUrl(auth) : '/auth/login';
  },
},

// core/auth/utils/landing.ts
export function resolveLandingUrl(auth: AuthService): string {
  return auth.hasPermission('attendances:read') ? '/dashboard' : '/account/my-profile';
}
```

已收斂到 `/` 的呼叫點：`no-auth.guard.ts`、`login.ts`（`returnUrl` 的預設值）、`line-bind-callback.ts`、`error-403.ts`、`error-404.ts`、`app-logo.ts`。**新增任何「首頁」連結時比照辦理**；未來若 `/account/my-profile` 也加上權限，只需改 `resolveLandingUrl` 一處。

### 強制改密碼守衛（`passwordChangeGuard`，2026-10）

JWT 帶 `pwd_change_required` claim（`AuthService.mustChangePassword()` signal）時，主版面內只准進 `/account/change-password`，其餘導航一律改導 `/account/change-password?forced=1`。掛在 `MainLayout` 路由的 **`canActivateChild`**（[password-change.guard.ts](../Admin/src/app/core/auth/guards/password-change.guard.ts)）——`canActivate` 只在進入父路由時跑一次，之後版面內子路由互跳不會重驗，所以不能掛在 `canActivate`。判定讀 token claim 而非登入回應的 `must_change_password`：重新整理或手打網址時回應早已不在。後端 `AppRouter` 才是真正的閘門（其餘端點 403），本守衛只負責讓使用者看到「請先改密碼」而非一堆載入失敗；強制期間 `MainLayout` 也不啟動鈴鐺輪詢（只會每分鐘吃一次 403）。改密碼成功後後端撤銷全部 refresh token，前端登出並回登入頁重登。

### 受權限控管的選單項目

側欄項目加 `requiredPermission` 即可（[data.ts](../Admin/src/app/layout/components/data.ts)），區段標題會由 `app-menu.ts` 的 `isTitleVisible()` 在整區皆不可見時自動隱藏，不需另外處理。**選單隱藏只是視覺層**：對應路由必須同時掛 `permissionGuard` + `data.permission`，頁內的寫入按鈕再用 `*appHasPermission` 包一層（三層都要，後端才是最終防線）。

### 依權限隱藏整個表格欄（Column-level Permission）

當「進得了頁面」與「看得到某一欄」是兩個權限時（例：[專案水位表](../Admin/src/app/features/admin/reports/pages/project-water-level/) 的「總專案水位」欄需 `reports-project-water-level:total`；[加班紀錄報表](../Admin/src/app/features/admin/reports/pages/overtime-report/) 的「加班費」欄需 `reports-overtime:amount`），**不要用 `*appHasPermission`**，改在 component 存一個 boolean 當單一真相：

```typescript
readonly canSeeTotal  = inject(AuthService).hasPermission('reports-project-water-level:total');
readonly canSeeAmount = inject(AuthService).hasPermission('reports-overtime:amount');   // 加班報表的對照
```

```html
@if (canSeeTotal) { <th style="min-width: 180px">總專案水位</th> }
...
@if (canSeeTotal) { <td>…</td> }
...
<td [attr.colspan]="canSeeTotal ? 8 : 7" class="text-center text-muted py-4">
```

理由：`<th>` / `<td>` 之外，**空資料列的 `colspan` 也要跟著變**（漏改會跑版）。三處共用同一個欄位比「兩處用指令、第三處另外算」不易走鐘。後端必須同步把該欄回 `null`（見 [backend-design.md 欄位級權限](backend-design.md)）—— 前端隱藏只是視覺層。

**第四處：Excel / PDF 匯出的欄位 map。** 匯出通常另有一份與畫面**完全獨立**的欄位表（`overtime-report.ts` 的 `fetchData()` 給畫面、`exportExcel()` 給 Excel），`@if` 管不到它，**只藏畫面不藏匯出等於沒擋**。作法是條件式 spread 讓該 key 整個不存在：

```typescript
'補償方式': r.compensationType === 'pay' ? '加班費' : '補休',
...(this.canSeeAmount ? {'加班費': r.overtimePayAmount != null ? Number(r.overtimePayAmount) : ''} : {}),
'事由': r.reason ?? '',
```

`XLSX.utils.json_to_sheet` 以第一筆物件的 key 順序決定欄序，spread 不會打亂欄序；但填 `undefined` 或空字串仍會建出一整欄空白，會被讀成「這個月都是 0」。兩份 map 刻意不重構成單一 mapper —— 輸出型別根本不同（一份給畫面、一份給 Excel），硬合併只會生出滿是 `if` 的中間層；改以「`canSeeXxx` 當共用真相 + 兩份 map 互相交叉引用的註解」防漂移。

**先問「是不是權限問題」。** 若該欄**對所有讀者都不該出現**（不是「某些人可以看」），就不要做成 `canSeeXxx` ——
直接從 DTO 移除，並改以既有欄位的衍生值呈現。例：簽核詳情頁的加班費金額對全體審核者一律不給，
改列由 `payableHours` + 日別導出的計酬級距（見 [§8.6.1](#861-不能給金額時給級距tier-chips)）。
判準在 [backend-design.md 欄位級權限規則 9](backend-design.md)。

### 依權限隱藏表單區塊（Section-level Permission）

當被管制的不是表格欄，而是**表單裡的一整段欄位**時（例：[員工管理](../Admin/src/app/features/admin/users/pages/user-form/) 的薪資與勞健保欄、薪資調整歷史，需 `users:salary-read`（2026-10 起獨立於人事薪資的 `payroll:read`）），同樣在 component 存一個 boolean 當單一真相，但另有四件事必須一起處理：

```typescript
/** 受管制的控制項名單；與後端的抹除清單一一對應，新增欄位時兩邊都要改 */
const SALARY_CONTROLS = ['baseSalary', 'mealAllowance', /* … */] as const;

readonly canSeeSalary = this.authService.hasPermission('users:salary-read');
// 編輯自己時另有 ownSalaryLocked（2026-12）：canSeeSalary 且 對象＝本人 且 無 users:salary-self-write → disable SALARY_CONTROLS、
// Tab2 薪資調整歷史以 <fieldset [disabled]> 鎖住並不送 salaryAdjustmentRecords，兩處顯示「不可修改自己的薪資」提示
```

1. **模板用 `@if` 包整段**。`@if` 不產生 DOM 節點，被包住的 `col-*` 直接從 `row g-3` 的 grid flow 消失，排版不受影響 —— 不需要調整 colspan 之類的補償。
2. **FormGroup 不要改成條件式建立**，改在 `ngOnInit` 對名單裡的控制項 `disable({emitEvent: false})`。條件式建立會讓 `patchValue`、各種 getter、submit 解構全都要加 null 判斷，改動面大且易漏；`disable()` 的副作用剛好都是想要的 —— disabled 控制項**不進 `form.value`、也不參與驗證**（否則隱藏欄位上的 `min` / `max` 會擋住存檔）。
3. **送出前明確剔除 payload key**（`for (const k of SALARY_CONTROLS) delete payload[k]`）。安全相關的欄位不倚賴 Angular 的隱含行為。若對應的後端端點是**整批替換**（送 `[]` 等於刪光），更要整個 key 不送而非送空陣列 —— 見 [backend-design.md 欄位級權限規則 6](backend-design.md)。
4. **連帶處理衍生輸出**：由被管制欄位算出的試算值（getter）要加早退 `if (!this.canSeeSalary) return null;`；會查外部端點的訂閱要條件式跳過（否則噴必然 403 的 XHR，且那支端點本身可能是反推原料的側門）；**PDF / Excel 匯出要連同該段的 `addPage()` 一起跳過**，只藏內容會留下一張只有頁首的空白頁。

### 清單狀態保存於網址（List State in URL，2026-09）

**規則：清單頁的頁籤 / 篩選 / 頁碼一律以 URL query params 為單一真相，詳情頁的「返回列表」把它原封不動帶回。**

沒有這層的話，從「已核准」第 3 頁點進一張單、按返回會落在「待審核」第 1 頁，使用者得重新篩選一次。已採用：[簽核作業清單](../Admin/src/app/features/admin/approval-tasks/pages/approval-task-list/)（`tab` / `ds` / `pay` / `type` / `by` / `from` / `to` / `dsign` / `page`，四個要點齊備）；[人事薪資](../Admin/src/app/features/admin/payroll/pages/payroll-list/)（`year` / `month`）只做了還原與連結帶參數，**未做第 3 點的網址同步**，改月份後重整會跳回網址上的舊月份 —— 下次動到該頁時補上。

四個要點：

1. **還原寫在 field initializer，不要寫 ngOnInit**。清單的資料流多半是 `toSignal(combineLatest([toObservable(...)]))` 這種 field，寫在 `ngOnInit` 雖然多半也趕得上第一次發射，但把還原與宣告放在同一行、時序上不必推敲：

   ```typescript
   private qp = this.route.snapshot.queryParamMap;   // 放在所有狀態 signal 之前
   activeTab = signal<ApprovalTab>(this.initialTab());
   page      = signal(this.initialPage());
   ```

2. **一律白名單正規化，非法值退回預設**。網址是使用者可以手改的輸入：頁籤 / 子狀態用允許值陣列比對、日期用 `^\d{4}-\d{2}-\d{2}$`、頁碼用 `Number.isInteger(n) && n > 0`。**受權限控管的篩選要連權限一起判**（例：無 `canSeeDirectorTab()` 者即使網址帶 `tab=director` 也退回待審核，無 `canSeeApplicantFilter()` 者忽略 `by`），否則等於開了一道繞過 UI 隱藏的側門。**受「其他篩選的值」牽動的篩選，還原時要連前置條件一起判，切換前置條件時也要清空**（例：簽核日期 `dsign` 只在 `tab=director` + `ds=approved` 有意義，`setDirectorStatus()` 離開 `approved` 時一併 `set('')`）—— 否則會留下一個「看不見卻仍在生效」的條件，畫面上沒有欄位可清，使用者只會覺得「怎麼查不到單」。

3. **狀態變更要同步回網址，用 `replaceUrl: true`**。少了這步，切完頁籤後重整會跳回舊參數，畫面與網址各說各話：

   ```typescript
   /** 進詳情頁時帶上的清單狀態（單一真相）；只帶非預設值，避免網址被預設參數塞滿 */
   listQueryParams = computed(() => { /* 略：非預設值才放進物件 */ });

   constructor() {
     effect(() => {
       this.router.navigate([], {relativeTo: this.route, queryParams: this.listQueryParams(), replaceUrl: true});
     });
   }
   ```
   `replaceUrl` 讓每次切頁籤不在瀏覽紀錄留下足跡（否則按上一頁要退十幾次才離得開清單）；同 URL 的 navigate 預設被忽略，不會迴圈。

4. **詳情頁只是轉手，不要自己重組參數**：

   ```typescript
   readonly backQueryParams = this.route.snapshot.queryParams;   // 三個返回連結共用
   ```
   ```html
   <a routerLink="/admin/approval-tasks" [queryParams]="backQueryParams" class="btn btn-outline-secondary">返回列表</a>
   ```
   **例外是「送出後導頁」**：審核 / 儲存成功後該筆通常已離開原頁籤，總筆數變少、原頁碼可能超出範圍而顯示空清單，故導頁時保留篩選但**剔除 `page`**。

### Feature 目錄結構

每個 feature 一律三層：

```
features/admin/<feature>/
├── models/        # interface / enum / 常數
├── pages/         # component（含 .ts / .html / .scss optional）
└── services/      # HTTP service / 業務 helper
```

---

## 14. 服務層 / HTTP

### 14.1 Component 禁止直接注入 HttpClient

所有 HTTP 一律封裝於 `features/<feature>/services/<feature>.service.ts`：

```typescript
@Injectable({ providedIn: 'root' })
export class UserService {
  private http = inject(HttpClient);
  private base = `${environment.apiUrl}/users`;

  getAll(): Observable<User[]> {
    return this.http.get<ApiResponse<User[]>>(this.base).pipe(map(r => r.data));
  }
  // ...
}
```

### 14.2 ApiResponse 解包

所有 API 回應格式為 `ApiResponse<T> = { success, message, data }`，由 `core/auth/interceptors/api-response.interceptor.ts` 集中解包；service 直接 return data。

### 14.3 multipart/form-data

帶檔案的 API 一律用 FormData：

```typescript
upsert(userId: string, payload: ProfileRequest, files: { idCardFront?: File | null; ... }) {
  const fd = new FormData();
  fd.append('payload', JSON.stringify(payload));
  if (files.idCardFront) fd.append('idCardFront', files.idCardFront);
  if (files.removeIdCardFront) fd.append('removeIdCardFront', 'true');
  return this.http.put<ApiResponse<ProfileDetail>>(`${this.base}/${userId}/profile`, fd);
}
```

---

## 15. State Management

### 15.1 Signal-only

Component 內部狀態 **一律使用 Signal**：

```typescript
loading = signal(false);
items   = signal<Item[]>([]);
error   = signal<string | null>(null);

readonly itemCount = computed(() => this.items().length);
```

### 15.2 禁止 BehaviorSubject 管 component state

只有跨多 component 的 reactive stream 可使用 RxJS Subject（少見）。

### 15.3 跨 component 狀態

跨 feature 共享狀態（如 AuthService）放在 `core/`，用 Signal + 公開 readonly 訪問：

```typescript
@Injectable({ providedIn: 'root' })
export class AuthService {
  private _user = signal<User | null>(null);
  readonly user = this._user.asReadonly();
  readonly isSuperAdmin = computed(() => this._user()?.isSuperAdmin === true);

  setUser(u: User) { this._user.set(u); }
}
```

### 15.4 背景輪詢 + Toast Pattern（鈴鐺通知）

需要「準即時」更新但不導入 WebSocket / SignalR 時，用 root service 定時輪詢更新 signal（畫面不刷新），並在偵測到變化時跳 toast。範本：`NotificationService`（`features/admin/notifications/services/notification.service.ts`）。

- **輪詢**：`rxjs` `timer(0, INTERVAL_MS).subscribe(...)`，由畫面殼層（`MainLayout`）`ngOnInit` 啟動、`ngOnDestroy` 取消（`startPolling()` / `stopPolling()`）。
- **省請求**：每 tick 先判 `if (document.hidden) return;` 跳過發送；監聽 `visibilitychange`，切回前景立即補抓一次。
- **Toast 去重**：service 內保留比對基準（`private prevXxx` / `safeLocal`，見 §15.5），**首次** refresh 只設基準不跳 toast；toast 邏輯統一寫在 `refresh()` 的 `tap` 內，使輪詢 / 開 dropdown / 自送單後共用同一比對而天然去重。
- 間隔常數抽成 module 級 `const`（如 `POLL_INTERVAL_MS = 60_000`），勿散落魔術數字。
- **需要「已讀」的通知**（2026-09-29 首例：活動日覆蓋班表 `shiftAdjustments`）：件數仍併入同一支 `/me/notification-counts`
  與 `totalCount`，不另開輪詢；已讀狀態存**後端資料表**（`ShiftScheduleAdjustment.AcknowledgedAt`），不用 `safeLocal`
  （換裝置後要一致、且紀錄本身就是業務資料）。落地頁顯示明細提示卡＋「我知道了」按鈕，ack 後呼叫
  `notification.refresh()` 讓鈴鐺立即歸零。

### 15.5 瀏覽器儲存（`safeLocal` / `safeSession`）

**全站禁止直接呼叫 `localStorage` / `sessionStorage`**，一律走 [`core/utils/safe-storage.ts`](../Admin/src/app/core/utils/safe-storage.ts) 的 `safeLocal` / `safeSession`。

```typescript
import {safeLocal} from '@core/utils/safe-storage';

private _token = signal<string | null>(safeLocal.getItem(TOKEN_KEY));
safeLocal.setItem(TOKEN_KEY, accessToken);
safeLocal.removeItem(TOKEN_KEY);
```

**理由**：這兩個 API **不是永遠可用的，而且失敗方式是 throw 而非回傳 `null`**。

| 情境 | 行為 |
|---|---|
| iOS Safari「設定 → Safari →**阻擋所有 Cookie**」 | 連讀取 `window.localStorage` 這個 property 都丟 `SecurityError` |
| 舊版 iOS 無痕視窗 | 配額為 0，`setItem` 一律丟 `QuotaExceededError` |
| 企業 MDM / 家長控制 / 瀏覽器擴充 | 整個關閉網站儲存 |

**2026-09 實際事故**：一位員工用 iPhone Safari 開站看到**整頁純白**。原因是 `AuthService._token` 是 field initializer（`localStorage.getItem(...)`），而首頁決策點 `app.routes.ts` 與 `authGuard` / `noAuthGuard` 三個入口都會 `inject(AuthService)` —— 第一次導航必定踩到 → 服務建構失敗 → router 爆掉。連登入頁都白（`login.ts` 的「記住我」同樣是裸的 field initializer），使用者完全無從自救。

實測當時的 DOM 是 `<app-root><router-outlet></router-outlet><!----></app-root>` —— **子元素存在但高度 0、一個字都沒有**，且 Angular 把錯誤吞進 ErrorHandler，`window.onerror` 完全不會觸發。

`safeStorage` 的行為：

- 讀取失敗 → 回 `null`（呼叫端本來就要處理「沒存過」，不需另外改）
- 寫入失敗 → 靜默略過，改寫進**記憶體 fallback**
- 記憶體 fallback 讓儲存被封鎖的使用者仍能在**單次瀏覽期間**正常登入操作，只是重整後要重新登入 —— 遠優於整站白畫面

**⚠ 兩個地雷**：

1. **不可用 `typeof localStorage === 'undefined'` 判斷可用性** —— `typeof` 會觸發 getter，一樣會爆。必須整段包在 `try` 裡。
2. **探測要含一次寫入**（`setItem` 後立刻 `removeItem`），否則抓不到「讀得到但寫不進去」的零配額情境。

### 15.6 啟動失敗的保底畫面（`index.html`）

`index.html` 底部有一段**不依賴任何框架的 ES5 inline script** —— 它必須能在「連 `main.js` 都 parse 不了」的舊瀏覽器上執行，所以不可改寫成現代語法、不可抽成外部檔案。

職責：Angular 沒能 render 出東西時，顯示可讀的中文說明（含 iOS 阻擋 Cookie 的排查步驟）與「重新載入」按鈕，取代原本的一片純白。

- **`booted()` 判定用 `offsetHeight > 0 || innerText` 非 `firstElementChild`** —— 見 §15.5，router 導航失敗時 `<router-outlet>` 這個子元素照樣存在。
- **逾時檢查是主要路徑**（`BOOT_TIMEOUT_MS = 10000`）：Angular 會吞掉 router 錯誤，`window.onerror` 靠不住；error / unhandledrejection 監聽只是補強（舊瀏覽器 SyntaxError、chunk 404 走這條）。
- **顯示前有 `SHOW_GRACE_MS = 2500` 寬限期並二次確認 `booted()`**，避免早期非致命錯誤（某支 API 失敗、第三方字型被擋）讓正常啟動的畫面跳出「載入失敗」。
- **chunk 載入失敗自動重載一次**（部署當下 index.html 與 chunk 版本錯開），以 `sessionStorage` 旗標確保只重載一次、避免無窮迴圈；旗標讀寫同樣包 `try`。
- 舊瀏覽器的 `SyntaxError` **刻意不列入自動重載條件** —— 重載也不會好，只會拖慢看到訊息的時間。
- **開場先做瀏覽器能力探測，版本太舊直接點名 iOS 版本**（2026-09 追加）：
  `supportsModernJs()`（讀取獨立 inline script 設的旗標 `window.__jabezModernJs`）＋ `supportsModernCss()`（`CSS.supports('color','oklch(0 0 0)')`），
  任一不過就**立即**顯示「您的瀏覽器版本過舊，無法執行本系統。」並把排查步驟整段換成「更新至 iOS 16.4 以上」。
  三個重點：① JS 探測**必須放在另一個獨立的 inline `<script>`**（直接寫 `class T{static{}}`，成功才設旗標），寫在主保底 script 裡會讓它自己在舊瀏覽器 parse 失敗、連保底畫面都出不來；
     **不可用 `new Function` / `eval`**：站台 CSP 的 `script-src` 沒有 `'unsafe-eval'`（2026-10 安全修補），eval 類呼叫一律丟 EvalError，
     會把最新版 Chrome / Safari 誤判成過舊 —— 2026-12 事故：網路稍慢、Angular 超過 2.5 秒寬限期還沒畫出來時，Mac Chrome 158 跳出「瀏覽器版本過舊」；
  ② 不等 `BOOT_TIMEOUT_MS`、也不印「請重新載入」—— 重載一百次都不會好，只會讓使用者反覆重試而不知道要更新系統；
  ③ 探測條件與 build target 綁定，**日後若降 `.browserslistrc` 就必須同步放寬**（見 §15.7），否則會誤擋跑得動的使用者。
- **保底畫面必須印出技術資訊**（`#boot-fallback-diag`：`UA` / `JS`・`CSS` 探測結果 / 第一個例外訊息，只有這三項、不含個資）：
  這個畫面唯一的回報管道是使用者的截圖，第一版只印「請重新載入」，收到截圖仍無法分辨是 storage 被擋、chunk 404 還是語法不支援，白白多繞一輪。

### 15.7 最低支援瀏覽器：Safari / iOS 16.4

**本站最低需求為 Safari / iOS 16.4**，低於此版本**整站開不起來**（不是某功能壞掉）：

- `main.js` 含 **class static initialization block**（`static{...}`，Safari 16.4+）—— **parse 期就 SyntaxError**，整支檔案一行都不會執行
- `styles.css`（Tailwind v4）用到 `@property`（Safari 16.4+）；`oklch()`（15.4）與 `color-mix()`（16.2）則在門檻內
- 執行期 API 最新只用到 `.at()` / `Object.hasOwn` / `findLast`（皆 15.4）與 RegExp `d` flag（15.0），不構成額外限制

專案**未設定 `Admin/.browserslistrc`**，故 Angular 21 採 baseline widely available，上述語法即由此而來。

**2026-09 決議：不降 build target，改為要求使用者更新 iOS。**
背景是一位員工的 iPhone 停在 **iOS 16.2**，正式站對他完全無法使用（先是整頁白，加了保底畫面後變成「請重新載入」的死路）。
當時實測過降版方案：`.browserslistrc` 設 `Safari >= 16` 後 esbuild 會把 `static{...}` 降級、全部 chunk 歸零，
**bundle 大小幾乎不變**（main.js −115 bytes），Tailwind v4 也自帶 `@supports` 後備區塊補 `--tw-*` 預設值。
技術上可行，但選擇不做 —— 有瀏海的機型（iPhone X 以後）都能更新到 16.4 以上，
為個位數未更新裝置長期背一組低版本 target 不划算。**改由 §15.6 的保底畫面明確擋下並引導更新。**

> 日後若因故要降版支援，`.browserslistrc` 與 §15.6 的能力探測條件**必須一起改**，
> 兩者是同一件事的兩端（build 產出什麼 vs 執行前檢查什麼）。
> 再往下降到 Safari 15 則不可行：`color-mix()` 要 16.2、Tailwind v4 的色彩體系建立在 `oklch()` 上，等同要退回 Tailwind v3。

---

---

## 16. 控制流（@if / @for / @switch）

**禁止** `*ngIf` / `*ngFor` / `*ngSwitch`。一律使用 Angular 17+ 內建控制流：

| 結構指令 | 控制流 |
|---|---|
| `*ngIf="cond"` | `@if (cond) { ... }` |
| `*ngIf; else` | `@if (cond) { ... } @else { ... }` |
| `*ngFor="let x of list"` | `@for (x of list; track x.id) { ... } @empty { ... }` |
| `*ngSwitch` | `@switch (value) { @case ('a') { ... } @default { ... } }` |

### track 必填

`@for` **必須**指定 `track`：物件用 `track item.id`，純值用 `track $index`。

#### ⚠ FormArray 的 track：索引綁定的列一律 track 控制項本體

跑 `FormArray.controls` 的 `@for`，能不能用 `track $index` 取決於**列內怎麼綁控制項**：

| 列內綁法 | 可用的 track | 說明 |
|---|---|---|
| `[formGroup]="$any(item)"`（**實例**綁定，§7 明細列表標準） | `track $index` 可 | 每次變更偵測都重新拿到正確的控制項實例 |
| `[formControlName]="$index"` / `[formGroupName]="i"`（**索引**綁定） | **必須** `track ctrl`（或穩定 `rowId`，見加班申請關聯專案） | 見下方原因 |

原因：`FormArray.removeAt()` **不會**觸發 `_onCollectionChange`，`FormGroupDirective` 因此不會重新解析各列的控制項；
而 `FormControlName.ngOnChanges` 只在 `_added === false` 時 `_setUpControl()`，所以 `name`（`$index`）改變也**不會**重新綁。
`track $index` 時 Angular 只會砍掉最後一列並沿用其餘 DOM，被沿用的列仍指向**刪除前**同索引的舊控制項 → 畫面值整批錯位；
若下拉選項還會排除其他列已選值（`availableUsers()` / `availableJobTitles()` / `availableProjects()`），錯位的值會被濾掉而**顯示空白**，
使用者改選也只會寫進已被移除的控制項（靜默遺失）。改 `track ctrl` 後 DOM 節點跟著控制項搬移，索引綁定自然對齊。

實例：簽核流程設定的「例外指定審核」名單與其「限定職稱」（[approval-flow.html](../Admin/src/app/features/admin/approvals/pages/approval-flow/approval-flow.html)）。

---

## 17. 命名規範

| 對象 | 規則 | 範例 |
|---|---|---|
| TypeScript 變數 / 函式 | camelCase | `getUserList`, `isActive` |
| Class 名 | PascalCase | `UserForm`, `EmployeeProfileService` |
| Interface | PascalCase（不加 `I` 前綴） | `User`, `EmployeeProfile` |
| 檔名 | kebab-case | `user-form.ts`, `employee-profile.service.ts` |
| CSS class | kebab-case | `card-header`, `btn-ghost-danger` |
| Sprite icon name | kebab-case | `arrow-left`, `check-circle` |
| 自訂元件 `@Output()` 名稱 | **禁止**與原生 DOM 事件同名（`change`/`click`/`input`/`focus`/`blur`/`submit`…） | `reviewersChange`（不可用 `change`） |

> **為何 `@Output()` 不能同名原生事件**：本專案用 `provideZonelessChangeDetection()`（見 [app.config.ts](../Admin/src/app/app.config.ts)）。曾發生 [`designated-reviewers-picker`](../Admin/src/app/shared/components/designated-reviewers-picker/designated-reviewers-picker.ts) 的 `@Output() change` 與內部原生 `<select>` 的 `change` 事件同名，zoneless 全域事件代理下父層 `(change)="onPickerChange($event)"` 偶發收到原生 `Event` 物件而非元件真正 emit 的資料，造成 `TypeError: xxx.some is not a function`。修正方式：改名為 `reviewersChange`（或依語意加動詞尾綴，如 `selectionChange`、`valueChange`），10 個共用此元件的申請表單 binding 需同步改名。**新元件命名 `@Output()` 時一律避開原生事件名稱**，不可只用單一表單驗證過就視為安全。

### Component 三件組

| 檔案 | 寫法 |
|---|---|
| TypeScript | `<feature>-<form\|list\|detail>.ts`（class `XxxForm` / `XxxList`） |
| Template | `<同名>.html` |
| SCSS（可選） | `<同名>.scss` — 僅當 Tailwind utility 不夠時 |

---

## 18. 連結引用（Markdown）

template / 文件中引用其他檔案時，使用相對路徑 markdown link：

```markdown
- 檔案：[user-form.ts](../Admin/src/app/features/admin/users/pages/user-form/user-form.ts)
- 行號：[user-form.ts:217](../Admin/src/app/features/admin/users/pages/user-form/user-form.ts#L217)
- 行範圍：[user-form.ts:217-253](../Admin/src/app/features/admin/users/pages/user-form/user-form.ts#L217-L253)
- 目錄：[users/](../Admin/src/app/features/admin/users/)
```

**禁止** 使用 backtick `` `code` `` 或 HTML tag 包檔名。

---

## 19. 一致性 Checklist（Code Review 用）

新增頁面 / PR 提交前自我檢查：

### 結構
- [ ] 使用 Standalone Component（`standalone: true`）
- [ ] 三層目錄 `models/` `pages/` `services/`
- [ ] 路由用 `loadComponent` / `loadChildren` lazy load

### 狀態 / 服務
- [ ] Component 用 `signal()` 不用 `BehaviorSubject`
- [ ] 用 `inject()` 注入，不用 constructor injection
- [ ] HTTP 封裝在 service，component 不注入 `HttpClient`
- [ ] **瀏覽器儲存走 `safeLocal` / `safeSession`（§15.5），未直接呼叫 `localStorage` / `sessionStorage`** —— 直接呼叫會在 iOS 阻擋 Cookie 時 throw，若位於 field initializer 更會造成整站白畫面

### 樣式
- [ ] 所有 utility 來自 Tailwind 或 `@layer components`
- [ ] **未引入** Bootstrap、Font Awesome、Material UI 等
- [ ] icon 用 `<svg class="sa-icon">` + sprite，未內嵌路徑
- [ ] 通知用 `ngx-toastr`，未自製 alert / modal

### 排版
- [ ] 容器寬度遵循 §3 表格
- [ ] 卡片用 `card border-0 shadow-sm`，header 含 icon + 標題
- [ ] 卡片之間 `mb-4`，最後一張無 margin
- [ ] 控制流用 `@if` / `@for`，未用 `*ngIf` / `*ngFor`
- [ ] `@for` 都加 `track`
- [ ] 送出成功彈窗用 `<app-submit-success-modal>`（§11.6），未自寫 `<ng-template #successModal>`
- [ ] 報表 / 多條件列表頁的搜尋列遵循 §3「報表 / 列表搜尋列（Toolbar Filter Pattern）」：單列 `flex flex-wrap`、無欄位 label、inline 寬度 select、`btn-primary` 篩選按鈕

### 表單
- [ ] Label 用 `form-label fw-500`，必填加紅星
- [ ] 錯誤訊息僅在 `invalid && touched` 時顯示
- [ ] FormArray 明細的刪除按鈕用 §7.2 標準（`btn-ghost-danger` + `#x`）
- [ ] 頁首 `errorMsg` 錯誤列加 `appScrollIntoView`（§6「錯誤訊息列」），驗證失敗才不會跳訊息在使用者看不到的地方

### 檔案上傳
- [ ] 圖檔走 `imageCompression.compress()` 壓縮
- [ ] Size 上限 1 MB，超過時 toastr.error 提示
- [ ] HR 敏感 PII 走授權 file proxy

### 命名
- [ ] 檔名 kebab-case，class PascalCase
- [ ] interface 不加 `I` 前綴
