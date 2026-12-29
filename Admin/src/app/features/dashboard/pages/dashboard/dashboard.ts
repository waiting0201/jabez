import {Component, computed, inject, signal, OnInit, OnDestroy, ChangeDetectionStrategy, ElementRef, viewChild} from '@angular/core';
import {Router} from '@angular/router';
import {NgbModal} from '@ng-bootstrap/ng-bootstrap';
import {ConfirmModal, ConfirmModalResult} from '@/app/shared/components/confirm-modal';
import {ClockOutModal, ClockOutModalResult} from '../../components/clock-out-modal/clock-out-modal';
import {DatePipe, DecimalPipe} from '@angular/common';
import {firstValueFrom, Observable} from 'rxjs';
import {AuthService} from '@core/auth/services/auth.service';
import {AttendanceService} from '../../services/attendance.service';
import {LineQuotaService} from '../../services/line-quota.service';
import {TurnstileService} from '@/app/shared/services/turnstile.service';
import {LineQuota} from '../../models/line-quota.model';
import {GeminiUsageService} from '../../services/gemini-usage.service';
import {GEMINI_SOURCE_LABELS, GeminiUsage} from '../../models/gemini-usage.model';
import {OvertimeRequestService} from '@features/admin/overtime-requests/services/overtime-request.service';
import {OvertimeRequest} from '@features/admin/overtime-requests/models/overtime-request.model';
import {TodayAttendance, ClockActionType, ProjectAllocationInput, ActiveLeave, SHIFT_DAY_TYPE_LABELS, OVERTIME_REASON_OPTIONS, OVERTIME_REASON_APPLY} from '../../models/attendance.model';
import {DisasterDayService} from '@features/admin/disaster-days/services/disaster-day.service';
import {DISASTER_SEGMENT_LABELS, MyDisasterDayOff} from '@features/admin/disaster-days/models/disaster-day.model';
import {LEAVE_TYPE_LABELS} from '@features/admin/leave-requests/models/leave-request.model';

const DAY_NAMES = ['日', '一', '二', '三', '四', '五', '六'];

/** 請假開始後仍可打下班卡的緩衝分鐘數，須與後端 ClockRules.LeaveHandoverToleranceMinutes 同步 */
const LEAVE_CLOCK_OUT_GRACE_MINUTES = 5;

@Component({
  selector: 'app-dashboard',
  templateUrl: './dashboard.html',
  imports: [DatePipe, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Dashboard implements OnInit, OnDestroy {
  private auth = inject(AuthService);
  private router = inject(Router);
  private attendanceService = inject(AttendanceService);
  private modal = inject(NgbModal);
  private overtimeService = inject(OvertimeRequestService);
  private lineQuotaService = inject(LineQuotaService);
  private geminiUsageService = inject(GeminiUsageService);
  private turnstile = inject(TurnstileService);
  private disasterService = inject(DisasterDayService);

  /** Cloudflare Turnstile 容器：平常為空、看不到；Cloudflare 起疑時才浮出勾選框 */
  private turnstileBox = viewChild<ElementRef<HTMLElement>>('turnstileBox');

  private timerId: ReturnType<typeof setInterval> | null = null;

  /** Real-time clock signal updated every second */
  now = signal(new Date());

  /** Today's attendance record */
  todayRecord = signal<TodayAttendance | null>(null);

  /** Approved overtime requests available for today */
  approvedRequests = signal<OvertimeRequest[]>([]);

  /** Selected overtime request ID for overtime start */
  selectedOvertimeId = signal<number | null>(null);

  /** Whether the overtime request selector is visible (shown on "加班開始" click) */
  showOvertimeSelector = signal(false);

  /**
   * 本次打卡是否為出差（整天一個旗標）。
   * 初始值由 /attendances/today 帶回，故已標記出差的當日再次打卡不會被誤清。
   */
  isBusinessTrip = signal(false);
  /** 出差地（勾出差時必填，2026-12-29）；初始值同樣由 /attendances/today 帶回 */
  businessTripLocation = signal('');
  /** 按下打卡時出差地仍空白 → 輸入框標紅（使用者開始輸入即恢復） */
  businessTripLocationInvalid = signal(false);

  /** GPS state */
  gpsStatus = signal<'idle' | 'locating' | 'success' | 'failed'>('idle');
  gpsCoords = signal<{lat: number; lng: number} | null>(null);

  /** Loading state for clock actions */
  loading = signal(false);

  /** Toast message */
  toast = signal<{message: string; type: 'success' | 'warning' | 'error'} | null>(null);

  /**
   * 打卡進行中 / 失敗的全畫面遮罩（2026-11）。按下打卡到真正送出要 4–12 秒（定位＋挑戰碼最短停留），
   * 這段時間畫面原本只有按鈕反灰，使用者以為已完成而鎖屏 / 切走 → 請求根本沒送出；
   * 失敗訊息又只是 3 秒的 toast，很容易沒看到。故：進行中蓋住整頁並明講「請勿離開」，
   * 失敗時遮罩留著、須按「我知道了」才關；成功才直接收掉（今日卡片與成功 toast 接手）。
   */
  punchState = signal<{label: string; phase: 'working' | 'failed'; message?: string} | null>(null);

  private static readonly PUNCH_LABELS: Record<ClockActionType, string> = {
    'clock-in': '上班打卡', 'clock-out': '下班打卡',
    'overtime-start': '加班開始打卡', 'overtime-end': '加班結束打卡',
  };

  /** LINE 推播用量（needs line-quota:read permission to load） */
  lineQuota = signal<LineQuota | null>(null);
  /** 用量查詢失敗（LINE API 不可用 / Token 無效），給卡片顯示提示用 */
  lineQuotaFailed = signal(false);

  /** Gemini 本月使用量（系統自行累計，權限同 LINE 用量卡片） */
  geminiUsage = signal<GeminiUsage | null>(null);
  geminiUsageFailed = signal(false);

  /** 今日本人工作地縣市停班（颱風假）；沒有則 null。打卡鈕照常可按（出勤照平日計薪） */
  disasterToday = signal<MyDisasterDayOff | null>(null);
  readonly disasterSegmentLabels = DISASTER_SEGMENT_LABELS;

  /** 是否有權限看 LINE 用量卡片（line-quota:read 或 superadmin） */
  canViewLineQuota = computed(() => this.auth.hasPermission('line-quota:read'));

  /** User display name */
  userName = computed(() => this.auth.currentUser()?.name ?? '使用者');

  /** Formatted date: yyyy/MM/dd 星期X */
  dateDisplay = computed(() => {
    const d = this.now();
    const yyyy = d.getFullYear();
    const mm = String(d.getMonth() + 1).padStart(2, '0');
    const dd = String(d.getDate()).padStart(2, '0');
    return `${yyyy}/${mm}/${dd} 星期${DAY_NAMES[d.getDay()]}`;
  });

  /** Formatted time: HH:mm:ss */
  timeDisplay = computed(() => {
    const d = this.now();
    return [d.getHours(), d.getMinutes(), d.getSeconds()]
      .map(n => String(n).padStart(2, '0'))
      .join(':');
  });

  /**
   * 目前是否落在某個已核准請假時段內（[startDate, endDate) 半開區間）。
   * 依賴 now signal（每秒更新），請假時段切換時 computed 會自動重算。
   */
  currentLeave = computed<ActiveLeave | null>(() => {
    const r = this.todayRecord();
    if (!r?.todayLeaves?.length) return null;
    const nowMs = this.now().getTime();
    return r.todayLeaves.find(lv => {
      const start = new Date(lv.startDate).getTime();
      const end   = new Date(lv.endDate).getTime();
      return start <= nowMs && nowMs < end;
    }) ?? null;
  });

  /** Button enable states */
  canClockIn = computed(() => {
    const r = this.todayRecord();
    // canClockInOut 是後端依當日日別算好的旗標（例假全鎖 / 休假鎖 / 國定假日僅活動日預定人力解鎖）。
    // 前端不自行重組規則，只吃旗標 —— 規則變動時只要改後端一處。
    return !r?.clockInTime && !this.loading() && !this.currentLeave() && this.dayAllowsClock()
      && !this.clockInClosedByLeave();
  });

  /**
   * 今日有請假且應出勤時段已結束（或全日請假）→ 不可再打上班卡。
   * 時間點由後端 clockInNotAfter 算好（與 ClockInAsync 擋件同一函式），前端只比對 now。
   */
  clockInClosedByLeave = computed(() => {
    const notAfter = this.todayRecord()?.clockInNotAfter;
    return !!notAfter && this.now().getTime() >= new Date(notAfter).getTime();
  });

  canClockOut = computed(() => {
    const r = this.todayRecord();
    return !!r?.clockInTime && !r?.clockOutTime && !this.loading() && !this.clockOutBlockedByLeave() && this.dayAllowsClock();
  });

  /**
   * 下班卡是否被請假時段擋住：假開始後保留 5 分鐘緩衝（13:00 起假者 13:05 這一分鐘內仍可打下班卡），
   * 與後端 AttendanceHandler.EnsureNotOnLeaveAsync（ClockRules.LeaveHandoverToleranceMinutes）同一條界線。
   */
  clockOutBlockedByLeave = computed(() => {
    const lv = this.currentLeave();
    if (!lv) return false;
    const graceEnd = new Date(lv.startDate).getTime() + (LEAVE_CLOCK_OUT_GRACE_MINUTES + 1) * 60_000;
    return this.now().getTime() >= graceEnd;
  });

  /** 當日日別是否允許上下班打卡（舊制恆 true） */
  private dayAllowsClock = computed(() => this.todayRecord()?.canClockInOut !== false);

  /** 今日日別的中文標籤（新制才有） */
  dayTypeLabel = computed(() => {
    const r = this.todayRecord();
    return r?.flexibleEnabled && r.dayType ? SHIFT_DAY_TYPE_LABELS[r.dayType] : '';
  });

  /** 不可打卡時的說明（來自後端） */
  clockLockReason = computed(() => this.todayRecord()?.clockLockReason ?? '');

  canOvertimeStart = computed(() => {
    const r = this.todayRecord();
    if (this.loading() || r?.overtimeStartTime) return false;
    if (this.approvedRequests().length === 0) return false;
    // 一般上班日須先打下班卡；休假日 / 全日請假由後端旗標豁免
    return !!r?.clockOutTime || !!r?.canOvertimeWithoutClockOut;
  });

  /** 加班開始 disabled 時的原因提示（比照上下班按鈕的 [title] 做法） */
  overtimeStartHint = computed<string>(() => {
    const r = this.todayRecord();
    if (r?.overtimeStartTime) return '今日已打加班開始卡';
    if (this.approvedRequests().length === 0) return '今日無已核准的加班申請單';
    if (!r?.clockOutTime && !r?.canOvertimeWithoutClockOut) return '請先打下班卡（今日為上班日）';
    return '';
  });

  /** 今日免下班卡即可打加班卡（休假日 / 全日請假），且手上有已核准加班單且尚未打卡 */
  overtimeExemptNotice = computed(() => {
    const r = this.todayRecord();
    return !!r?.canOvertimeWithoutClockOut
      && this.approvedRequests().length > 0
      && !r?.overtimeStartTime;
  });

  canOvertimeEnd = computed(() => {
    const r = this.todayRecord();
    return !!r?.overtimeStartTime && !r?.overtimeEndTime && !this.loading();
  });

  /** 用量百分比（type=limited 才有意義；夾在 0~100 避免極端值衝破進度條） */
  usagePercent = computed<number>(() => {
    const q = this.lineQuota();
    if (!q || q.type !== 'limited' || !q.limit) return 0;
    return Math.min(100, Math.round((q.used / q.limit) * 100));
  });

  /** 進度條色塊：< 70% 綠，70~89% 黃，≥ 90% 紅 */
  quotaWarningClass = computed<string>(() => {
    const p = this.usagePercent();
    if (p >= 90) return 'bg-danger';
    if (p >= 70) return 'bg-warning';
    return 'bg-success';
  });

  geminiSourceLabel(source: string): string {
    return GEMINI_SOURCE_LABELS[source] ?? source;
  }

  leaveTypeLabel(type: string): string {
    return (LEAVE_TYPE_LABELS as Record<string, string>)[type] ?? type;
  }

  ngOnInit() {
    this.timerId = setInterval(() => this.now.set(new Date()), 1000);

    this.attendanceService.getToday().subscribe(r => {
      // 後端永遠回傳非 null（即使無打卡紀錄也會回傳含 todayLeaves 的空殼 DTO）
      if (r) this.applyTodayRecord(r);
    });

    // 失敗（含 null）一律當作今日未停班，不影響打卡
    this.disasterService.mine().subscribe({
      next: d => this.disasterToday.set(d ?? null),
      error: () => this.disasterToday.set(null),
    });

    this.overtimeService.getApprovedForToday().subscribe(list => {
      this.approvedRequests.set(list);
      if (list.length > 0) this.selectedOvertimeId.set(list[0].id);
    });

    // 有權限才呼叫，避免一般員工觸發 403（router 守門）
    if (this.canViewLineQuota()) {
      this.lineQuotaService.getQuota().subscribe({
        next: q => this.lineQuota.set(q),
        error: () => this.lineQuotaFailed.set(true),
      });
      this.geminiUsageService.getUsage().subscribe({
        next: u => this.geminiUsage.set(u),
        error: () => this.geminiUsageFailed.set(true),
      });
    }
  }

  ngOnDestroy() {
    if (this.timerId) clearInterval(this.timerId);
  }

  onOvertimeSelect(event: Event) {
    const val = (event.target as HTMLSelectElement).value;
    this.selectedOvertimeId.set(val ? +val : null);
  }

  formatTime(isoString?: string): string {
    if (!isoString) return '--:--';
    // 直接從 ISO 字串解析時間，避免 new Date() 時區轉換問題
    const match = isoString.match(/T(\d{2}):(\d{2})/);
    if (!match) return '--:--';
    return `${match[1]}:${match[2]}`;
  }

  /** 加班單下拉的專案標籤（多案以逗號串接；舊單可能無關聯專案） */
  projectLabel(req: OvertimeRequest): string {
    return req.projects?.length ? req.projects.map(p => p.projectCode).join(', ') : '無專案';
  }

  /** 點擊加班開始 → 先顯示選擇器 */
  onOvertimeStartClick() {
    if (!this.ensureBusinessTripLocation()) return;
    if (this.approvedRequests().length === 0) return;
    if (!this.selectedOvertimeId()) {
      this.selectedOvertimeId.set(this.approvedRequests()[0].id);
    }
    this.showOvertimeSelector.set(true);
  }

  /** 選擇器中確認 → 執行打卡 */
  confirmOvertimeStart() {
    this.showOvertimeSelector.set(false);
    this.performAction('overtime-start');
  }

  cancelOvertimeSelector() {
    this.showOvertimeSelector.set(false);
  }

  /**
   * 上班打卡：超過遲到界線（後端 `lateAfter`：公司 09:30、自訂上下班時段 S+10 分、一上班就請假者為該回來的時刻 +5 分）
   * 時先跳對話框填遲到原因（出差亦同）；未遲到直接打卡（不增加一般情況的操作步驟）。
   * 舊制（尚未切換）一律直接打卡。
   */
  /**
   * 勾出差時出差地必填（後端同樣擋，這裡先擋是為了不讓使用者填完確認 / 下班視窗才被退回）。
   * 四個打卡入口與 performAction 皆先呼叫。
   */
  private ensureBusinessTripLocation(): boolean {
    if (!this.isBusinessTrip() || this.businessTripLocation().trim()) return true;
    this.businessTripLocationInvalid.set(true);
    this.showToast('已勾選出差，請填寫出差地', 'warning');
    document.getElementById('businessTripLocation')?.focus();
    return false;
  }

  async confirmAndClockIn(): Promise<void> {
    if (!this.ensureBusinessTripLocation()) return;
    const r = this.todayRecord();
    const lateAfter = r?.flexibleEnabled && r.lateAfter ? new Date(r.lateAfter) : null;
    const now = new Date();
    if (!lateAfter || now <= lateAfter) {
      this.performAction('clock-in');
      return;
    }

    const lateMin = Math.max(1, Math.round((now.getTime() - lateAfter.getTime()) / 60000));
    const ref = this.modal.open(ConfirmModal, {centered: true});
    const ci = ref.componentInstance as ConfirmModal;
    ci.title = '確認上班打卡';
    ci.message = '今日上班打卡已逾時';
    ci.confirmText = '確定打卡';
    ci.tone = 'warning';
    ci.detail = `已超過上班準時時間（${this.timeText(lateAfter)}）${lateMin} 分鐘，將記為遲到。`;
    ci.reasonLabel = '遲到原因';
    ci.reasonRequired = true;

    let result: ConfirmModalResult;
    try {
      result = await ref.result;            // 按「取消」會 reject → 不產生任何紀錄
    } catch {
      return;
    }
    this.performAction('clock-in', result.reason);
  }

  /**
   * 下班打卡一律先跳對話框（防誤觸），專案工時佔比（新舊制皆必填、合計 100%）與
   * 早退／逾時的必填原因**併入同一個視窗**（規格明訂不另開第二個視窗）。
   * 新制三種情況以應下班時間 T 為界，互斥且涵蓋全部（早退界線取後端 `earlyLeaveBefore`，請到下班者為 T−5 分）：
   * `< T` 早退必填原因、`[T, T+30分]` 正常只需確認、`> T+30分` 逾時必填原因
   * （自訂上下班時段者 T 為固定下班時刻、容許帶同為 30 分，界線皆由後端 `normalClockOutUntil` 帶回）。
   * 出差只是出缺勤紀錄上的標記，不影響原因必填。
   *
   * 舊制（尚未切換）只顯示專案區塊，不顯示出勤時長與原因欄。
   * 專案工時尚未上線（`projectAllocationRequired = false`）時走上線前的流程 {@link legacyConfirmAndClockOut}。
   */
  async confirmAndClockOut(): Promise<void> {
    if (!this.ensureBusinessTripLocation()) return;
    const r = this.todayRecord();
    if (!r?.projectAllocationRequired) {
      await this.legacyConfirmAndClockOut();
      return;
    }

    const ref = this.modal.open(ClockOutModal, {centered: true, size: 'lg', backdrop: 'static'});
    const ci = ref.componentInstance as ClockOutModal;
    ci.title = '確認下班打卡';
    ci.confirmText = '確定打卡';

    if (r?.flexibleEnabled && r.clockInTime) {
      const now = new Date();
      const clockIn = new Date(r.clockInTime);
      const worked = Math.max(0, now.getTime() - clockIn.getTime());
      const workedText = `${Math.floor(worked / 3600000)} 小時 ${Math.floor((worked % 3600000) / 60000)} 分`;

      const expected = r.expectedClockOutTime ? new Date(r.expectedClockOutTime) : null;
      const diffMin = expected ? Math.round((expected.getTime() - now.getTime()) / 60000) : 0;
      const isEarly = !!expected && now < new Date(r.earlyLeaveBefore ?? expected);
      // 逾時界線由後端依個人打卡參數算好（公司預設與自訂上下班時段皆 +30 分），不在前端寫死
      const normalUntil = r.normalClockOutUntil ? new Date(r.normalClockOutUntil) : null;
      const isOvertime = !!normalUntil && now > normalUntil;

      ci.message = `目前出勤 ${workedText}`;

      if (isEarly) {
        ci.tone = 'warning';
        ci.detail = `今日出勤未達應下班時間（${this.timeText(expected!)}），尚差 ${diffMin} 分鐘。`;
        ci.reasonLabel = '早退原因';
        ci.reasonRequired = true;
      } else if (isOvertime) {
        ci.tone = 'warning';
        ci.detail = `已超過應下班時間（${this.timeText(expected!)}）${Math.abs(diffMin)} 分鐘。`;
        ci.reasonLabel = '逾時原因';
        ci.reasonRequired = true;
        // 逾時原因改為固定選項＋自填欄（2026-11）。「加班」會在打卡後導向加班申請，無申請權限者不列
        const canApplyOvertime = this.auth.hasPermission('overtime-requests:write');
        ci.reasonOptions = OVERTIME_REASON_OPTIONS.filter(o => canApplyOvertime || o !== OVERTIME_REASON_APPLY);
      } else if (expected) {
        ci.detail = `應下班時間 ${this.timeText(expected)}，屬正常下班。`;
      }
    }

    let result: ClockOutModalResult;
    try {
      result = await ref.result;            // 按「取消」會 reject → 不產生任何紀錄
    } catch {
      return;
    }
    const ok = await this.performAction('clock-out', result.reason, result.allocations);
    // 逾時原因選「加班」：事後申請的資格是「本人已打下班卡」，故必須打卡成功後才導頁；
    // 表單依 query 鎖定為事後申請＋今天，起訖自動帶入應下班時間～下班卡時間
    if (ok && result.applyOvertime) {
      const today = new Intl.DateTimeFormat('en-CA', {timeZone: 'Asia/Taipei'}).format(new Date());
      this.router.navigate(['/admin/overtime-requests/new'], {queryParams: {kind: 'post_hoc', date: today}});
    }
  }

  /**
   * 專案工時上線前的下班打卡（2026-10-16 前的原行為，上線日後即不再走到；逾時原因選項未套用到這條路）：
   * 舊制不跳對話框；新制跳 ConfirmModal，早退／逾時須填原因。
   */
  private async legacyConfirmAndClockOut(): Promise<void> {
    const r = this.todayRecord();
    if (!r?.flexibleEnabled || !r.clockInTime) {
      this.performAction('clock-out');
      return;
    }

    const now = new Date();
    const clockIn = new Date(r.clockInTime);
    const worked = Math.max(0, now.getTime() - clockIn.getTime());
    const workedText = `${Math.floor(worked / 3600000)} 小時 ${Math.floor((worked % 3600000) / 60000)} 分`;

    const expected = r.expectedClockOutTime ? new Date(r.expectedClockOutTime) : null;
    const diffMin = expected ? Math.round((expected.getTime() - now.getTime()) / 60000) : 0;
    const isEarly = !!expected && now < new Date(r.earlyLeaveBefore ?? expected);
    const normalUntil = r.normalClockOutUntil ? new Date(r.normalClockOutUntil) : null;
    const isOvertime = !!normalUntil && now > normalUntil;

    const ref = this.modal.open(ConfirmModal, {centered: true});
    const ci = ref.componentInstance as ConfirmModal;
    ci.title = '確認下班打卡';
    ci.message = `目前出勤 ${workedText}`;
    ci.confirmText = '確定打卡';

    if (isEarly) {
      ci.tone = 'warning';
      ci.detail = `今日出勤未達應下班時間（${this.timeText(expected!)}），尚差 ${diffMin} 分鐘。`;
      ci.reasonLabel = '早退原因';
      ci.reasonRequired = true;
    } else if (isOvertime) {
      ci.tone = 'warning';
      ci.detail = `已超過應下班時間（${this.timeText(expected!)}）${Math.abs(diffMin)} 分鐘。`;
      ci.reasonLabel = '逾時原因';
      ci.reasonRequired = true;
    } else if (expected) {
      ci.detail = `應下班時間 ${this.timeText(expected)}，屬正常下班。`;
    }

    let result: ConfirmModalResult;
    try {
      result = await ref.result;
    } catch {
      return;
    }
    this.performAction('clock-out', result.reason);
  }

  /** 今日專案工時摘要（已下班後顯示，當天可修改；今日端點只回今天的紀錄，隔天自然不顯示） */
  allocations = computed(() => this.todayRecord()?.projectAllocations ?? []);

  /** 開啟同一個視窗的編輯模式：只改專案佔比，不重打卡 */
  async editAllocations(): Promise<void> {
    if (this.loading()) return;
    const ref = this.modal.open(ClockOutModal, {centered: true, size: 'lg', backdrop: 'static'});
    const ci = ref.componentInstance as ClockOutModal;
    ci.title = '修改今日專案工時';
    ci.confirmText = '儲存';
    ci.initial = this.allocations();

    let result: ClockOutModalResult;
    try {
      result = await ref.result;
    } catch {
      return;
    }
    this.loading.set(true);
    try {
      const record = await firstValueFrom(this.attendanceService.updateTodayAllocations(result.allocations));
      this.applyTodayRecord(record);
      this.showToast('今日專案工時已更新', 'success');
    } catch (err: any) {
      this.showToast(err?.error?.message ?? err?.message ?? '更新失敗，請稍後重試', 'error');
    } finally {
      this.loading.set(false);
    }
  }

  private timeText(d: Date): string {
    return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  }

  /**
   * 打卡：同時「取得 GPS」「向後端取一次性挑戰碼」「取得 Turnstile token」→ 不足挑戰碼最短停留時間則補等 → 送出。
   * 防機器人打卡（後端 AttendancePunchGuard）：沒有 GPS 或挑戰碼不合規一律擋下（GPS 2026-11 恢復必填），
   * 前端先擋 GPS 是為了給明確指引，不是唯一防線。Turnstile token 取不到時送 null，放不放行由後端模式決定。
   * 回傳是否打卡成功（供下班打卡後接續導頁）。
   */
  async performAction(type: ClockActionType, reason: string | null = null, allocations: ProjectAllocationInput[] | null = null): Promise<boolean> {
    if (this.loading()) return false;
    if (!this.ensureBusinessTripLocation()) return false;
    const label = Dashboard.PUNCH_LABELS[type];
    this.loading.set(true);
    this.gpsStatus.set('locating');
    this.punchState.set({label, phase: 'working'});

    try {
      const [coords, challenge, turnstileToken] = await Promise.all([
        this._getGps(),
        firstValueFrom(this.attendanceService.getChallenge(type)),
        this.turnstile.getToken(this.turnstileBox()?.nativeElement, type),
      ]);
      const challengeReceivedAt = Date.now();

      this.gpsCoords.set(coords);
      this.gpsStatus.set(coords ? 'success' : 'failed');
      if (!coords) {
        this.punchState.set({label, phase: 'failed', message: '無法取得定位，請開啟手機／瀏覽器的定位權限後再打卡。'});
        return false;
      }

      // 挑戰碼簽發後須停留 minWaitMs；以「收到回應」起算並多留緩衝，避免與後端時間差擦邊被擋
      const waitMs = challenge.minWaitMs + 300 - (Date.now() - challengeReceivedAt);
      if (waitMs > 0) await new Promise(resolve => setTimeout(resolve, waitMs));

      const body = {
        latitude: coords.lat,
        longitude: coords.lng,
        accuracy: coords.accuracy,
        overtimeRequestId: type === 'overtime-start' ? (this.selectedOvertimeId() ?? undefined) : undefined,
        isBusinessTrip: this.isBusinessTrip(),
        businessTripLocation: this.isBusinessTrip() ? this.businessTripLocation().trim() : undefined,
        reason: type === 'clock-in' || type === 'clock-out' ? reason : undefined,
        challengeToken: challenge.token,
        turnstileToken: turnstileToken ?? undefined,
        projectAllocations: type === 'clock-out' && allocations ? allocations : undefined,
      };

      let obs$: Observable<TodayAttendance>;
      switch (type) {
        case 'clock-in':       obs$ = this.attendanceService.clockIn(body); break;
        case 'clock-out':      obs$ = this.attendanceService.clockOut(body); break;
        case 'overtime-start': obs$ = this.attendanceService.overtimeStart(body); break;
        case 'overtime-end':   obs$ = this.attendanceService.overtimeEnd(body); break;
      }

      const record = await firstValueFrom(obs$);
      this.applyTodayRecord(record);
      this.punchState.set(null);
      this.showToast(`${label}成功！`, 'success');
      return true;
    } catch (err: any) {
      // 後端 ApiResponse.Fail 在 ExceptionMiddleware 包成 { success:false, message, errors } 結構
      const message = err?.error?.message ?? err?.message ?? '打卡失敗，請稍後重試';
      this.punchState.set({label, phase: 'failed', message});
      return false;
    } finally {
      this.loading.set(false);
    }
  }

  /** 套用今日打卡紀錄，並把出差勾選框同步回後端的當日狀態（單一真相為後端紀錄） */
  private applyTodayRecord(record: TodayAttendance) {
    this.todayRecord.set(record);
    this.isBusinessTrip.set(!!record.isBusinessTrip);
    this.businessTripLocation.set(record.businessTripLocation ?? '');
  }

  showToast(message: string, type: 'success' | 'warning' | 'error') {
    this.toast.set({message, type});
    setTimeout(() => this.toast.set(null), 3000);
  }

  /**
   * 取得定位：先要高精度；失敗（地下室等收不到衛星時，部分 Android 會等 GPS 等到逾時）
   * 再降級一次 —— 不要求高精度並接受 5 分鐘內的快取位置，改用 Wi-Fi／基地台定位。
   * 使用者拒絕授權（PERMISSION_DENIED）時重試也沒用，直接回 null。
   */
  private async _getGps(): Promise<{lat: number; lng: number; accuracy: number} | null> {
    if (!navigator.geolocation) return null;
    const first = await this._getPosition({enableHighAccuracy: true, timeout: 8000, maximumAge: 0});
    if (first.coords || first.denied) return first.coords;
    return (await this._getPosition({enableHighAccuracy: false, timeout: 5000, maximumAge: 300000})).coords;
  }

  private _getPosition(options: PositionOptions):
    Promise<{coords: {lat: number; lng: number; accuracy: number} | null; denied: boolean}> {
    return new Promise(resolve => {
      navigator.geolocation.getCurrentPosition(
        pos => resolve({
          coords: {lat: pos.coords.latitude, lng: pos.coords.longitude, accuracy: pos.coords.accuracy},
          denied: false,
        }),
        err => resolve({coords: null, denied: err.code === err.PERMISSION_DENIED}),
        options
      );
    });
  }
}
