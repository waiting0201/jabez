import {Component, computed, inject, OnInit, signal} from '@angular/core';
import {CommonModule} from '@angular/common';
import {FormsModule} from '@angular/forms';
import {HttpClient} from '@angular/common/http';
import {DomSanitizer} from '@angular/platform-browser';
import {ActivatedRoute} from '@angular/router';
import {environment} from '@/environments/environment';
import {AttendanceService} from '@/app/features/dashboard/services/attendance.service';
import {dayToRange, FilterMode, monthToRange, shiftDateString, snapToIsoWeek, todayString} from '@/app/features/admin/reports/utils/date-range';
import {formatLeaveDaySegment, LEAVE_TYPE_LABELS, LeaveType} from '@/app/features/admin/leave-requests/models/leave-request.model';
import {HasPermissionDirective} from '@shared/directives/has-permission.directive';
import {AuthService} from '@/app/core/auth/services/auth.service';
import {ToastrService} from 'ngx-toastr';
import * as XLSX from 'xlsx';

export interface AttendanceRecordRow {
  /** 合併列的穩定 track key：打卡列 'a{id}'、請假虛擬列 'l{...}'、缺勤虛擬列 'x{...}'、颱風假虛擬列 'd{...}' */
  key: string;
  /** AttendanceRecord.Id；null＝虛擬列（DB 無對應紀錄，不可編輯）。種類一律看 rowKind */
  id: number | null;
  userId: string;
  employeeName: string;
  recordDate: string;
  /**
   * 列的種類：clock＝有打卡紀錄／leave＝當日只有請假／absent＝工作日無打卡且無請假。
   * disaster＝颱風假（天然災害停班）當日本人工作日、無打卡無請假的虛擬列。
   * 請假 / 缺勤 / 颱風假列同樣 id === null，不可再用 id 判斷是哪一種。
   */
  rowKind: 'clock' | 'leave' | 'absent' | 'disaster';
  /** 該日適用的颱風假時段（含有打卡的 clock 列與請假列）；沒有為 null */
  disasterSegment: 'full' | 'am' | 'pm' | null;
  /** 該日颱風假是否給薪（disasterSegment 為 null 時亦為 null） */
  disasterIsPaid: boolean | null;
  /** 颱風假 badge 文字（例：颱風假(上午)、颱風假 不給薪）；無颱風假為空字串 */
  disasterLabel: string;
  /** 當日所有假別中文，以「、」串接（Excel 匯出與相容用） */
  leaveType: string;
  /** 逐張假單的當日時段字串，一張一行（例：`事假 09:00–13:00 (4h)`、`年假(特休假) 上午`） */
  leaveLines: string[];
  /** 當日請假時數合計（顯示用字串，無請假為空） */
  leaveHours: string;
  /** 首張假單的完整區間（掛 tooltip 用） */
  leaveTime: string;
  /** 該日只有請假、沒有任何打卡紀錄（rowKind === 'leave'） */
  isLeaveOnly: boolean;
  /** 工作日既沒打卡也沒請假（rowKind === 'absent'） */
  isAbsent: boolean;
  /** 當日有應出勤時段、卻沒有上班時間（缺勤列以外的漏打，例如只請半天卻整天沒打卡） */
  isMissingClockIn: boolean;
  /** 當日應出勤時段的顯示字串（掛 tooltip 用），免出勤時為說明文字 */
  expectedWindow: string;
  clockInTime: string;
  clockOutTime: string;
  /** 上班時間為系統自動補卡（登入時補打漏打的上班卡），非本人打卡 */
  isClockInAuto: boolean;
  /** 下班時間為系統自動補卡（登入時補打漏打的下班卡），非本人打卡 */
  isClockOutAuto: boolean;
  /** 曾被管理者修改過（與「系統補卡」各自獨立，可並存：原本是系統補的、後來被誰改過） */
  isManuallyAdjusted: boolean;
  /** 最後修改者姓名 / 時間（tooltip 用） */
  adjustedBy: string;
  adjustedAt: string;
  /**
   * 本人沒打下班卡：系統補的（isClockOutAuto），或已過當天仍空著（非工作日 / 全日請假，系統不補）。
   * 清單一律標「未打下班卡」：紅字＝待 HR 處理；HR 於編輯填寫備註（原因）後轉綠字，見 missingClockOutResolved
   */
  isMissingClockOut: boolean;
  /** 「未打下班卡」已由 HR 於編輯填寫原因（備註非空）→ 綠字留存 */
  missingClockOutResolved: boolean;
  /** 該日打卡時勾選為出差 */
  isBusinessTrip: boolean;
  /** 出差地（本人打卡時填寫，勾出差必填）；顯示於日期欄「出差」badge 下方供主管判斷 */
  businessTripLocation: string;
  /** 管理者填寫的備註；「未打下班卡」的列視為 HR 填寫的原因，顯示於下班欄下方 */
  remark: string;
  /** 遲到 / 早退（四週彈性工時切換後由後端於打卡時判定，出差當日恆 false） */
  isLate: boolean;
  isEarlyLeave: boolean;
  /** 員工上班打卡時填寫的遲到原因 */
  lateReason: string;
  /** 員工下班打卡時填寫的原因，與其標籤（早退原因 / 逾時原因 / 下班說明） */
  clockOutReason: string;
  clockOutReasonLabel: string;
  /** 下班 − 上班的實際跨度（小時，含午休）；缺任一端為 null */
  workHours: number | null;
  /** 上下班跨度超過 LONG_WORKDAY_HOURS 小時 */
  isLongWorkday: boolean;
  overtimeStartTime: string;
  /** 加班時段由事後申請核准寫入時為 'post_hoc'（下班卡與加班時段可能重疊的原因） */
  overtimeRequestKind: string | null;
  overtimeEndTime: string;
  /**
   * 加班時數（顯示用字串，無加班起訖為空）：已結算的加班單為結算時數，否則為打卡起訖時數。數字一律讀後端、前端不重算
   */
  overtimeHours: string;
  /** overtimeHours 是否為加班單的結算時數（tooltip 用） */
  isOvertimeHoursSettled: boolean;
  /**
   * 當日加班單狀態（後端 overtimeRequestStatus）：approved / pending（簽核中・退回修改中）/ null（沒有加班單）。
   * 加班時數只認已核准的加班單，主管補填的加班起訖不會自動成為加班
   */
  overtimeRequestStatus: string | null;
  /** 有加班起訖但不計時數的提示文字（無則空字串），畫面 badge 與 Excel 備註共用 */
  overtimeUncountedLabel: string;
  /**
   * 加班超時（加班打卡時數 > 申請時數）的認定資訊；未超時為 null。
   * decision 為 null＝待人事處理（紅字）；recognized / rejected＝已處理（綠字）。數字一律讀後端、前端不重算
   */
  overtimeExcess: OvertimeExcess | null;
  /** GPS 經緯度 */
  clockInLatitude: number | null;
  clockInLongitude: number | null;
  clockOutLatitude: number | null;
  clockOutLongitude: number | null;
  overtimeStartLatitude: number | null;
  overtimeStartLongitude: number | null;
  overtimeEndLatitude: number | null;
  overtimeEndLongitude: number | null;
  /** 原始 ISO 日期（供編輯表單組合 DateTime） */
  rawRecordDate: string | null;
  /** 原始 ISO 時間（供編輯表單用） */
  rawClockIn: string | null;
  rawClockOut: string | null;
  rawOvertimeStart: string | null;
  rawOvertimeEnd: string | null;
}

export interface OvertimeExcess {
  approvedHours: number;
  punchedHours: number;
  /** 可認定時數＝min(打卡時數, 當日加班上限)，認定後的結算時數 */
  recognizableHours: number;
  /** 超出申請的時數（可認定 − 申請） */
  extraHours: number;
  decision: 'recognized' | 'rejected' | null;
  recognizedHours: number | null;
  supervisor: string;
  reason: string;
  handledBy: string;
  handledAt: string;
  /** badge 的 tooltip：待處理為說明、已處理為確認主管 / 原因 / 登錄人 */
  tooltip: string;
}

/** 工時跨度提示門檻（小時）：下班 − 上班（含午休）超過此值即於清單標示 */
const LONG_WORKDAY_HOURS = 9.5;

@Component({
  selector: 'app-attendance-report',
  templateUrl: './attendance-report.html',
  imports: [CommonModule, FormsModule, HasPermissionDirective],
})
export class AttendanceReport implements OnInit {
  private http = inject(HttpClient);
  private sanitizer = inject(DomSanitizer);
  private attendanceService = inject(AttendanceService);
  private auth = inject(AuthService);
  private toastr = inject(ToastrService);

  /**
   * 「個人出缺勤」模式（2026-11，路由 `account/my-attendance` 的 `data.selfMode`）：
   * 同一個元件、同一份欄位 map 與 badge 判定，只換資料來源為 `GET /me/attendances`（後端以 JWT 鎖定本人），
   * 並隱藏員工下拉 / 姓名欄 / 操作欄 / 匯出 / 編輯 / 加班超時認定。
   * 刻意不另寫一頁：本頁的欄位 map 漏一欄就會靜默顯示錯值，兩份 map 遲早對不起來。
   * 後端在此模式不回 HR 備註與加班超時認定的確認主管 / 原因 / 登錄人。
   */
  readonly selfMode = inject(ActivatedRoute).snapshot.data['selfMode'] === true;
  private readonly listUrl = `${environment.apiUrl}${this.selfMode ? '/me/attendances' : '/attendances'}`;
  /** 表格欄數（空列 colspan 用）：個人模式少「員工姓名」與「操作」兩欄 */
  readonly columnCount = this.selfMode ? 8 : 10;

  /**
   * 是否可編輯該列：必須有打卡紀錄，且**不是自己的紀錄**（Superadmin 除外）。
   * 後端 `PUT/PATCH /attendances/{id}` 對自己的紀錄回 403，這裡只是不讓人點了才被拒絕（縱深防禦，非唯一防線）。
   */
  canEditRow(row: {id: number | null; userId: string}): boolean {
    return !!row.id && this.canModifyOwner(row.userId);
  }

  /** 是否可補登該列：僅缺勤列（請假 / 颱風假列不開放），對象限制同 canEditRow */
  canBackfillRow(row: AttendanceRecordRow): boolean {
    return row.isAbsent && this.canModifyOwner(row.userId);
  }

  private canModifyOwner(userId: string): boolean {
    if (this.selfMode) return false;
    return this.auth.isSuperAdmin() || userId !== this.auth.currentUser()?.id;
  }

  /** 是否持有出缺勤編輯權限（加班超時認定的 badge 是否可點） */
  readonly canWrite = !this.selfMode && this.auth.hasPermission('reports-attendance:write');

  /** 篩選條件 */
  selectedEmployeeId = signal('');

  /** 時段模式：日 / 週 / 月（預設月）*/
  filterMode = signal<FilterMode>('month');

  /** 日模式：'YYYY-MM-DD' */
  selectedDate = signal('');
  /** 週模式：'YYYY-MM-DD'（任一天，由系統 snap 到該週週一→週日） */
  selectedWeekDate = signal('');
  /** 月模式：年 / 月 */
  selectedYear = signal('');
  selectedMonth = signal('');

  /** 員工清單（供下拉選單） */
  employees = signal<{id: string; code: string; name: string}[]>([]);

  /** 年份選項 */
  years = signal<number[]>([]);

  /** 月份選項（1-12） */
  months = Array.from({length: 12}, (_, i) => i + 1);

  /** 紀錄 */
  records = signal<AttendanceRecordRow[]>([]);
  loading = signal(false);

  /** 分頁 */
  currentPage = signal(1);
  totalCount = signal(0);
  totalPages = signal(1);
  private pageSize = 20;

  /** 桌機版頁碼列表（-1 = 省略號） */
  pageNumbers = computed(() => buildPageNumbers(this.currentPage(), this.totalPages()));

  /** 地圖 Modal */
  mapModal = signal<{label: string; lat: number; lng: number} | null>(null);
  mapIframeUrl = computed(() => {
    const m = this.mapModal();
    if (!m) return null;
    return this.sanitizer.bypassSecurityTrustResourceUrl(
      `https://www.google.com/maps?q=${m.lat},${m.lng}&z=16&output=embed`
    );
  });

  /** 編輯 Modal */
  editingRecord = signal<AttendanceRecordRow | null>(null);
  editForm = signal({clockIn: '', clockOut: '', overtimeStart: '', overtimeEnd: '', remark: ''});
  saving = signal(false);

  ngOnInit() {
    const now = new Date();
    const currentYear = now.getFullYear();
    this.years.set([currentYear - 1, currentYear]);
    this.selectedYear.set(String(currentYear));
    this.selectedMonth.set(String(now.getMonth() + 1));
    // 預先填入日 / 週 預設值，使用者切換模式即可使用
    const today = todayString(now);
    this.selectedDate.set(today);
    this.selectedWeekDate.set(today);
    if (!this.selfMode) this.loadEmployees();
    this.search();
  }

  /** 週模式 snap 結果（含週號 / 起訖日），供 UI 顯示「W18：04/27 ~ 05/03」 */
  weekRange = computed(() => snapToIsoWeek(this.selectedWeekDate()));

  /** 依 filterMode 計算 dateFrom/dateTo（回傳 null 代表使用者尚未選擇日期/週） */
  private computeDateRange(): { dateFrom: string; dateTo: string } | null {
    const mode = this.filterMode();
    if (mode === 'day') {
      return dayToRange(this.selectedDate());
    }
    if (mode === 'week') {
      const r = this.weekRange();
      return r ? { dateFrom: r.dateFrom, dateTo: r.dateTo } : null;
    }
    // month
    const year = Number(this.selectedYear());
    const month = Number(this.selectedMonth());
    if (!year || !month) return null;
    return monthToRange(year, month);
  }

  /** 上 / 下週切換：將 selectedWeekDate 加減 7 天 */
  shiftWeek(days: number) {
    const cur = this.selectedWeekDate();
    if (!cur) return;
    this.selectedWeekDate.set(shiftDateString(cur, days));
  }

  /** 重置為本週 */
  resetToThisWeek() {
    this.selectedWeekDate.set(todayString());
  }

  /** 匯出檔名後綴：依 mode 給友善字串 */
  private exportSuffix(): string {
    const mode = this.filterMode();
    if (mode === 'day') return this.selectedDate() || '全部';
    if (mode === 'week') {
      const r = this.weekRange();
      return r ? `${r.isoYear}-W${String(r.weekNumber).padStart(2, '0')}` : '全部';
    }
    const year = this.selectedYear() || '全部';
    const month = this.selectedMonth() || '全部';
    return `${year}-${String(month).padStart(2, '0')}`;
  }

  loadEmployees() {
    // 套用部門 scope 過濾，避免下拉顯示無資料權限的員工
    this.http.get<any>(`${environment.apiUrl}/users/lookup?scope=department`).subscribe({
      next: (res) => {
        const items = res?.data ?? res?.items ?? res ?? [];
        this.employees.set(
          items.map((u: any) => ({id: u.id, code: u.employeeCode ?? '', name: u.name}))
        );
      },
    });
  }

  search() {
    this.currentPage.set(1);
    this.fetchData();
  }

  goToPage(page: number) {
    // 分頁鈕以 .disabled class 呈現（僅樣式，不會擋 click），故在此夾住邊界
    if (page < 1 || page > this.totalPages() || page === this.currentPage()) return;
    this.currentPage.set(page);
    this.fetchData();
  }

  private fetchData() {
    this.loading.set(true);

    const params: any = {page: this.currentPage(), pageSize: this.pageSize};
    if (this.selectedEmployeeId()) params.employeeId = this.selectedEmployeeId();
    const range = this.computeDateRange();
    if (range) {
      params.dateFrom = range.dateFrom;
      params.dateTo = range.dateTo;
    }

    this.http.get<any>(this.listUrl, {params}).subscribe({
      next: (res) => {
        const data = res?.data ?? res ?? {};
        const items = data?.items ?? [];
        this.totalCount.set(data?.totalCount ?? 0);
        this.totalPages.set(data?.totalPages ?? 1);

        this.records.set(
          items.map((r: any) => ({
            key: this.rowKey(r),
            id: r.id ?? null,
            userId: r.userId,
            rowKind: r.rowKind ?? (r.id == null ? 'leave' : 'clock'),
            disasterSegment: r.disasterSegment ?? null,
            disasterIsPaid: r.disasterIsPaid ?? null,
            disasterLabel: this.disasterLabel(r),
            isLeaveOnly: (r.rowKind ?? (r.id == null ? 'leave' : 'clock')) === 'leave',
            isAbsent: r.rowKind === 'absent',
            isMissingClockIn: !r.clockInTime && !!r.expectedStart && r.rowKind !== 'absent',
            expectedWindow: this.formatExpectedWindow(r),
            employeeName: r.userName ?? '—',
            recordDate: r.recordDate ? new Date(r.recordDate).toLocaleDateString('zh-TW') : '',
            leaveType: this.formatLeaveTypes(r),
            leaveLines: this.formatLeaveLines(r),
            leaveHours: r.leaveHours != null ? String(Math.round(Number(r.leaveHours) * 10) / 10) : '',
            leaveTime: r.leaveStartDate && r.leaveEndDate
              ? `${new Date(r.leaveStartDate).toLocaleDateString('zh-TW')} ~ ${new Date(r.leaveEndDate).toLocaleDateString('zh-TW')}`
              : '',
            clockInTime: r.clockInTime ? new Date(r.clockInTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'}) : '',
            clockOutTime: r.clockOutTime ? new Date(r.clockOutTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'}) : '',
            isClockInAuto: !!r.isClockInAuto,
            isClockOutAuto: !!r.isClockOutAuto,
            isManuallyAdjusted: !!r.isManuallyAdjusted,
            adjustedBy: r.adjustedByName ?? '',
            adjustedAt: r.adjustedAt ? new Date(r.adjustedAt).toLocaleString('zh-TW', {hour12: false}) : '',
            isMissingClockOut: this.isMissingClockOut(r),
            missingClockOutResolved: !!(r.remark ?? '').trim(),
            isBusinessTrip: !!r.isBusinessTrip,
            businessTripLocation: r.businessTripLocation ?? '',
            remark: r.remark ?? '',
            isLate: !!r.isLate,
            isEarlyLeave: !!r.isEarlyLeave,
            lateReason: r.lateReason ?? '',
            clockOutReason: r.clockOutReason ?? '',
            clockOutReasonLabel: this.clockOutReasonLabel(r),
            workHours: this.computeWorkHours(r.clockInTime, r.clockOutTime),
            isLongWorkday: this.isLongWorkday(r.clockInTime, r.clockOutTime),
            overtimeRequestKind: r.overtimeRequestKind ?? null,
            overtimeExcess: this.mapOvertimeExcess(r),
            overtimeHours: r.overtimeHours != null ? String(Number(r.overtimeHours)) : '',
            isOvertimeHoursSettled: !!r.isOvertimeHoursSettled,
            overtimeRequestStatus: r.overtimeRequestStatus ?? null,
            overtimeUncountedLabel: this.overtimeUncountedLabel(r),
            overtimeStartTime: r.overtimeStartTime ? new Date(r.overtimeStartTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'}) : '',
            overtimeEndTime: r.overtimeEndTime ? new Date(r.overtimeEndTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'}) : '',
            clockInLatitude: r.clockInLatitude ?? null,
            clockInLongitude: r.clockInLongitude ?? null,
            clockOutLatitude: r.clockOutLatitude ?? null,
            clockOutLongitude: r.clockOutLongitude ?? null,
            overtimeStartLatitude: r.overtimeStartLatitude ?? null,
            overtimeStartLongitude: r.overtimeStartLongitude ?? null,
            overtimeEndLatitude: r.overtimeEndLatitude ?? null,
            overtimeEndLongitude: r.overtimeEndLongitude ?? null,
            rawRecordDate: r.recordDate ?? null,
            rawClockIn: r.clockInTime ?? null,
            rawClockOut: r.clockOutTime ?? null,
            rawOvertimeStart: r.overtimeStartTime ?? null,
            rawOvertimeEnd: r.overtimeEndTime ?? null,
          }))
        );
        this.loading.set(false);
      },
      error: () => {
        this.records.set([]);
        this.totalCount.set(0);
        this.totalPages.set(1);
        this.loading.set(false);
      },
    });
  }

  /**
   * 下班 − 上班的實際跨度（小時，含午休），未捨入。
   * 缺任一端或跨度非正值時回 null（例如只打上班卡、或人工改到下班早於上班）。
   */
  private rawWorkHours(rawIn: string | null, rawOut: string | null): number | null {
    if (!rawIn || !rawOut) return null;
    const diff = new Date(rawOut).getTime() - new Date(rawIn).getTime();
    if (!(diff > 0)) return null;
    return diff / 3600000;
  }

  /** 顯示用工時（四捨五入至小數一位）。刻意與 isLongWorkday 分離：捨入後比較會讓 9:31 被捨成 9.5 而漏標 */
  /**
   * 下班打卡原因的標籤：早退 → 早退原因；出差當日（早退／逾時皆不判定、原因非必填）→ 下班說明；其餘 → 逾時原因。
   * 後端只存一欄 ClockOutReason，未另存「逾時」旗標，故以 isEarlyLeave / isBusinessTrip 推回當時的情境。
   */
  /**
   * 本人沒打下班卡：系統於登入時補上的，或已過當天仍空著（非工作日 / 全日請假時系統不補）。
   * 畫面 badge 與 Excel 備註共用此判定。
   */
  private isMissingClockOut(r: any): boolean {
    if (r.rowKind === 'absent' || r.rowKind === 'leave' || r.rowKind === 'disaster') return false;
    if (r.isClockOutAuto) return true;
    return !!r.clockInTime && !r.clockOutTime
      && !!r.recordDate && new Date(r.recordDate) < new Date(new Date().toDateString());
  }

  private clockOutReasonLabel(r: any): string {
    if (r.isEarlyLeave) return '早退原因';
    if (r.isBusinessTrip) return '下班說明';
    return '逾時原因';
  }

  private computeWorkHours(rawIn: string | null, rawOut: string | null): number | null {
    const h = this.rawWorkHours(rawIn, rawOut);
    return h == null ? null : Math.round(h * 10) / 10;
  }

  /** 工時跨度是否超過門檻（清單 badge 與 Excel 匯出共用，避免門檻值散落兩處）。以未捨入值比較 */
  private isLongWorkday(rawIn: string | null, rawOut: string | null): boolean {
    const h = this.rawWorkHours(rawIn, rawOut);
    return h != null && h > LONG_WORKDAY_HOURS;
  }

  /** 清單 / tooltip 顯示用的門檻值 */
  readonly longWorkdayHours = LONG_WORKDAY_HOURS;

  /**
   * 當日所有假別中文，以「、」串接（同日可能上午事假 + 下午特休）。
   * 舊版回應沒有 leaves 陣列時退回單一 leaveType 相容欄位。
   */
  private formatLeaveTypes(r: any): string {
    if (r.leaves?.length) {
      return r.leaves
        .map((l: any) => LEAVE_TYPE_LABELS[l.leaveType as LeaveType] ?? l.leaveType)
        .join('、');
    }
    return r.leaveType ? LEAVE_TYPE_LABELS[r.leaveType as LeaveType] ?? r.leaveType : '';
  }

  /**
   * 逐張假單的當日時段字串（一張一行）。
   * 舊版回應的 leaves 沒有 daySegment 時退回只顯示假別名稱。
   */
  private formatLeaveLines(r: any): string[] {
    if (!r.leaves?.length) {
      const name = this.formatLeaveTypes(r);
      return name ? [name] : [];
    }
    return r.leaves.map((l: any) =>
      l.daySegment
        ? formatLeaveDaySegment(l.leaveType, l.daySegment, l.dayStart, l.dayEnd, Number(l.hours ?? 0))
        : LEAVE_TYPE_LABELS[l.leaveType as LeaveType] ?? l.leaveType);
  }

  /** 當日應出勤時段（扣掉請假後）。後端未回傳時為空字串，tooltip 自然不顯示 */
  private formatExpectedWindow(r: any): string {
    if (r.expectedStart && r.expectedEnd) {
      return `應出勤 ${this.isoTime(r.expectedStart)}–${this.isoTime(r.expectedEnd)}`;
    }
    // 有請假但沒有應出勤時段＝整天被請假蓋滿
    return r.leaveHours != null ? '當日全日請假，免出勤' : '';
  }

  /** 從 ISO 字串取 HH:mm（字串切割，避免 UTC 位移把時間挪掉一小時） */
  private isoTime(iso: string): string {
    return (String(iso ?? '').split('T')[1] ?? '').substring(0, 5);
  }

  /**
   * 颱風假 badge 文字：全天「颱風假」、半天「颱風假(上午)／(下午)」，不給薪者加「不給薪」。
   * 畫面 badge 與 Excel 備註共用。
   */
  private disasterLabel(r: any): string {
    const seg = r.disasterSegment as 'full' | 'am' | 'pm' | null | undefined;
    if (!seg) return '';
    const base = seg === 'am' ? '颱風假(上午)' : seg === 'pm' ? '颱風假(下午)' : '颱風假';
    return r.disasterIsPaid === false ? `${base} 不給薪` : base;
  }

  /** 各種列各自的穩定 track key（請假 / 缺勤 / 颱風假列同樣 id === null，不可共用同一組 key） */
  private rowKey(r: any): string {
    const date = String(r.recordDate ?? '').substring(0, 10);
    if (r.rowKind === 'absent') return `x${r.userId}_${date}`;
    if (r.rowKind === 'disaster') return `d${r.userId}_${date}`;
    return r.id != null ? `a${r.id}` : `l${r.userId}_${date}`;
  }

  /** 加班超時認定資訊（畫面 badge 與 Excel 備註共用同一份對應） */
  private mapOvertimeExcess(r: any): OvertimeExcess | null {
    const ex = r.overtimeExcess;
    if (!ex) return null;
    const approved = Number(ex.approvedHours ?? 0);
    const punched = Number(ex.punchedHours ?? 0);
    const recognizable = Number(ex.recognizableHours ?? 0);
    const decision = (ex.decision ?? null) as OvertimeExcess['decision'];
    const handledAt = ex.handledAt ? new Date(ex.handledAt).toLocaleString('zh-TW', {hour12: false}) : '';
    const base = `申請 ${approved} 小時、加班打卡 ${punched} 小時`;
    const tooltip = this.selfMode
      ? (decision
        ? `${base}；人事已登錄${decision === 'recognized' ? '認定' : '不認定'}`
        : `${base}；目前以申請時數結算，待人事向主管確認`)
      : decision
      ? `${base}｜確認主管：${ex.supervisor ?? ''}｜原因：${ex.reason ?? ''}｜登錄：${ex.handledByName ?? ''} ${handledAt}`
      : `${base}；目前以申請時數結算，請向主管確認後登錄認定或不認定`;
    return {
      approvedHours: approved,
      punchedHours: punched,
      recognizableHours: recognizable,
      extraHours: Math.round((recognizable - approved) * 10) / 10,
      decision,
      recognizedHours: ex.recognizedHours != null ? Number(ex.recognizedHours) : null,
      supervisor: ex.supervisor ?? '',
      reason: ex.reason ?? '',
      handledBy: ex.handledByName ?? '',
      handledAt,
      tooltip,
    };
  }

  /**
   * 有加班起訖、但當日沒有已核准加班單 → 這段加班不計入加班費 / 補休（加班補休時數總表同樣不列）。
   * 常見情境是主管在出缺勤補填加班時間，卻沒有人提加班申請。畫面 badge 與 Excel 備註共用
   */
  overtimeUncountedLabel(r: any): string {
    if (!r.overtimeStartTime && !r.overtimeEndTime) return '';
    if (r.overtimeRequestStatus === 'approved') return '';
    return r.overtimeRequestStatus === 'pending' ? '加班單簽核中，尚未計入' : '無加班單，不計時數';
  }

  /** 編輯 Modal：填了加班起訖、但當日沒有已核准加班單時提示 */
  readonly editOvertimeUncounted = computed(() => {
    const rec = this.editingRecord();
    const f = this.editForm();
    if (!rec || (!f.overtimeStart && !f.overtimeEnd)) return '';
    if (rec.overtimeRequestStatus === 'approved') return '';
    return rec.overtimeRequestStatus === 'pending'
      ? '此日的加班單尚在簽核中，核准前這段加班不計時數。'
      : '此日沒有加班申請單，補填的加班時間不會計入加班費 / 補休（加班補休時數總表也不會列入）。請同仁提出加班申請。';
  });

  /** 加班超時的文字（badge 與 Excel 備註共用） */
  overtimeExcessLabel(ex: OvertimeExcess): string {
    if (ex.decision === 'recognized') return `加班超時已認定 ${ex.recognizedHours} 小時`;
    if (ex.decision === 'rejected') return '加班超時不認定';
    return `加班超時 +${ex.extraHours} 小時`;
  }

  /** 加班打卡起訖（24 小時制 HH:mm–HH:mm），認定視窗用 */
  overtimePunchWindow(row: AttendanceRecordRow): string {
    return row.rawOvertimeStart && row.rawOvertimeEnd
      ? `${this.isoTime(row.rawOvertimeStart)}–${this.isoTime(row.rawOvertimeEnd)}`
      : '';
  }

  /** 加班超時認定 Modal */
  recognizingRecord = signal<AttendanceRecordRow | null>(null);
  recognitionForm = signal<{decision: 'recognized' | 'rejected'; supervisorName: string; reason: string}>(
    {decision: 'recognized', supervisorName: '', reason: ''});
  recognizing = signal(false);

  openRecognition(row: AttendanceRecordRow) {
    const ex = row.overtimeExcess;
    if (!ex) return;
    this.recognizingRecord.set(row);
    this.recognitionForm.set({
      decision: ex.decision ?? 'recognized',
      supervisorName: ex.supervisor,
      reason: ex.reason,
    });
  }

  closeRecognition() {
    this.recognizingRecord.set(null);
  }

  saveRecognition() {
    const record = this.recognizingRecord();
    if (!record?.id || this.recognizing()) return;
    const form = this.recognitionForm();
    const supervisorName = form.supervisorName.trim();
    const reason = form.reason.trim();
    if (!supervisorName || !reason) {
      this.toastr.warning('請填寫確認主管與原因。');
      return;
    }

    this.recognizing.set(true);
    this.attendanceService.recognizeOvertime(record.id, {decision: form.decision, supervisorName, reason}).subscribe({
      next: (res) => {
        this.recognizing.set(false);
        this.toastr.success(res?.message || '加班超時認定已儲存。');
        this.closeRecognition();
        this.fetchData();
      },
      error: (err) => {
        this.recognizing.set(false);
        this.toastr.error(err.error?.message || '儲存失敗，請稍後再試。', '無法儲存');
      },
    });
  }

  /** 開啟地圖 Modal */
  openMap(label: string, lat: number, lng: number) {
    this.mapModal.set({label, lat, lng});
  }

  /** 關閉地圖 Modal */
  closeMap() {
    this.mapModal.set(null);
  }

  /** 開啟編輯 Modal（缺勤列＝補登模式，時間與原因皆空白待填） */
  openEdit(row: AttendanceRecordRow) {
    this.editingRecord.set(row);
    this.editForm.set({
      clockIn: this.toTimeInput(row.rawClockIn),
      clockOut: this.toTimeInput(row.rawClockOut),
      overtimeStart: this.toTimeInput(row.rawOvertimeStart),
      overtimeEnd: this.toTimeInput(row.rawOvertimeEnd),
      remark: row.remark,
    });
  }

  /** 關閉 Modal */
  closeEdit() {
    this.editingRecord.set(null);
  }

  /** 儲存修改 */
  saveEdit() {
    const record = this.editingRecord();
    if (!record || this.saving()) return;
    const form = this.editForm();
    // 缺勤列沒有 id → 走補登（建立紀錄），上下班時間與原因皆必填
    if (record.isAbsent && (!form.clockIn || !form.clockOut || !form.remark?.trim())) {
      this.toastr.warning('請填寫上班時間、下班時間與補登原因。');
      return;
    }
    if (!record.isAbsent && !record.id) return;

    this.saving.set(true);

    // 使用原始 recordDate 組合完整 DateTime。
    // 後端回傳 "2026-08-12T00:00:00"（無時區標記）→ new Date() 以本地時間解析，
    // 再 toISOString() 轉 UTC 會讓台北 +8 的午夜退回前一天，導致修改後的打卡時間被存到前一日；
    // 故一律用字串切割，不經過 Date 物件。
    const dateStr = record.rawRecordDate
      ? record.rawRecordDate.slice(0, 10)
      : todayString();

    // 訖時間的 HH:mm 不晚於起時間 → 視為跨日（隔天），例如加班 18:30 起、00:30 訖。
    // 表單只有時分、沒有日期，不補這段的話跨日加班（打卡紀錄的 RecordDate 是開始那天）一存就變成「訖早於起」。
    const nextDay = this.addDays(dateStr, 1);
    const endDate = (start: string, end: string) => (start && end <= start ? nextDay : dateStr);

    // 時分沒被改動的欄位一律送回原始值（含秒數）。表單只有 HH:mm，若照表單重組會把 09:31:40 截成 09:31:00，
    // 後端便判定「時間被改了」→ 只填備註也會標成人工調整、重算遲到早退與加班結算，並對歷史異常值套用時間窗檢查而存不了。
    const pick = (value: string, raw: string | null, build: () => string): string | null => {
      if (!value) return null;
      return raw && this.toTimeInput(raw) === value ? raw : build();
    };

    const body = {
      clockInTime: pick(form.clockIn, record.rawClockIn, () => `${dateStr}T${form.clockIn}:00`),
      clockOutTime: pick(form.clockOut, record.rawClockOut, () => `${endDate(form.clockIn, form.clockOut)}T${form.clockOut}:00`),
      overtimeStartTime: pick(form.overtimeStart, record.rawOvertimeStart, () => `${dateStr}T${form.overtimeStart}:00`),
      overtimeEndTime: pick(form.overtimeEnd, record.rawOvertimeEnd, () => `${endDate(form.overtimeStart, form.overtimeEnd)}T${form.overtimeEnd}:00`),
      remark: form.remark?.trim() || null,
    };

    const request$ = record.isAbsent
      ? this.attendanceService.backfill({
        userId: record.userId,
        recordDate: dateStr,
        clockInTime: body.clockInTime!,
        clockOutTime: body.clockOutTime!,
        remark: body.remark!,
      })
      : this.attendanceService.update(record.id!, body);

    request$.subscribe({
      next: () => {
        this.saving.set(false);
        this.toastr.success(record.isAbsent ? '缺勤已補登。' : '出缺勤紀錄已更新。');
        this.closeEdit();
        this.fetchData();   // 停留在當前頁，不重置頁碼
      },
      error: (err) => {
        console.error('[AttendanceReport] saveEdit error:', err);
        this.saving.set(false);
        // 後端的擋存原因（不可改自己、職級須高於對方、時間窗…）必須讓使用者看到，否則畫面只是「按了沒反應」
        this.toastr.error(err.error?.message || '儲存失敗，請稍後再試。', '無法儲存');
      },
    });
  }

  /** 'YYYY-MM-DD' 加 N 天（純字串日曆運算，不經本地時區，避免台北 +8 退回前一天） */
  private addDays(dateStr: string, n: number): string {
    const [y, m, d] = dateStr.split('-').map(Number);
    const dt = new Date(Date.UTC(y, m - 1, d + n));
    return dt.toISOString().slice(0, 10);
  }

  /** 將 ISO 日期字串轉為 HH:mm 格式（供 input[type=time] 使用） */
  private toTimeInput(isoStr: string | null): string {
    if (!isoStr) return '';
    const d = new Date(isoStr);
    const h = d.getHours().toString().padStart(2, '0');
    const m = d.getMinutes().toString().padStart(2, '0');
    return `${h}:${m}`;
  }

  exporting = signal(false);

  exportExcel() {
    this.exporting.set(true);

    // export=true 讓後端放寬 pageSize 上限（一般列表仍為 100），避免匯出被截斷
    const params: any = {page: 1, pageSize: 5000, export: 'true'};
    if (this.selectedEmployeeId()) params.employeeId = this.selectedEmployeeId();
    const range = this.computeDateRange();
    if (range) {
      params.dateFrom = range.dateFrom;
      params.dateTo = range.dateTo;
    }

    this.http.get<any>(`${environment.apiUrl}/attendances`, {params}).subscribe({
      next: (res) => {
        const data = res?.data ?? res ?? {};
        const items = data?.items ?? [];
        const wsData = items.map((r: any) => ({
          '員工姓名': r.userName ?? '—',
          '日期': r.recordDate ? new Date(r.recordDate).toLocaleDateString('zh-TW') : '',
          '請假類型': this.formatLeaveTypes(r),
          '請假時段': this.formatLeaveLines(r).join('；'),
          '當日請假時數': r.leaveHours != null ? Number(r.leaveHours) : '',
          '請假區間': r.leaveStartDate && r.leaveEndDate
            ? `${new Date(r.leaveStartDate).toLocaleDateString('zh-TW')} ~ ${new Date(r.leaveEndDate).toLocaleDateString('zh-TW')}`
            : '',
          '應出勤時段': this.formatExpectedWindow(r).replace('應出勤 ', ''),
          // 系統補卡的上下班時間皆加註來源，避免匯出後看不出是不是本人打的
          '上班時間': r.clockInTime
            ? new Date(r.clockInTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'})
              + (r.isClockInAuto ? '（系統補卡）' : '')
            : '',
          '下班時間': r.clockOutTime
            ? new Date(r.clockOutTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'})
              + (r.isClockOutAuto ? '（系統補卡）' : '')
            : '',
          '加班開始': r.overtimeStartTime ? new Date(r.overtimeStartTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'}) : '',
          '加班結束': r.overtimeEndTime ? new Date(r.overtimeEndTime).toLocaleTimeString('zh-TW', {hour: '2-digit', minute: '2-digit'}) : '',
          '加班時數': r.overtimeHours != null ? Number(r.overtimeHours) : '',
          // 兩種虛擬列（請假 / 缺勤）匯出後仍需分辨得出來；出差與逾時註記與畫面 badge 同源
          '備註': [
            r.isManuallyAdjusted ? `管理者已修正${r.adjustedByName ? '（' + r.adjustedByName + '）' : ''}` : '',
            this.isMissingClockOut(r)
              ? (r.remark?.trim() ? `未打下班卡（已註記原因：${r.remark.trim()}）` : '未打下班卡（待處理）')
              : '',
            r.rowKind === 'absent' ? '缺勤（未打卡未請假）' : '',
            r.rowKind === 'leave' ? '請假（未打卡）' : '',
            r.rowKind === 'disaster' ? '颱風假（未打卡，天然災害停班）' : '',
            this.disasterLabel(r),
            (!r.clockInTime && r.expectedStart && r.rowKind === 'clock') ? '未打上班卡' : '',
            r.isBusinessTrip ? (r.businessTripLocation ? `出差（${r.businessTripLocation}）` : '出差') : '',
            ...(() => {
              const ex = this.mapOvertimeExcess(r);
              if (!ex) return [];
              return [ex.decision
                ? `${this.overtimeExcessLabel(ex)}（確認主管：${ex.supervisor}；原因：${ex.reason}）`
                : `${this.overtimeExcessLabel(ex)}（待認定）`];
            })(),
            this.overtimeUncountedLabel(r),
            r.isLate ? '遲到' : '',
            r.lateReason ? `遲到原因：${r.lateReason}` : '',
            r.isEarlyLeave ? '早退' : '',
            r.clockOutReason ? `${this.clockOutReasonLabel(r)}：${r.clockOutReason}` : '',
            this.isLongWorkday(r.clockInTime, r.clockOutTime) ? `超過 ${LONG_WORKDAY_HOURS} 小時` : '',
          ].filter(Boolean).join('；'),
        }));

        const ws = XLSX.utils.json_to_sheet(wsData);
        const wb = XLSX.utils.book_new();
        XLSX.utils.book_append_sheet(wb, ws, '出缺勤紀錄');

        XLSX.writeFile(wb, `出缺勤紀錄_${this.exportSuffix()}.xlsx`);
        this.exporting.set(false);
      },
      error: () => {
        this.exporting.set(false);
      },
    });
  }
}

function buildPageNumbers(current: number, total: number): number[] {
  if (total <= 9) return Array.from({length: total}, (_, i) => i + 1);
  const pages: number[] = [];
  let prev = 0;
  for (let i = 1; i <= total; i++) {
    if (i === 1 || i === total || (i >= current - 2 && i <= current + 2)) {
      if (prev && i - prev > 1) pages.push(-1);
      pages.push(i);
      prev = i;
    }
  }
  return pages;
}
