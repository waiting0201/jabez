import {ChangeDetectorRef, Component, computed, inject, OnInit, signal} from '@angular/core';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {FormBuilder, FormsModule, ReactiveFormsModule, Validators} from '@angular/forms';
import {HttpErrorResponse} from '@angular/common/http';
import {DatePipe, DecimalPipe} from '@angular/common';
import {LeaveRequestService} from '../../services/leave-request.service';
import {
  LeaveType, ApprovalStatus, AnnualQuota, CompensatoryHours, CeremonialQuota,
  MarriageQuota, MaternityStatus, BereavementQuota, SeniorExecutiveEligibility,
  SeniorExecutiveQuota, MenstrualQuota, ParentalQuota, DesignatedReviewer,
  APPROVAL_STATUS_LABELS, APPROVAL_STATUS_CLASSES,
  LEAVE_TYPE_GROUPS, LEAVE_TYPE_LABELS, LEAVE_TYPE_DAYS_LIMIT, LEAVE_TIME_UNIT,
  BEREAVEMENT_GROUPS, BEREAVEMENT_RELATIONSHIP_LABELS, BEREAVEMENT_DAYS,
  BereavementRelationship, WORKING_DAY_LEAVE_TYPES, WorkingDaysResult,
  LUNCH_END_HOUR,
  halfDayAmStartHour, halfDayAmEndHour,
} from '../../models/leave-request.model';
import {JobTitleService} from '../../../job-titles/services/job-title.service';
import {UserService} from '../../../users/services/user.service';
import {ApprovalService} from '../../../approvals/services/approval.service';
import {ApprovalTaskService} from '../../../approval-tasks/services/approval-task.service';
import {ApprovalFlow, ApprovalRecord, StepReviewers} from '../../../approval-tasks/models/approval-task.model';
import {ApprovalTimeline} from '../../../../../shared/components/approval-timeline';
import {JobTitleLookup} from '../../../job-titles/models/job-title.model';
import {UserLookup} from '../../../users/models/user.model';
import {AuthService} from '../../../../../core/auth/services/auth.service';
import {DesignatedReviewersPicker, DesignatedReviewerPayload} from '../../../../../shared/components/designated-reviewers-picker/designated-reviewers-picker';
import {DepartmentService} from '../../../departments/services/department.service';
import {Department} from '../../../departments/models/department.model';
import {ApprovalFlowStepSummary} from '../../../approvals/models/approval.model';

type HalfDaySlot = 'am' | 'pm';

import {ScrollIntoViewDirective} from '@shared/directives/scroll-into-view.directive';
import {MAX_REQUEST_DATE, MIN_REQUEST_DATE, MAX_CHILD_BIRTH_DATE, MIN_CHILD_BIRTH_DATE} from '@shared/utils/date-bounds';

@Component({
  selector: 'app-leave-request-form',
  templateUrl: './leave-request-form.html',
  imports: [ReactiveFormsModule, FormsModule, RouterLink, ApprovalTimeline, DatePipe, DecimalPipe, DesignatedReviewersPicker, ScrollIntoViewDirective],
})
export class LeaveRequestForm implements OnInit {
  private fb          = inject(FormBuilder);
  private service     = inject(LeaveRequestService);
  private jobTitleSvc = inject(JobTitleService);
  private userSvc     = inject(UserService);
  private approvalSvc = inject(ApprovalService);
  private taskSvc     = inject(ApprovalTaskService);
  private auth        = inject(AuthService);
  private deptSvc     = inject(DepartmentService);
  private route       = inject(ActivatedRoute);
  private router      = inject(Router);
  private cdr         = inject(ChangeDetectorRef);

  /** 路由模式旗標（僅影響版面呈現），create 成功後不改動 */
  isEdit     = false;
  /** 後端已存在的申請單 ID（編輯模式進場即有；新增模式 create 成功後填入）；> 0 即代表要走 update */
  requestId  = 0;
  isReadOnly = false;
  /** 颱風假（給薪）自動退回的時數（> 0 才顯示 badge） */
  disasterAdjustedHours = 0;
  isReturned = false;
  isDraft    = true;
  approvalStatus: ApprovalStatus = 'draft';
  requestNo = '';   // LV-yyyyMMdd-NNN；草稿尚未取號故為空
  errorMsg = signal('');
  /** 儲存 / 送出進行中：鎖按鈕 + spinner，避免連按建出多張單（見 docs/frontend-design.md §8.4.1） */
  saving = signal(false);
  /** 日期欄位合理範圍：擋民國年誤植（見 shared/utils/date-bounds.ts） */
  readonly minDate = MIN_REQUEST_DATE;
  readonly maxDate = MAX_REQUEST_DATE;
  readonly minChildBirthDate = MIN_CHILD_BIRTH_DATE;
  readonly maxChildBirthDate = MAX_CHILD_BIRTH_DATE;

  /**
   * 載入既有資料期間的 reentry guard。
   * patchValue 與 form.disable() 都會同步觸發 child controls 的 valueChanges；
   * 若不擋下，leaveType 的 valueChanges → onLeaveTypeChange 會把剛回填的 startDate/endDate 清掉
   * （特別是 disable() 在 patch 之後重新觸發，導致檢視頁日期消失）。
   */
  private isLoadingExisting = false;

  /**
   * 從個人排班月曆的「請假」鈕帶入的日期（`?date=yyyy-MM-dd`，僅新增模式）。
   * 切換假別時日期會被清空（避免前一模式的殘留值），有帶入日期時改為回到這一天，
   * 否則使用者一選假別，從月曆帶進來的日期就不見了。
   */
  private prefillDate = '';

  /** 簽核流程時間軸 */
  approvalFlow: ApprovalFlow | null = null;
  approvalRecords: ApprovalRecord[] = [];
  taskCurrentStepOrder = 0;
  taskStatus = '';
  /** 各關卡的可簽核者（後端解析；某關為空陣列＝該關查無可簽核人員）*/
  stepReviewers: StepReviewers[] = [];

  /** 指定審核者相關 */
  hasDesignatedStep = false;
  /** 流程中所有 useApplicantDesignated=true 的步驟（傳給 picker） */
  designatedSteps: ApprovalFlowStepSummary[] = [];
  jobTitles: JobTitleLookup[] = [];
  allUsers: UserLookup[] = [];
  departments: Department[] = [];
  /** 編輯回填給 picker 的 initial（含 approvalStepOrder / selectedDepartmentId） */
  pickerInitial: DesignatedReviewer[] = [];
  /** 唯讀模式下顯示的已指定審核者 */
  readonlyDesignatedReviewers: DesignatedReviewer[] = [];
  /** picker 每次 change 後存放最新 payload，送出時使用 */
  private _pickerPayload: DesignatedReviewerPayload[] = [];
  /** 被抑制（部門最高層級 → 自動略過）的指定步驟 stepOrder，驗證時排除 */
  private _suppressedSteps: number[] = [];

  /** 假別常數（供 template 使用） */
  readonly leaveTypeGroups = LEAVE_TYPE_GROUPS;
  readonly leaveTypeLabels = LEAVE_TYPE_LABELS;
  readonly leaveTypeDaysLimit = LEAVE_TYPE_DAYS_LIMIT;
  readonly leaveTimeUnit = LEAVE_TIME_UNIT;
  readonly bereavementGroups = BEREAVEMENT_GROUPS;
  readonly bereavementLabels = BEREAVEMENT_RELATIONSHIP_LABELS;
  readonly bereavementDays = BEREAVEMENT_DAYS;
  readonly statusLabel = APPROVAL_STATUS_LABELS;
  readonly statusClass = APPROVAL_STATUS_CLASSES;

  /** 可補休時數（從 API 取得） */
  compensatoryHours = signal<CompensatoryHours | null>(null);
  compensatoryLoading = signal(false);

  /** 年假額度（從 API 取得） */
  annualQuota = signal<AnnualQuota | null>(null);
  annualQuotaLoading = signal(false);

  /** 歲時祭儀假額度（從 API 取得） */
  ceremonialQuota = signal<CeremonialQuota | null>(null);
  ceremonialLoading = signal(false);

  /** 婚假額度 */
  marriageQuota = signal<MarriageQuota | null>(null);

  /** 產假狀態 */
  maternityStatus = signal<MaternityStatus | null>(null);

  /** 喪假額度（依當前選擇的親屬關係） */
  bereavementQuota = signal<BereavementQuota | null>(null);

  /** 高階主管假適用性 */
  seniorExecEligibility = signal<SeniorExecutiveEligibility | null>(null);

  /** 高階主管假額度（每年 24 天，曆年歸零；依請假起始日所屬年度查詢） */
  seniorExecQuota = signal<SeniorExecutiveQuota | null>(null);
  seniorExecQuotaLoading = signal(false);

  /** 生理假配額（限女性；亦用於下拉過濾） */
  menstrualQuota = signal<MenstrualQuota | null>(null);

  /** 育嬰留停配額（兩層額度；isEligible 亦用於下拉過濾） */
  parentalQuota = signal<ParentalQuota | null>(null);
  parentalQuotaLoading = signal(false);

  /** 扣除國定假日與六日後的實際請假日清單（工作日型 day/half_day 假別，選好起迄日後即時查詢） */
  workingDaysResult = signal<WorkingDaysResult | null>(null);

  /**
   * 是否為協理以上（決定高階主管假選項是否顯示）
   * - Superadmin 一律通過
   * - 同時檢查 JWT `job_title_level` claim 與後端 `/leave-requests/senior-executive-eligibility` API，
   *   任一來源為真即顯示，避免舊 JWT 尚無 claim 時被誤過濾。
   */
  readonly isSeniorExecutive = computed<boolean>(() => {
    if (this.auth.isSuperAdmin()) return true;
    if (this.auth.isSeniorExecutive()) return true;
    return this.seniorExecEligibility()?.isEligible === true;
  });

  /**
   * 是否符合育嬰留停申請資格（決定「育嬰假」下拉群組是否顯示）。
   * Superadmin 一律通過（比照高階主管假；亦對應法規「在職未滿 6 個月經雇主同意亦可申請」）。
   */
  readonly isParentalEligible = computed<boolean>(() => {
    if (this.auth.isSuperAdmin()) return true;
    return this.parentalQuota()?.isEligible === true;
  });

  /** 育嬰留停：子女 3 歲生日（yyyy-MM-dd）；未填出生日期則為 null */
  get parentalChildThirdBirthday(): string | null {
    const v = this.form.get('childBirthDate')?.value as string | null;
    if (!v) return null;
    const d = new Date(v);
    if (isNaN(d.getTime())) return null;
    d.setFullYear(d.getFullYear() + 3);
    return this._formatDate(d);
  }

  /**
   * 育嬰留停：請假區間是否已超過子女 3 歲生日。
   * 起訖日皆須落在 3 歲生日之前（法規為「子女滿 3 歲前」得申請並休畢），與後端
   * CheckParentalEligibilityAsync 同一條規則；純前端計算，不依賴 API 的 childAgeValid
   * （後者是以「今天」判定，看不出所選區間會不會跨過 3 歲生日）。
   */
  get isParentalChildTooOld(): boolean {
    const limit = this.parentalChildThirdBirthday;
    if (!limit) return false;
    const start = this.form.get('startDate')?.value as string | null;
    const end   = this.selectedLeaveType === 'parental_leave_daily'
      ? start
      : this.form.get('endDate')?.value as string | null;
    return (!!start && start >= limit) || (!!end && end >= limit);
  }

  /** 育嬰留停：該名子女合計額度是否已超出 */
  get isParentalExceeded(): boolean {
    const q = this.parentalQuota();
    if (!q || !this.form.get('childBirthDate')?.value) return false;
    return this.calculatedHours / 8 > q.availableDays;
  }

  /** 育嬰留停(單日)：當年度 30 日額度是否已超出 */
  get isParentalDailyExceeded(): boolean {
    const q = this.parentalQuota();
    if (!q || this.selectedLeaveType !== 'parental_leave_daily') return false;
    return this.calculatedHours / 8 > q.dailyYearAvailable;
  }

  /** 整點與半點選項（0 ~ 23.5，以小時為單位，9.5 ＝ 09:30） */
  readonly hourOptions: number[] = Array.from({length: 48}, (_, i) => i / 2);

  form = this.fb.group({
    leaveType:               ['annual' as LeaveType, Validators.required],
    bereavementRelationship: ['' as string],
    // 日期（yyyy-MM-dd）：Hour / HalfDay / Day / Maternity 共用
    startDate:               [''],
    endDate:                 [''],
    // Hour 模式：整點 / 半點下拉（0 ~ 23.5）
    startHour:               [9 as number],
    endHour:                 [18 as number],
    // HalfDay 模式：時段
    startSlot:               ['am' as HalfDaySlot],
    endSlot:                 ['pm' as HalfDaySlot],
    // 育嬰留停專用（其他假別不使用；leaveType 切換時清空並開關 validator）
    childBirthDate:          ['' as string],
    continueInsurance:       [false as boolean],
    agentUserId:             [null as string | null],   // 職務代理人（記錄 + 通知，不參與簽核）
    // 年假(特休假)不必填，其餘假別必填（validator 於 applyReasonValidator 開關）
    reason:                  [''],
  });

  /** 將小時數轉為 HH:mm（9.5 → 09:30） */
  formatHour(h: number): string {
    return `${String(Math.floor(h)).padStart(2, '0')}:${h % 1 ? '30' : '00'}`;
  }

  /** 當前選擇的假別 */
  get selectedLeaveType(): LeaveType {
    return this.form.get('leaveType')?.value as LeaveType || 'annual';
  }

  /** 半天模式「上午」開始時段的下拉標籤（一律自 09:00 起） */
  get amSlotLabel(): string {
    return `上午（從 ${String(halfDayAmStartHour(this.selectedLeaveType)).padStart(2, '0')}:00）`;
  }

  /** 半天模式「上午」結束時段的下拉標籤（一律至 13:00） */
  get amEndSlotLabel(): string {
    return `上午（至 ${String(halfDayAmEndHour(this.selectedLeaveType)).padStart(2, '0')}:00）`;
  }

  /** 當前假別的時間單位 */
  get selectedUnit(): 'hour' | 'half_day' | 'day' {
    return this.leaveTimeUnit[this.selectedLeaveType];
  }

  /** 當前選擇的喪假關係 */
  get selectedBereavementRelationship(): BereavementRelationship | null {
    const v = this.form.get('bereavementRelationship')?.value;
    return v ? v as BereavementRelationship : null;
  }

  /** 當前假別的天數上限 */
  get currentDaysLimit(): number | null {
    const type = this.selectedLeaveType;
    if (type === 'bereavement') {
      const rel = this.selectedBereavementRelationship;
      return rel ? this.bereavementDays[rel] ?? null : null;
    }
    return this.leaveTypeDaysLimit[type] ?? null;
  }

  /** 產假自動計算的結束日（start + 55 天） */
  get maternityEndDate(): string | null {
    if (this.selectedLeaveType !== 'maternity') return null;
    const start = this.form.get('startDate')?.value;
    if (!start) return null;
    const d = new Date(start);
    if (isNaN(d.getTime())) return null;
    d.setDate(d.getDate() + 55);
    return this._formatDate(d);
  }

  /** 根據當前表單狀態計算時數 */
  get calculatedHours(): number {
    const type = this.selectedLeaveType;
    const unit = this.selectedUnit;

    const wd = this.workingDaysResult();

    // 產假：區間固定 56 個日曆天（起始日 +55），時數只計其中工作日
    if (type === 'maternity') {
      if (!this.form.get('startDate')?.value) return 0;
      return wd ? wd.workingDays * 8 : 0;
    }

    // 工作日型假別：若已取得扣假日後的請假日清單，改以工作日計算（排除國定假日與六日）
    if (wd && WORKING_DAY_LEAVE_TYPES.includes(type)) {
      return unit === 'hour' ? this.computeHourUnitHours(wd) : this.computeWorkingDayHours(wd);
    }

    if (unit === 'hour') {
      const sDate = this.form.get('startDate')?.value;
      const eDate = this.form.get('endDate')?.value;
      const sHour = this.form.get('startHour')?.value;
      const eHour = this.form.get('endHour')?.value;
      if (!sDate || !eDate || sHour === null || sHour === undefined || eHour === null || eHour === undefined) return 0;
      const startD = this._parseDate(sDate);
      const endD = this._parseDate(eDate);
      if (!startD || !endD) return 0;
      const startMs = startD.getTime() + sHour * 3600_000;
      const endMs = endD.getTime() + eHour * 3600_000;
      const diff = endMs - startMs;
      if (diff <= 0) return 0;
      return diff / 3600_000;
    }

    if (unit === 'day') {
      const s = this.form.get('startDate')?.value;
      const e = this.form.get('endDate')?.value;
      if (!s || !e) return 0;
      const startD = this._parseDate(s);
      const endD = this._parseDate(e);
      if (!startD || !endD) return 0;
      const days = Math.floor((endD.getTime() - startD.getTime()) / (1000 * 60 * 60 * 24)) + 1;
      return days > 0 ? days * 8 : 0;
    }

    // half_day
    const s = this.form.get('startDate')?.value;
    const e = this.form.get('endDate')?.value;
    if (!s || !e) return 0;
    const startD = this._parseDate(s);
    const endD = this._parseDate(e);
    if (!startD || !endD) return 0;
    const startSlot = this.form.get('startSlot')?.value as HalfDaySlot;
    const endSlot = this.form.get('endSlot')?.value as HalfDaySlot;

    if (startD.getTime() === endD.getTime()) {
      if (startSlot === 'am' && endSlot === 'am') return 4;
      if (startSlot === 'am' && endSlot === 'pm') return 8;
      if (startSlot === 'pm' && endSlot === 'pm') return 4;
      return 0; // pm → am 單日無效
    }
    if (endD.getTime() < startD.getTime()) return 0;

    const startHrs = startSlot === 'am' ? 8 : 4;
    const endHrs = endSlot === 'pm' ? 8 : 4;
    const daysBetween = Math.floor((endD.getTime() - startD.getTime()) / (1000 * 60 * 60 * 24)) - 1;
    return startHrs + Math.max(0, daysBetween) * 8 + endHrs;
  }

  /** 時數顯示（依單位） */
  get calculatedDisplay(): string {
    const h = this.calculatedHours;
    if (h <= 0) return '—';
    const unit = this.selectedUnit;
    if (unit === 'hour') return `${h} 小時`;
    const days = Math.round((h / 8) * 10) / 10;
    return `${days} 天`;
  }

  /** 是否為「結束早於開始」的非法時間範圍（用於顯示錯誤訊息） */
  get isTimeRangeInvalid(): boolean {
    const type = this.selectedLeaveType;
    if (type === 'maternity') return false; // 產假由系統自動計算結束日

    const unit = this.selectedUnit;
    const sDate = this.form.get('startDate')?.value;
    const eDate = this.form.get('endDate')?.value;
    if (!sDate || !eDate) return false; // 尚未輸入完整
    const startD = this._parseDate(sDate);
    const endD = this._parseDate(eDate);
    if (!startD || !endD) return false;

    if (unit === 'hour') {
      const sHour = this.form.get('startHour')?.value ?? 0;
      const eHour = this.form.get('endHour')?.value ?? 0;
      return (endD.getTime() + eHour * 3600_000) <= (startD.getTime() + sHour * 3600_000);
    }
    if (unit === 'day') {
      return endD.getTime() < startD.getTime();
    }
    // half_day
    if (endD.getTime() < startD.getTime()) return true;
    if (endD.getTime() === startD.getTime()) {
      // 同日且 pm → am
      const s = this.form.get('startSlot')?.value as HalfDaySlot;
      const e = this.form.get('endSlot')?.value as HalfDaySlot;
      return s === 'pm' && e === 'am';
    }
    return false;
  }

  // ── 指定審核者 ───────────────────────────────────────

  /** picker change 事件：每次使用者操作時更新最新 payload */
  onPickerChange(payload: DesignatedReviewerPayload[]) {
    this._pickerPayload = payload;
  }

  /** picker 回報被抑制（部門最高層級 → 自動略過）的指定步驟 */
  onSuppressedSteps(stepOrders: number[]) {
    this._suppressedSteps = stepOrders;
  }

  getUserName(userId: string | null): string {
    if (!userId) return '—';
    return this.allUsers.find(u => u.id === userId)?.name ?? userId;
  }

  /** 職務代理人候選清單（在職者） */
  get agentCandidates(): UserLookup[] {
    return this.allUsers.filter(u => u.status === 'active');
  }

  /** 取得簽核狀態標籤（安全索引） */
  getStatusLabel(status: string | undefined | null): string {
    if (!status) return '';
    return (APPROVAL_STATUS_LABELS as Record<string, string>)[status] ?? status;
  }

  /** 取得喪假關係標籤（安全索引） */
  getBereavementLabel(rel: string | undefined | null): string {
    if (!rel) return '';
    return (BEREAVEMENT_RELATIONSHIP_LABELS as Record<string, string>)[rel] ?? rel;
  }

  ngOnInit() {
    this.loadAnnualQuota();
    this.loadSeniorExecEligibility();
    // 預載歲時祭儀假額度以判斷使用者是否為原住民身份（用於下拉過濾）
    this.loadCeremonialQuota();
    // 預載生理假配額以判斷使用者是否為女性身份（用於下拉過濾）
    this.loadMenstrualQuota();
    // 預載育嬰留停配額以判斷在職是否滿 6 個月（用於下拉過濾）
    this.loadParentalQuota();

    // 監聽假別變化（載入既有資料期間跳過，避免 patch / disable 觸發的 valueChanges 把日期清掉）
    this.form.get('leaveType')?.valueChanges.subscribe(type => {
      if (this.isLoadingExisting) return;
      this.onLeaveTypeChange(type as LeaveType);
    });
    // 監聽喪假親屬關係變化（同樣跳過載入期間，由 applyLeaveTypeOnLoad 統一處理）
    this.form.get('bereavementRelationship')?.valueChanges.subscribe(rel => {
      if (this.isLoadingExisting) return;
      if (this.selectedLeaveType === 'bereavement' && rel) {
        this.loadBereavementQuota(rel);
      } else {
        this.bereavementQuota.set(null);
      }
    });

    // 育嬰留停(單日)：一次申請一日，endDate 永遠跟隨 startDate（後端亦強制 EndDate = StartDate）
    this.form.get('startDate')?.valueChanges.subscribe(v => {
      if (this.isLoadingExisting) return;
      if (this.selectedLeaveType !== 'parental_leave_daily') return;
      if (this.form.get('endDate')?.value !== v) {
        this.form.patchValue({endDate: v}, {emitEvent: false});
        this.refreshWorkingDays();
      }
    });

    // 監聽子女出生日期變化 → 重載該名子女的育嬰留停額度（730 天以子女為分組鍵）
    this.form.get('childBirthDate')?.valueChanges.subscribe(() => {
      if (this.isLoadingExisting) return;
      if (this.isParentalType(this.selectedLeaveType)) this.loadParentalQuota();
    });

    // 監聽起迄日 / 半天時段變化 → 重新查詢扣除假日後的請假日清單
    for (const ctrl of ['startDate', 'endDate', 'startSlot', 'endSlot']) {
      this.form.get(ctrl)?.valueChanges.subscribe(() => {
        if (this.isLoadingExisting) return;
        this.refreshWorkingDays();
      });
    }

    // 高階主管假額度依「起始日所屬年度」計算 → 起始日跨年時重載額度（同年度不重打 API）
    this.form.get('startDate')?.valueChanges.subscribe(() => {
      if (this.isLoadingExisting) return;
      if (this.selectedLeaveType !== 'senior_executive') return;
      const year = this.startDateYear;
      if (year !== null && year !== this.seniorExecQuota()?.year) this.loadSeniorExecQuota();
    });

    // 職務代理人下拉需要全體使用者清單（免 users:read，用輕量 lookup），與指定審核者共用
    this.userSvc.getLookup().subscribe({ next: users => { this.allUsers = users; this.cdr.markForCheck(); } });

    // 檢查簽核流程是否有「申請人指定審核」步驟（呼叫輕量端點，免 approvals:read 權限）
    this.approvalSvc.getActiveByType('leave').subscribe(flow => {
      const designated = (flow?.steps ?? []).filter(s => s.useApplicantDesignated);
      this.hasDesignatedStep = designated.length > 0;
      this.designatedSteps = designated;

      if (this.hasDesignatedStep) {
        this.jobTitleSvc.getLookup().subscribe({ next: jts => { this.jobTitles = jts; this.cdr.markForCheck(); } });
        if (designated.some(s => s.designatedRequiresDepartment)) {
          this.deptSvc.getAll().subscribe({ next: d => { this.departments = d; this.cdr.markForCheck(); } });
        }
      }
      this.cdr.markForCheck();
    });

    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      const date = this.route.snapshot.queryParamMap.get('date') ?? '';
      if (/^\d{4}-\d{2}-\d{2}$/.test(date) && date >= this.minDate && date <= this.maxDate) {
        this.prefillDate = date;
        this.form.patchValue({startDate: date, endDate: date});   // 觸發 valueChanges → 查請假日清單
      }
    }
    if (id) {
      this.isEdit    = true;
      this.requestId = +id;
      this.service.getById(this.requestId).subscribe(r => {
        if (!r) return;
        this.approvalStatus = r.approvalStatus;
        this.requestNo      = r.requestNo ?? '';
        this.disasterAdjustedHours = r.disasterAdjustedHours ?? 0;
        this._leaveEndDate = r.endDate;
        this.isDraft    = r.approvalStatus === 'draft';
        this.isReturned = r.approvalStatus === 'returned';
        this.isReadOnly = r.approvalStatus !== 'draft' && r.approvalStatus !== 'returned';

        this.isLoadingExisting = true;
        try {
          // 依單位回填對應欄位
          const unit = LEAVE_TIME_UNIT[r.leaveType];
          const baseValues = {
            leaveType:               r.leaveType,
            bereavementRelationship: r.bereavementRelationship ?? '',
            childBirthDate:          r.childBirthDate ? r.childBirthDate.slice(0, 10) : '',
            continueInsurance:       r.continueInsurance ?? false,
            agentUserId:             r.agentUserId ?? null,
            reason:                  r.reason,
          };
          if (unit === 'hour') {
            const startParts = this._splitDateHour(r.startDate);
            const endParts = this._splitDateHour(r.endDate);
            this.form.patchValue({
              ...baseValues,
              startDate: startParts.date,
              endDate:   endParts.date,
              startHour: startParts.hour,
              endHour:   endParts.hour,
            });
          } else if (r.leaveType === 'maternity') {
            this.form.patchValue({
              ...baseValues,
              startDate: this._toDateString(r.startDate),
            });
          } else if (unit === 'day') {
            this.form.patchValue({
              ...baseValues,
              startDate: this._toDateString(r.startDate),
              endDate:   this._toDateString(r.endDate),
            });
          } else {
            // half_day：從 hours 反推 slots
            const slots = this._inferHalfDaySlots(r.startDate, r.endDate, r.hours);
            this.form.patchValue({
              ...baseValues,
              startDate: this._toDateString(r.startDate),
              endDate:   this._toDateString(r.endDate),
              startSlot: slots.startSlot,
              endSlot:   slots.endSlot,
            });
          }

          // 回填指定審核者：唯讀模式與編輯模式皆由 pickerInitial 傳給 picker
          if (r.designatedReviewers?.length) {
            this.pickerInitial = r.designatedReviewers;
            this.readonlyDesignatedReviewers = r.designatedReviewers;
          }
          if (this.isReadOnly) this.form.disable();
        } finally {
          this.isLoadingExisting = false;
        }

        // 取代被 guard 跳過的 valueChanges 副作用：手動套用驗證規則與配額載入
        this.applyLeaveTypeOnLoad(r.leaveType, r.bereavementRelationship);

        // 非草稿時載入簽核流程
        if (r.approvalStatus !== 'draft') {
          this.taskSvc.getById(this.requestId, 'leave').subscribe({
            next: task => {
              this.approvalFlow = task.flow ?? null;
              this.approvalRecords = task.approvalRecords ?? [];
              this.taskCurrentStepOrder = task.currentStepOrder;
              this.taskStatus = task.status;
              this.stepReviewers = task.stepReviewers ?? [];
              this.cdr.markForCheck();
            },
          });
        }
      });
    }
  }

  /** 假別變化時的處理 */
  private onLeaveTypeChange(type: LeaveType) {
    // 切換時清空共用日期欄位，避免前一模式的殘留值
    this.form.patchValue({startDate: this.prefillDate, endDate: this.prefillDate}, {emitEvent: false});
    this.workingDaysResult.set(null); // 日期已清空，重置請假日清單
    if (this.prefillDate) this.refreshWorkingDays();

    // 喪假：bereavementRelationship 必填
    if (type === 'bereavement') {
      this.form.get('bereavementRelationship')?.setValidators(Validators.required);
    } else {
      this.form.get('bereavementRelationship')?.clearValidators();
      this.form.get('bereavementRelationship')?.setValue('', {emitEvent: false});
      this.bereavementQuota.set(null);
    }
    this.form.get('bereavementRelationship')?.updateValueAndValidity({emitEvent: false});

    // 育嬰留停：childBirthDate 必填
    if (this.isParentalType(type)) {
      this.form.get('childBirthDate')?.setValidators(Validators.required);
    } else {
      this.form.get('childBirthDate')?.clearValidators();
      this.form.get('childBirthDate')?.setValue('', {emitEvent: false});
      this.form.get('continueInsurance')?.setValue(false, {emitEvent: false});
      // 刻意不清空 parentalQuota：isParentalEligible() 以它判斷「育嬰假」下拉群組是否顯示，
      // 清成 null 會讓選過育嬰假再切回其他假別後，整組選項從下拉消失且無法復原。
      // 比照 menstrualQuota / ceremonialQuota（ngOnInit 預載後不重置）的作法。
    }
    this.form.get('childBirthDate')?.updateValueAndValidity({emitEvent: false});

    // 請假原因：年假(特休假)非必填
    this.applyReasonValidator(type);

    // 依假別載入對應配額
    if (type === 'annual') this.loadAnnualQuota();
    if (type === 'compensatory') this.loadCompensatoryHours();
    if (type === 'ceremonial_festival') this.loadCeremonialQuota();
    if (type === 'marriage') this.loadMarriageQuota();
    if (type === 'maternity') this.loadMaternityStatus();
    if (type === 'menstrual') this.loadMenstrualQuota();
    if (type === 'senior_executive') this.loadSeniorExecQuota();
    if (this.isParentalType(type)) this.loadParentalQuota();
  }

  /** 是否為育嬰留停假別（長期留停 + 彈性單日） */
  isParentalType(type: LeaveType): boolean {
    return type === 'parental_leave' || type === 'parental_leave_daily';
  }

  /** 請假原因是否必填（年假(特休假)免填，其餘假別必填） */
  isReasonRequired(type: LeaveType = this.selectedLeaveType): boolean {
    return type !== 'annual';
  }

  /** 依假別開關「請假原因」的必填驗證 */
  private applyReasonValidator(type: LeaveType) {
    const ctrl = this.form.get('reason');
    if (this.isReasonRequired(type)) ctrl?.setValidators(Validators.required);
    else                             ctrl?.clearValidators();
    ctrl?.updateValueAndValidity({emitEvent: false});
  }

  /** 載入既有資料時手動套用 leaveType 對應的驗證規則與配額載入（取代被 guard 跳過的 valueChanges 副作用） */
  private applyLeaveTypeOnLoad(type: LeaveType, bereavementRel?: string | null) {
    if (type === 'bereavement') {
      this.form.get('bereavementRelationship')?.setValidators(Validators.required);
      this.form.get('bereavementRelationship')?.updateValueAndValidity({emitEvent: false});
      if (bereavementRel) this.loadBereavementQuota(bereavementRel);
    }
    if (type === 'annual') this.loadAnnualQuota();
    if (type === 'compensatory') this.loadCompensatoryHours();
    if (type === 'ceremonial_festival') this.loadCeremonialQuota();
    if (type === 'marriage') this.loadMarriageQuota();
    if (type === 'maternity') this.loadMaternityStatus();
    if (type === 'menstrual') this.loadMenstrualQuota();
    if (type === 'senior_executive') this.loadSeniorExecQuota();
    if (this.isParentalType(type)) {
      this.form.get('childBirthDate')?.setValidators(Validators.required);
      this.form.get('childBirthDate')?.updateValueAndValidity({emitEvent: false});
      this.loadParentalQuota();
    }
    this.applyReasonValidator(type);
    // 回填既有起迄日後，重新計算扣除假日的請假日清單
    this.refreshWorkingDays();
  }

  /**
   * 重新查詢「扣除國定假日與六日後的實際請假日清單」。
   * 工作日型假別（day / half_day / hour 三種單位）皆需要；歲時祭儀假為連續日曆天不查。
   * 產假的結束日不在表單裡（自動 = 起始日 +55 天），改用 maternityEndDate 當區間終點。
   */
  private refreshWorkingDays() {
    const type = this.selectedLeaveType;
    if (!WORKING_DAY_LEAVE_TYPES.includes(type)) {
      this.workingDaysResult.set(null);
      return;
    }
    const start = this.form.get('startDate')?.value;
    const end   = type === 'maternity' ? this.maternityEndDate : this.form.get('endDate')?.value;
    if (!start || !end || new Date(end) < new Date(start)) {
      this.workingDaysResult.set(null);
      return;
    }
    this.service.getWorkingDays(start, end, type).subscribe({
      next: res => { this.workingDaysResult.set(res); this.cdr.markForCheck(); },
      error: () => { this.workingDaysResult.set(null); },
    });
  }

  /**
   * 工作日型 hour 假別（事假 / 家庭照顧假 / 病假 / 產檢假 / 陪產假）：逐日累加，只算工作日。
   * 每日時數走 _hourLeaveHours（新制扣除午休、單日上限 8 小時；舊制單不扣）；
   * 同日 → startHour ~ endHour；
   * 跨日 → 首日 startHour ~ 下班 + 中間工作日各 8 小時 + 末日 上班 ~ endHour，
   *   上下班時刻由 working-days 端點依起始日帶回（新舊制不同）；
   * 落在假日的日期一律 0，且不把時段挪到相鄰工作日。
   * 須與後端 LeaveDayExpander.ExpandHourUnit 保持同步。
   */
  private computeHourUnitHours(res: WorkingDaysResult): number {
    const sDate = this.form.get('startDate')?.value;
    const eDate = this.form.get('endDate')?.value;
    const sHour = this.form.get('startHour')?.value;
    const eHour = this.form.get('endHour')?.value;
    if (!sDate || !eDate || sHour === null || sHour === undefined || eHour === null || eHour === undefined) return 0;

    const workingSet = new Set(res.workingDates.map(d => d.slice(0, 10)));
    if (sDate === eDate) {
      return workingSet.has(sDate) ? this._hourLeaveHours(res, sHour, eHour) : 0;
    }

    let total = 0;
    for (const d of workingSet) {
      if (d === sDate)      total += Math.min(this._hourLeaveHours(res, sHour, res.workdayEndHour), 8);
      else if (d === eDate) total += Math.min(this._hourLeaveHours(res, res.workdayStartHour, eHour), 8);
      else                  total += 8;
    }
    return total;
  }

  /** 單日小時假時數，須與後端 WorkdaySchedule.HourLeaveHours 同步 */
  private _hourLeaveHours(res: WorkingDaysResult, from: number, to: number): number {
    if (to <= from) return 0;
    if (res.lunchStartHour === null || res.lunchEndHour === null) return to - from;
    const lunch = Math.max(0, Math.min(to, res.lunchEndHour) - Math.max(from, res.lunchStartHour));
    return Math.min(to - from - lunch, 8);
  }

  /** 時數欄的午休說明（舊制單不扣午休，不顯示） */
  get lunchNote(): string {
    const wd = this.workingDaysResult();
    if (!wd || wd.lunchStartHour === null || wd.lunchEndHour === null) return '';
    return `，午休 ${this.formatHour(wd.lunchStartHour)}–${this.formatHour(wd.lunchEndHour)} 不計入`;
  }

  /**
   * 工作日型 day / half_day 假別：以扣除假日後的請假日清單計算時數。
   * day → 工作日數 × 8；half_day → 首/末工作日套用上午/下午時段，中間整天 8 小時。
   */
  private computeWorkingDayHours(res: WorkingDaysResult): number {
    const dates = res.workingDates;
    if (dates.length === 0) return 0;
    if (this.selectedUnit === 'day') return dates.length * 8;

    // half_day
    const startSlot = this.form.get('startSlot')?.value as HalfDaySlot;
    const endSlot   = this.form.get('endSlot')?.value as HalfDaySlot;
    if (dates.length === 1) {
      if (startSlot === 'am' && endSlot === 'am') return 4;
      if (startSlot === 'am' && endSlot === 'pm') return 8;
      if (startSlot === 'pm' && endSlot === 'pm') return 4;
      return 0; // pm → am 單日無效
    }
    const startHrs = startSlot === 'am' ? 8 : 4;
    const endHrs   = endSlot   === 'pm' ? 8 : 4;
    return startHrs + (dates.length - 2) * 8 + endHrs;
  }

  /** 補休時數是否足夠 */
  get isCompensatoryExceeded(): boolean {
    if (this.selectedLeaveType !== 'compensatory') return false;
    const hours = this.compensatoryHours();
    if (!hours) return false;
    return this.calculatedHours > hours.availableHours;
  }

  /**
   * 申請人是否為原住民身份（用於下拉選單過濾歲時祭儀假選項）
   * - Superadmin 一律通過（可代任何員工建立）
   * - 否則依 ceremonialQuota.isIndigenous 判斷
   * - 尚未載入時預設 false（保守：先不顯示，載入後再揭露）
   */
  readonly isIndigenousUser = computed<boolean>(() => {
    if (this.auth.isSuperAdmin()) return true;
    return this.ceremonialQuota()?.isIndigenous === true;
  });

  /** 歲時祭儀假：申請人非原住民則不可申請 */
  get isCeremonialNotAllowed(): boolean {
    if (this.selectedLeaveType !== 'ceremonial_festival') return false;
    const q = this.ceremonialQuota();
    return q !== null && !q.isIndigenous;
  }

  /**
   * 申請人是否為女性（用於下拉選單過濾生理假選項）
   * - Superadmin 一律通過（可代任何員工建立）
   * - 否則依 menstrualQuota.isFemale 判斷
   * - 尚未載入時預設 false（保守：先不顯示，載入後再揭露）
   */
  readonly isFemaleEmployee = computed<boolean>(() => {
    if (this.auth.isSuperAdmin()) return true;
    return this.menstrualQuota()?.isFemale === true;
  });

  /** 生理假：申請人非女性則不可申請 */
  get isMenstrualNotAllowed(): boolean {
    if (this.selectedLeaveType !== 'menstrual') return false;
    const q = this.menstrualQuota();
    return q !== null && !q.isFemale;
  }

  /** 生理假：是否超過當月上限（1 天）或全年上限（12 天） */
  get isMenstrualExceeded(): boolean {
    if (this.selectedLeaveType !== 'menstrual') return false;
    const q = this.menstrualQuota();
    if (!q || !q.isFemale) return false;
    const requestDays = this.calculatedHours / 8;
    return requestDays > q.monthlyAvailableDays || requestDays > q.annualAvailableDays;
  }

  /** 產假：已有活躍申請則不可再送 */
  get isMaternityBlocked(): boolean {
    if (this.selectedLeaveType !== 'maternity') return false;
    const status = this.maternityStatus();
    if (!status?.hasActiveRequest) return false;
    // 編輯自己的活躍產假不阻擋
    return !this.isEdit || status.activeRequestId !== this.requestId;
  }

  /** 高階主管假：非協理以上不可申請 */
  get isSeniorExecBlocked(): boolean {
    return this.selectedLeaveType === 'senior_executive' && !this.isSeniorExecutive();
  }

  /** 高階主管假：是否超過該年度 24 天額度 */
  get isSeniorExecExceeded(): boolean {
    if (this.selectedLeaveType !== 'senior_executive') return false;
    const q = this.seniorExecQuota();
    if (!q || !q.isEligible) return false;
    const requestDays = this.calculatedHours / 8;
    return requestDays > q.availableDays;
  }

  /** 婚假：是否已超過上限 */
  get isMarriageExceeded(): boolean {
    if (this.selectedLeaveType !== 'marriage') return false;
    const q = this.marriageQuota();
    if (!q) return false;
    const requestDays = this.calculatedHours / 8;
    return requestDays > q.remainingDays;
  }

  /** 喪假：是否已超過親屬上限 */
  get isBereavementExceeded(): boolean {
    if (this.selectedLeaveType !== 'bereavement') return false;
    const q = this.bereavementQuota();
    if (!q) return false;
    const requestDays = this.calculatedHours / 8;
    return requestDays > q.remainingDays;
  }

  /** 可否銷假：已核准且假期尚未結束（後端 LoadRevocableLeaveAsync 有相同守門） */
  get canRevoke(): boolean {
    return this.isEdit
        && this.approvalStatus === 'approved'
        && this.auth.hasPermission('leave-requests:write')
        // 育嬰留職停薪（長期）暫不開放銷假，理由見 leave-request-list.canRevoke()
        && this.selectedLeaveType !== 'parental_leave'
        && this._leaveEndDate != null
        && new Date(this._leaveEndDate).getTime() >= Date.now();
  }
  private _leaveEndDate: string | null = null;

  /** 表單整體是否可送出 */
  get canSubmit(): boolean {
    if (this.form.invalid || this.isReadOnly) return false;
    if (this.isTimeRangeInvalid) return false;
    if (this.calculatedHours <= 0) return false;
    if (this.isCompensatoryExceeded) return false;
    if (this.isCeremonialNotAllowed) return false;
    if (this.isMaternityBlocked) return false;
    if (this.isSeniorExecBlocked) return false;
    if (this.isSeniorExecExceeded) return false;
    if (this.isMarriageExceeded) return false;
    if (this.isBereavementExceeded) return false;
    if (this.isMenstrualNotAllowed) return false;
    if (this.isMenstrualExceeded) return false;
    if (this.isParentalChildTooOld) return false;
    if (this.isParentalExceeded) return false;
    if (this.isParentalDailyExceeded) return false;
    return true;
  }

  /**
   * 表單內按 Enter 不送出（textarea 換行不受影響）。
   * 否則任一 input 的 Enter 都會觸發 ngSubmit，直接建草稿並跳回列表。
   */
  onEnterKey(event: Event) {
    const tag = (event.target as HTMLElement)?.tagName;
    if (tag !== 'TEXTAREA') event.preventDefault();
  }

  /** 儲存（草稿或更新，不改變狀態） */
  save() {
    if (this.saving()) return;
    if (this.calculatedHours <= 0 || this.form.invalid || this.isReadOnly) return;
    // 後端 CreateAsync / UpdateAsync 已擋；前端保險擋一次避免空跑
    if (this.isCeremonialNotAllowed) {
      this.errorMsg.set('僅原住民身份之員工可申請歲時祭儀假。');
      return;
    }
    if (this.isMenstrualNotAllowed) {
      this.errorMsg.set('僅女性員工可申請生理假。');
      return;
    }
    const payload = this._buildPayload();
    if (!payload) return;
    // 判斷依據是「後端已有這張單」，不是路由模式：create 成功後重送必須走 update
    const obs = this.requestId
      ? this.service.update(this.requestId, payload)
      : this.service.create(payload);
    this.errorMsg.set('');
    this.saving.set(true);
    obs.subscribe({
      next: saved => {
        this.requestId = saved.id;
        this.router.navigate(['/admin/leave-requests']);
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.errorMsg.set(err.error?.message || '儲存失敗，請稍後再試。');
      },
    });
  }

  /** 送出申請（先儲存再將狀態改為 pending） */
  submitForApproval() {
    if (this.saving()) return;
    if (!this.canSubmit) return;
    if (this.isCompensatoryExceeded) {
      const hours = this.compensatoryHours()!;
      this.errorMsg.set(`補休時數不足。申請 ${this.calculatedHours} 小時，可用 ${hours.availableHours} 小時。`);
      return;
    }
    if (this.isCeremonialNotAllowed) {
      this.errorMsg.set('僅原住民身份之員工可申請歲時祭儀假。');
      return;
    }
    if (this.isMaternityBlocked) {
      this.errorMsg.set('已有未完成或進行中的產假申請，產假需一次請完。');
      return;
    }
    if (this.isSeniorExecBlocked) {
      this.errorMsg.set('高階主管假僅限協理（含）以上職級申請。');
      return;
    }
    if (this.isSeniorExecExceeded) {
      const q = this.seniorExecQuota()!;
      this.errorMsg.set(`高階主管假額度不足。每年上限 ${q.totalDays} 天，已使用 ${q.usedDays} 天，可用 ${q.availableDays} 天。`);
      return;
    }
    if (this.isMenstrualNotAllowed) {
      this.errorMsg.set('僅女性員工可申請生理假。');
      return;
    }
    if (this.isMenstrualExceeded) {
      this.errorMsg.set('生理假超過上限（每月 1 天、全年 12 天）。');
      return;
    }
    // 流程含「申請人指定審核」步驟時，每個 designated step 至少需要 1 位指定審核者（被抑制者除外）
    if (this.hasDesignatedStep) {
      for (const step of this.designatedSteps) {
        if (this._suppressedSteps.includes(step.stepOrder)) continue;
        const hasForStep = this._pickerPayload.some(p => p.approvalStepOrder === step.stepOrder);
        if (!hasForStep) {
          this.errorMsg.set(`此簽核流程的步驟 ${step.stepOrder} 包含申請人指定審核，請新增至少 1 位審核者。`);
          return;
        }
      }
    }
    const payload = this._buildPayload();
    if (!payload) return;
    const save$ = this.requestId
      ? this.service.update(this.requestId, payload)
      : this.service.create(payload);
    this.errorMsg.set('');
    this.saving.set(true);
    save$.subscribe({
      next: saved => {
        // 草稿已建立 → 記住 ID，後續重送走 update，避免同一筆申請被建成兩張單
        this.requestId = saved.id;
        this.service.submit(saved.id).subscribe({
          next: () => this.router.navigate(['/admin/leave-requests']),
          error: (err: HttpErrorResponse) => {
            this.saving.set(false);
            this.errorMsg.set(
              (err.error?.message || '送出失敗，請稍後再試。') + '（草稿已保留，修正後可直接再送出）');
          },
        });
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.errorMsg.set(err.error?.message || '儲存失敗，請稍後再試。');
      },
    });
  }

  // ── Quota loaders ────────────────────────────────────

  private loadCompensatoryHours() {
    this.compensatoryLoading.set(true);
    this.service.getCompensatoryHours().subscribe({
      next: data => { this.compensatoryHours.set(data); this.compensatoryLoading.set(false); },
      error: () => this.compensatoryLoading.set(false),
    });
  }

  private loadAnnualQuota() {
    this.annualQuotaLoading.set(true);
    this.service.getAnnualQuota().subscribe({
      next: data => { this.annualQuota.set(data); this.annualQuotaLoading.set(false); },
      error: () => this.annualQuotaLoading.set(false),
    });
  }

  private loadCeremonialQuota() {
    this.ceremonialLoading.set(true);
    this.service.getCeremonialQuota().subscribe({
      next: data => { this.ceremonialQuota.set(data); this.ceremonialLoading.set(false); },
      error: () => this.ceremonialLoading.set(false),
    });
  }

  private loadMarriageQuota() {
    this.service.getMarriageQuota().subscribe({
      next: data => this.marriageQuota.set(data),
    });
  }

  private loadMaternityStatus() {
    this.service.getMaternityStatus().subscribe({
      next: data => this.maternityStatus.set(data),
    });
  }

  /**
   * 載入高階主管假額度：以請假起始日所屬曆年為基準（未填起始日則由後端預設當年度），
   * 與後端 ValidateLeaveQuotaAsync 的 item.StartDate.Year 同一口徑。
   */
  private loadSeniorExecQuota() {
    this.seniorExecQuotaLoading.set(true);
    this.service.getSeniorExecutiveQuota(this.startDateYear ?? undefined).subscribe({
      next: data => { this.seniorExecQuota.set(data); this.seniorExecQuotaLoading.set(false); this.cdr.markForCheck(); },
      error: () => this.seniorExecQuotaLoading.set(false),
    });
  }

  /** 表單起始日所屬曆年（未填或格式不符則為 null） */
  private get startDateYear(): number | null {
    const s = this.form.get('startDate')?.value as string | null;
    const year = s ? Number(s.slice(0, 4)) : NaN;
    return Number.isInteger(year) && year >= 2000 && year <= 2100 ? year : null;
  }

  /**
   * 載入育嬰留停配額。
   * 帶 childBirthDate 才算得出「該名子女」的 730 天總額度與 3 歲資格；
   * 未帶時仍會回傳資格判定與彈性單日的年度 30 日額度（下拉過濾靠 isEligible）。
   */
  private loadParentalQuota() {
    const childBirthDate = (this.form.get('childBirthDate')?.value as string) || undefined;
    this.parentalQuotaLoading.set(true);
    this.service.getParentalQuota(childBirthDate).subscribe({
      next: data => { this.parentalQuota.set(data); this.parentalQuotaLoading.set(false); this.cdr.markForCheck(); },
      error: () => this.parentalQuotaLoading.set(false),
    });
  }

  private loadBereavementQuota(relationship: string) {
    this.service.getBereavementQuota(relationship).subscribe({
      next: data => this.bereavementQuota.set(data),
    });
  }

  private loadSeniorExecEligibility() {
    this.service.getSeniorExecutiveEligibility().subscribe({
      next: data => this.seniorExecEligibility.set(data),
    });
  }

  private loadMenstrualQuota() {
    this.service.getMenstrualQuota().subscribe({
      next: data => this.menstrualQuota.set(data),
    });
  }

  // ── Payload builder ──────────────────────────────────

  private _buildPayload() {
    const v = this.form.value;
    const type = v.leaveType as LeaveType;
    const unit = LEAVE_TIME_UNIT[type];
    const reviewers = this._pickerPayload;

    let startDateStr = '';
    let endDateStr = '';
    let hours = this.calculatedHours;

    if (type === 'maternity') {
      // 產假：只送起始日，後端自動填充 56 個日曆天並以其中工作日重算時數
      const s = v.startDate!;
      startDateStr = `${s}T00:00:00`;
      // 前端先計算 end 方便顯示，後端會覆寫
      const endD = this._parseDate(s)!;
      endD.setDate(endD.getDate() + 55);
      endDateStr = `${this._formatDate(endD)}T00:00:00`;
    } else if (unit === 'hour') {
      startDateStr = `${v.startDate}T${this.formatHour(v.startHour ?? 0)}:00`;
      endDateStr = `${v.endDate}T${this.formatHour(v.endHour ?? 0)}:00`;
    } else if (unit === 'day') {
      startDateStr = `${v.startDate}T00:00:00`;
      // 育嬰留停(單日)：一次申請一日，結束日恆等於起始日
      endDateStr = type === 'parental_leave_daily'
        ? `${v.startDate}T23:59:00`
        : `${v.endDate}T23:59:00`;
    } else {
      // half_day：將 slot 轉為代表性時間（上午 09:00–13:00、下午 13:00–17:00）
      const amStart = String(halfDayAmStartHour(type)).padStart(2, '0');
      const amEnd   = String(halfDayAmEndHour(type)).padStart(2, '0');
      const startHour = v.startSlot === 'am' ? `${amStart}:00:00` : '13:00:00';
      const endHour = v.endSlot === 'am' ? `${amEnd}:00:00` : '17:00:00';
      startDateStr = `${v.startDate}T${startHour}`;
      endDateStr = `${v.endDate}T${endHour}`;
    }

    return {
      leaveType:               type,
      bereavementRelationship: type === 'bereavement' ? v.bereavementRelationship || undefined : undefined,
      childBirthDate:          this.isParentalType(type) ? v.childBirthDate || undefined : undefined,
      continueInsurance:       this.isParentalType(type) ? !!v.continueInsurance : undefined,
      startDate:               startDateStr,
      endDate:                 endDateStr,
      hours,
      reason:                  v.reason!,
      agentUserId:             v.agentUserId || null,
      designatedReviewers:     reviewers.length > 0 ? reviewers : undefined,
    };
  }

  // ── Date helpers ─────────────────────────────────────

  /** 將日期轉為 datetime-local 輸入格式 yyyy-MM-ddTHH:mm（台北時區） */
  private _toDatetimeLocal(date: Date | string): string {
    const d = date instanceof Date ? date : new Date(date);
    if (isNaN(d.getTime())) return '';
    const parts = new Intl.DateTimeFormat('sv-SE', {
      timeZone: 'Asia/Taipei',
      year: 'numeric', month: '2-digit', day: '2-digit',
      hour: '2-digit', minute: '2-digit', hour12: false,
    }).formatToParts(d);
    const get = (type: string) => parts.find(p => p.type === type)?.value ?? '00';
    return `${get('year')}-${get('month')}-${get('day')}T${get('hour')}:${get('minute')}`;
  }

  /** 將日期轉為 yyyy-MM-dd（台北時區） */
  private _toDateString(date: Date | string): string {
    const d = date instanceof Date ? date : new Date(date);
    if (isNaN(d.getTime())) return '';
    const parts = new Intl.DateTimeFormat('sv-SE', {
      timeZone: 'Asia/Taipei',
      year: 'numeric', month: '2-digit', day: '2-digit',
    }).formatToParts(d);
    const get = (type: string) => parts.find(p => p.type === type)?.value ?? '00';
    return `${get('year')}-${get('month')}-${get('day')}`;
  }

  /** yyyy-MM-dd → 當天 00:00 Date（本地時區） */
  private _parseDate(s: string): Date | null {
    if (!s) return null;
    const m = s.match(/^(\d{4})-(\d{2})-(\d{2})/);
    if (!m) return null;
    return new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
  }

  /** Date → yyyy-MM-dd */
  private _formatDate(d: Date): string {
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, '0');
    const dd = String(d.getDate()).padStart(2, '0');
    return `${y}-${m}-${dd}`;
  }

  /** 將既有記錄的 date / datetime 拆成 (yyyy-MM-dd, hour；半點為 .5) 供 Hour 模式回填 */
  private _splitDateHour(date: Date | string): {date: string; hour: number} {
    const d = date instanceof Date ? date : new Date(date);
    if (isNaN(d.getTime())) return {date: '', hour: 0};
    const parts = new Intl.DateTimeFormat('sv-SE', {
      timeZone: 'Asia/Taipei',
      year: 'numeric', month: '2-digit', day: '2-digit',
      hour: '2-digit', minute: '2-digit', hour12: false,
    }).formatToParts(d);
    const get = (type: string) => parts.find(p => p.type === type)?.value ?? '00';
    return {
      date: `${get('year')}-${get('month')}-${get('day')}`,
      hour: Number(get('hour')) + (Number(get('minute')) >= 30 ? 0.5 : 0),
    };
  }

  /** 根據後端存的 startDate / endDate / hours 反推半天模式的 slots */
  private _inferHalfDaySlots(startDate: Date | string, endDate: Date | string, hours: number)
    : {startSlot: HalfDaySlot; endSlot: HalfDaySlot} {
    const startHour = new Date(startDate).getHours();
    const endHour = new Date(endDate).getHours();
    // 起 13:00＝下午開始；訖 13:00（2026-10-21 前的舊單為 12:00）皆為上午結束，故兩端界線不同
    const startSlot: HalfDaySlot = startHour >= LUNCH_END_HOUR ? 'pm' : 'am';
    const endSlot: HalfDaySlot = endHour <= LUNCH_END_HOUR ? 'am' : 'pm';
    return {startSlot, endSlot};
  }
}
