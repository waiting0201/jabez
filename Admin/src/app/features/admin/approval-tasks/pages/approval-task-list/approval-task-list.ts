import {Component, computed, effect, inject, signal} from '@angular/core';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {DatePipe} from '@angular/common';
import {toSignal, toObservable} from '@angular/core/rxjs-interop';
import {combineLatest, of} from 'rxjs';
import {switchMap} from 'rxjs/operators';
import {ToastrService} from 'ngx-toastr';
import * as XLSX from 'xlsx';
import {ApprovalTaskService, BatchApprovePending} from '../../services/approval-task.service';
import {
  TASK_STATUS_LABELS, TASK_STATUS_CLASSES,
  APPLICATION_TYPE_LABELS, APPLICATION_TYPE_CLASSES,
  PAYMENT_TYPE_LABELS, LEAVE_TYPE_LABELS,
  PAYMENT_STATE_LABELS, PAYMENT_STATE_CLASSES,
  PAYMENT_INSTALLMENT_STATUS_LABELS, PAYMENT_INSTALLMENT_STATUS_CLASSES,
  PaymentInstallmentStatus,
  ApprovalTask, ApprovalTaskApplicant, InstallmentDto,
} from '../../models/approval-task.model';
import {ApplicationType} from '../../../approvals/models/approval.model';
import {roundLabel} from '../../../advance-requests/models/advance-request.model';
import {PagedResult} from '../../../../../shared/models/paged-result.model';
import {AuthService, FINANCIAL_AND_ABOVE_DEPT_CODES} from '../../../../../core/auth/services/auth.service';

/**
 * 「總監室簽核」tab 的可見部門代碼：財務管理部 + 會計室（各含舊短碼與改制後英文全名）。
 * 須與後端 DepartmentCodes.DirectorPendingView 兩處同步；刻意不共用撥款寫入權的
 * FinanceStep（approval-task-review.ts 的 FINANCE_STEP_DEPT_CODES），會計室只有檢視權。
 * 資料範圍另由後端收斂：財務管理部看全部，會計室只看流程中含會計室關卡的單。
 */
const DIRECTOR_SCOPE_DEPT_CODES = new Set([
  'FIN', 'Financial Management Department',
  'AC', 'Accounting Department',
]);

/**
 * 簽核作業頁籤；director＝總監室簽核（範圍），其狀態另由 directorStatus 決定；
 * reviewed＝已簽核（流程中）：協理以上查看「我已核准、整張單仍在簽核中」的單（範圍，狀態固定 pending）
 */
type ApprovalTab = 'pending' | 'reviewed' | 'approved' | 'rejected' | 'returned' | 'director' | 'voided';

/** 「總監室簽核」頁籤內的四種狀態 */
type DirectorStatus = 'pending' | 'approved' | 'returned' | 'rejected';

/** 撥款 / 退款子篩選（''＝全部） */
type PaymentStatusFilter = '' | 'paid' | 'unpaid' | 'partial' | 'closed';

/**
 * URL 還原用白名單：詳情頁「返回列表」帶回的 query params 一律經此正規化，
 * 非法值退回預設，避免手改網址把 UI 帶進不存在的頁籤 / 篩選狀態。
 */
const APPROVAL_TABS: ApprovalTab[] = ['pending', 'reviewed', 'approved', 'rejected', 'returned', 'director', 'voided'];

/**
 * 「已簽核（流程中）」頁籤涵蓋的申請別 ＝ 業務管理選單「預審申請」到「出差預支沖銷申請」。
 * 須與後端 PaymentRequestReadService.ReviewedScopeAppTypes 同步。
 */
const REVIEWED_SCOPE_APP_TYPES: ApplicationType[] = [
  'pre_review', 'payment_request', 'advance', 'write_off', 'travel_payment', 'travel', 'travel_write_off',
];
const DIRECTOR_STATUSES: DirectorStatus[] = ['pending', 'approved', 'returned', 'rejected'];
const PAYMENT_STATUSES: PaymentStatusFilter[] = ['paid', 'unpaid', 'partial', 'closed'];
const ISO_DATE_RE = /^\d{4}-\d{2}-\d{2}$/;

/** 匯出 Excel 單次上限，須與後端 ApprovalTaskHandler.ExportMaxPageSize 同步 */
const EXPORT_MAX_ROWS = 5000;

/**
 * 預計撥款（「已核准」頁籤的兩欄 + Excel 匯出共用）：
 * - pending：尚未撥款（PaidAt 為空）的各期，依期別排序
 * - amount ：pending 各期金額合計（＝這張單還要撥多少）
 * - state  ：unscheduled＝已核准但財務尚未排定任何一期；done＝各期皆已撥款
 */
interface PaymentPlan {
  pending: InstallmentDto[];
  amount: number;
  state: 'pending' | 'unscheduled' | 'done';
}

@Component({
  selector: 'app-approval-task-list',
  templateUrl: './approval-task-list.html',
  imports: [RouterLink, DatePipe],
})
export class ApprovalTaskList {
  private service = inject(ApprovalTaskService);
  private auth = inject(AuthService);
  private toastr = inject(ToastrService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);

  /**
   * 進入頁面時的 URL 查詢字串：由簽核作業詳情頁的「返回列表」帶回，用來還原頁籤 / 篩選 / 頁碼。
   * 直接在 field initializer 讀 snapshot（而非 ngOnInit），確保下方 result 的 combineLatest
   * 第一次發射時就已是還原後的值，不會先打一次預設條件的 API。
   */
  private qp = this.route.snapshot.queryParamMap;

  /** Superadmin 或總監室/財務部/會計部才顯示撥款/退款子篩選 */
  canSeePaymentFilter = computed(() =>
    this.auth.isSuperAdmin() || FINANCIAL_AND_ABOVE_DEPT_CODES.has(this.auth.departmentCode() ?? '')
  );

  /**
   * 申請人下拉：僅財務體系部門或 Superadmin 可見。
   * 與後端 ApprovalTaskHandler.CanFilterByApplicant（DepartmentCodes.FinancialAndAbove）同步。
   */
  canSeeApplicantFilter = computed(() =>
    this.auth.isSuperAdmin() || FINANCIAL_AND_ABOVE_DEPT_CODES.has(this.auth.departmentCode() ?? '')
  );

  /** 「總監室簽核」tab：僅財務管理部 / 會計室或 Superadmin 可見 */
  canSeeDirectorTab = computed(() =>
    this.auth.isSuperAdmin() || DIRECTOR_SCOPE_DEPT_CODES.has(this.auth.departmentCode() ?? '')
  );

  /**
   * 「已簽核（流程中）」tab：協理以上（職級 Level ≤ 3，同高階主管假判準）可見。
   * 2026-11-13：財務管理部 / 會計室（DIRECTOR_SCOPE_DEPT_CODES）不論職級一併可見，資料範圍仍只有本人核准過的單。
   * 與後端 ApprovalTaskHandler.GetAllAsync 的 reviewedScope 判定同步；Superadmin 不開放（待審核本就列出全部）。
   */
  canSeeReviewedTab = computed(() => !this.auth.isSuperAdmin()
    && (this.auth.isSeniorExecutive() || DIRECTOR_SCOPE_DEPT_CODES.has(this.auth.departmentCode() ?? '')));

  /**
   * 「已作廢」tab（作廢區，2026-12）：持 approval-tasks:void 或 Superadmin 可見，列出全部作廢單。
   * 與後端 ApprovalTaskHandler.GetAllAsync 的 voided 判定同步。
   */
  canSeeVoidedTab = computed(() =>
    this.auth.isSuperAdmin() || this.auth.hasPermission('approval-tasks:void')
  );

  /** 是否具備全選核准權限（待審核 tab 才啟用 UI） */
  canBatchApprove = computed(() =>
    this.auth.isSuperAdmin() || this.auth.hasPermission('approval-tasks:batch-approve')
  );

  /**
   * 「已核准」頁籤的預計撥款日 / 預計撥款額兩欄與匯出 Excel：僅財務體系（總監室 / 財務管理部 / 會計室）與 Superadmin，
   * 與撥款子篩選同一判準。其他人的已核准清單維持原欄位。
   */
  showPaymentPlan = computed(() => this.activeTab() === 'approved' && this.canSeePaymentFilter());

  /**
   * 撥款子篩選（全部 / 尚未撥款 / 部分撥款 / 全部撥款）的顯示條件：財務體系 / Superadmin，
   * 且在「已核准」或「已簽核（流程中）」頁籤。流程中的單也可能已有撥款紀錄（追加預支重跑簽核、已撥款後退回重送）。
   */
  showPaymentFilter = computed(() =>
    (this.activeTab() === 'approved' || this.activeTab() === 'reviewed') && this.canSeePaymentFilter());

  /** 匯出 Excel 執行中 */
  exporting = signal(false);

  readonly PAGE_SIZE = 20;
  activeTab = signal<ApprovalTab>(this.initialTab());
  /** 「總監室簽核」頁籤內的狀態子篩選（僅 activeTab()==='director' 時有效） */
  directorStatus = signal<DirectorStatus>(this.pick('ds', DIRECTOR_STATUSES, 'pending'));
  /** 撥款狀態篩選：三態撥款 + closed（已結案，僅預支 / 出差預支有結案概念，後端其他類型 short-circuit） */
  paymentStatus = signal<PaymentStatusFilter>(this.initialPaymentStatus());
  applicationTypeFilter = signal<'' | ApplicationType>(this.initialApplicationType());
  submittedByFilter = signal(this.canSeeApplicantFilter() ? this.qp.get('by') ?? '' : '');
  /** 申請日期（送簽日）區間篩選，'YYYY-MM-DD'；迄日含當日，各頁籤常駐 */
  dateFromFilter = signal(this.initialDate('from'));
  dateToFilter = signal(this.initialDate('to'));
  /**
   * 總監簽核日期（**單一日期**，'YYYY-MM-DD'）：僅 tab=director + ds=approved 有效。
   * 語意＝總監那一關實際簽核的日期，非整單 reviewedAt、非登入者自己簽的日期。
   */
  directorReviewedOnFilter = signal(this.initialDirectorReviewedOn());
  page = signal(this.initialPage());

  // ── URL 狀態還原 / 保存 ────────────────────────────────────────────────
  /** 白名單挑值：URL 帶的值不在允許清單內就退回預設 */
  private pick<T extends string>(key: string, allowed: T[], fallback: T): T {
    const v = this.qp.get(key) as T | null;
    return v && allowed.includes(v) ? v : fallback;
  }

  /** 頁籤：無權看「總監室簽核」/「已簽核（流程中）」者即使網址帶 tab 也退回待審核 */
  private initialTab(): ApprovalTab {
    const tab = this.pick('tab', APPROVAL_TABS, 'pending');
    if (tab === 'director' && !this.canSeeDirectorTab()) return 'pending';
    if (tab === 'reviewed' && !this.canSeeReviewedTab()) return 'pending';
    if (tab === 'voided' && !this.canSeeVoidedTab()) return 'pending';
    return tab;
  }

  /**
   * 撥款子篩選：僅「已核准」/「已簽核（流程中）」頁籤且具權限時才還原（與篩選列的顯示條件一致）。
   * 「已結案」只在已核准頁籤提供，流程中的單不還原該值。
   */
  private initialPaymentStatus(): PaymentStatusFilter {
    const tab = this.initialTab();
    if ((tab !== 'approved' && tab !== 'reviewed') || !this.canSeePaymentFilter()) return '';
    const v = this.pick('pay', PAYMENT_STATUSES, '' as PaymentStatusFilter);
    return tab === 'reviewed' && v === 'closed' ? '' : v;
  }

  private initialApplicationType(): '' | ApplicationType {
    const v = this.qp.get('type') as ApplicationType | null;
    return v && v in APPLICATION_TYPE_LABELS ? v : '';
  }

  private initialDate(key: 'from' | 'to'): string {
    const v = this.qp.get(key) ?? '';
    return ISO_DATE_RE.test(v) ? v : '';
  }

  /** 總監簽核日：僅「總監室簽核」頁籤的「已核准」子狀態才還原（與篩選器的顯示條件一致） */
  private initialDirectorReviewedOn(): string {
    if (this.initialTab() !== 'director') return '';
    if (this.pick('ds', DIRECTOR_STATUSES, 'pending') !== 'approved') return '';
    const v = this.qp.get('dsign') ?? '';
    return ISO_DATE_RE.test(v) ? v : '';
  }

  private initialPage(): number {
    const n = Number(this.qp.get('page'));
    return Number.isInteger(n) && n > 0 ? n : 1;
  }

  /**
   * 進入詳情頁時帶上的清單狀態（單一真相），返回時由上面的 initialXxx() 還原。
   * 只帶非預設值，避免網址被一長串預設參數塞滿。
   */
  listQueryParams = computed(() => {
    const q: Record<string, string | number> = {};
    if (this.activeTab() !== 'pending') q['tab'] = this.activeTab();
    if (this.activeTab() === 'director' && this.directorStatus() !== 'pending') q['ds'] = this.directorStatus();
    if (this.paymentStatus()) q['pay'] = this.paymentStatus();
    if (this.applicationTypeFilter()) q['type'] = this.applicationTypeFilter();
    if (this.submittedByFilter()) q['by'] = this.submittedByFilter();
    if (this.dateFromFilter()) q['from'] = this.dateFromFilter();
    if (this.dateToFilter()) q['to'] = this.dateToFilter();
    if (this.activeTab() === 'director' && this.directorStatus() === 'approved' && this.directorReviewedOnFilter())
      q['dsign'] = this.directorReviewedOnFilter();
    if (this.page() > 1) q['page'] = this.page();
    return q;
  });

  /** 「總監室簽核」四種子狀態的中文 label（空清單文案共用） */
  readonly DIRECTOR_STATUS_LABELS: Record<DirectorStatus, string> = {
    pending: '待簽核', approved: '已核准', returned: '退回修改中', rejected: '已拒絕',
  };

  /** 類型下拉選項：[ApplicationType, 中文 label][] */
  appTypeOptions = computed(() => {
    const all = Object.entries(APPLICATION_TYPE_LABELS) as [ApplicationType, string][];
    return this.activeTab() === 'reviewed'
      ? all.filter(([type]) => REVIEWED_SCOPE_APP_TYPES.includes(type))
      : all;
  });

  /** 申請人下拉選項：僅財務體系部門載入（其他人不呼叫，後端亦擋 403） */
  applicantOptions = toSignal(
    toObservable(this.canSeeApplicantFilter).pipe(
      switchMap(allowed => allowed ? this.service.getApplicants() : of([] as ApprovalTaskApplicant[])),
    ),
    {initialValue: [] as ApprovalTaskApplicant[]}
  );

  /** 已勾選的任務 key 集合，格式：${applicationType}:${id} */
  selectedKeys = signal<Set<string>>(new Set());

  /** 批次核准後需補填撥款/退款日的提醒清單（null = 不顯示 banner） */
  pendingPaymentResult = signal<BatchApprovePending[] | null>(null);

  /** 批次核准執行中，避免重複提交 */
  submitting = signal(false);

  /** 重新載入當頁資料的觸發訊號（批次核准完成後遞增） */
  private reloadTrigger = signal(0);

  constructor() {
    // 清單狀態同步進網址（replaceUrl：不在瀏覽紀錄留下每次切頁籤的足跡）。
    // 網址是狀態的單一真相，重整 / 上一頁 / 從詳情頁返回看到的才會是同一份頁籤與篩選。
    effect(() => {
      this.router.navigate([], {
        relativeTo: this.route,
        queryParams: this.listQueryParams(),
        replaceUrl: true,
      });
    });
  }

  switchTab(tab: ApprovalTab) {
    this.activeTab.set(tab);
    this.directorStatus.set('pending');
    this.paymentStatus.set('');
    this.applicationTypeFilter.set('');
    this.submittedByFilter.set('');
    this.dateFromFilter.set('');
    this.dateToFilter.set('');
    this.directorReviewedOnFilter.set('');
    this.page.set(1);
    this.selectedKeys.set(new Set());
  }

  setDirectorStatus(status: DirectorStatus) {
    this.directorStatus.set(status);
    // 簽核日期只在「已核准」子狀態存在，離開時必須清掉：留著會變成一個看不見卻仍在生效的條件
    // （畫面上沒有欄位可清，使用者只會覺得「怎麼查不到單」）
    if (status !== 'approved') this.directorReviewedOnFilter.set('');
    this.page.set(1);
  }

  setPaymentStatus(status: '' | 'paid' | 'unpaid' | 'partial' | 'closed') {
    this.paymentStatus.set(status);
    this.page.set(1);
  }

  setApplicationTypeFilter(value: string) {
    this.applicationTypeFilter.set((value || '') as '' | ApplicationType);
    this.page.set(1);
  }

  setSubmittedByFilter(value: string) {
    this.submittedByFilter.set(value || '');
    this.page.set(1);
  }

  setDateFromFilter(value: string) {
    this.dateFromFilter.set(value || '');
    this.page.set(1);
  }

  setDateToFilter(value: string) {
    this.dateToFilter.set(value || '');
    this.page.set(1);
  }

  /** 是否已設定日期區間（決定「清除日期」按鈕是否顯示） */
  hasDateFilter = computed(() => !!this.dateFromFilter() || !!this.dateToFilter());

  clearDateFilter() {
    this.dateFromFilter.set('');
    this.dateToFilter.set('');
    this.page.set(1);
  }

  setDirectorReviewedOnFilter(value: string) {
    this.directorReviewedOnFilter.set(value || '');
    this.page.set(1);
  }

  clearDirectorReviewedOnFilter() {
    this.directorReviewedOnFilter.set('');
    this.page.set(1);
  }

  // ── 選取狀態 ──────────────────────────────────────────────────────────
  private keyOf(t: ApprovalTask): string { return `${t.applicationType}:${t.id}`; }

  isSelected(t: ApprovalTask): boolean { return this.selectedKeys().has(this.keyOf(t)); }

  toggleSelect(t: ApprovalTask): void {
    const key = this.keyOf(t);
    const next = new Set(this.selectedKeys());
    if (next.has(key)) next.delete(key); else next.add(key);
    this.selectedKeys.set(next);
  }

  isAllSelected = computed(() => {
    const tasks = this.pagedTasks();
    if (tasks.length === 0) return false;
    const selected = this.selectedKeys();
    return tasks.every(t => selected.has(this.keyOf(t)));
  });

  toggleSelectAll(): void {
    const tasks = this.pagedTasks();
    if (this.isAllSelected()) {
      const next = new Set(this.selectedKeys());
      tasks.forEach(t => next.delete(this.keyOf(t)));
      this.selectedKeys.set(next);
    } else {
      const next = new Set(this.selectedKeys());
      tasks.forEach(t => next.add(this.keyOf(t)));
      this.selectedKeys.set(next);
    }
  }

  /** 執行批次核准：發送 API → 顯示結果 Toast → 若有需補填項目則開啟 banner */
  submitBatchApprove(): void {
    if (this.submitting() || this.selectedKeys().size === 0) return;

    const items = Array.from(this.selectedKeys()).map(key => {
      const [applicationType, idStr] = key.split(':');
      return { applicationType, id: Number(idStr) };
    });

    this.submitting.set(true);
    this.service.batchApprove(items).subscribe({
      next: result => {
        const { succeeded, failed, pendingPayment } = result;
        if (failed.length === 0) {
          this.toastr.success(`已核准 ${succeeded} 筆`, '批次核准完成');
        } else {
          this.toastr.warning(`已核准 ${succeeded} 筆，失敗 ${failed.length} 筆：\n` +
            failed.slice(0, 3).map(f => `・${this.appTypeLabel[f.applicationType as keyof typeof this.appTypeLabel] ?? f.applicationType} #${f.id}：${f.reason}`).join('\n'),
            '批次核准完成', { enableHtml: false });
        }
        this.pendingPaymentResult.set(pendingPayment.length > 0 ? pendingPayment : null);
        this.selectedKeys.set(new Set());
        this.submitting.set(false);
        this.reloadTrigger.update(n => n + 1);
      },
      error: err => {
        this.submitting.set(false);
        const msg = err?.error?.message ?? '批次核准失敗';
        this.toastr.error(msg, '批次核准失敗');
      },
    });
  }

  dismissPendingReminder(): void { this.pendingPaymentResult.set(null); }

  private result = toSignal(
    combineLatest([
      toObservable(this.page),
      toObservable(this.activeTab),
      toObservable(this.directorStatus),
      toObservable(this.paymentStatus),
      toObservable(this.applicationTypeFilter),
      toObservable(this.submittedByFilter),
      toObservable(this.dateFromFilter),
      toObservable(this.dateToFilter),
      toObservable(this.directorReviewedOnFilter),
      toObservable(this.reloadTrigger),
    ]).pipe(
      // 總監室簽核頁籤把「範圍」與「狀態」拆成兩個參數送出（scope=director + status 四態）；
      // 已簽核（流程中）同為範圍頁籤（scope=reviewed），狀態固定 pending
      switchMap(([p, tab, ds, ps, at, sb, from, to, dsign]) => {
        const scope  = tab === 'director' ? 'director' : tab === 'reviewed' ? 'reviewed' : undefined;
        const status = tab === 'director' ? ds : tab === 'reviewed' ? 'pending' : tab;
        // 總監簽核日只在 director + approved 送出（signal 本已被 switchTab / setDirectorStatus 清空，此處為第二道保險）
        const directorReviewedOn = tab === 'director' && ds === 'approved' ? (dsign || undefined) : undefined;
        return this.service.getPaged(p, this.PAGE_SIZE, status, ps || undefined, at || undefined, sb || undefined, scope,
                                     from || undefined, to || undefined, directorReviewedOn);
      })
    ),
    {initialValue: {items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 1} as PagedResult<ApprovalTask>}
  );

  pagedTasks  = computed(() => this.result().items);
  totalCount  = computed(() => this.result().totalCount);
  totalPages  = computed(() => this.result().totalPages);
  pageNumbers = computed(() => buildPageNumbers(this.page(), this.totalPages()));

  goTo(p: number) { this.page.set(p); }
  prev() { if (this.page() > 1) this.page.update(p => p - 1); }
  next() { if (this.page() < this.totalPages()) this.page.update(p => p + 1); }

  readonly statusLabel    = TASK_STATUS_LABELS;
  readonly statusClass    = TASK_STATUS_CLASSES;
  readonly appTypeLabel   = APPLICATION_TYPE_LABELS;
  readonly appTypeClass   = APPLICATION_TYPE_CLASSES;
  readonly payTypeLabel   = PAYMENT_TYPE_LABELS;
  readonly leaveTypeLabel = LEAVE_TYPE_LABELS;

  /**
   * 取得已核准或審核中簽核作業的款項狀態（第二個 badge）。
   * status gate 與請款列表 paymentState() 一致：pending 或 approved 才顯示。
   * - 撥款類（payment_request / advance / travel / travel_payment）：依 paymentStatus 三態（Unpaid / PartiallyPaid / FullyPaid）對應灰 / 黃 / 綠
   * - 退款類（write_off / travel_write_off）：僅超支時適用，看 refundedAt 兩態
   * - 其他（leave / overtime / holiday_travel）：無款項概念，回傳 null
   */
  getPaymentBadge(t: ApprovalTask): { label: string; cls: string } | null {
    if (t.status !== 'pending' && t.status !== 'approved') return null;

    const installmentBadge = (status?: string) => {
      const s = (status as PaymentInstallmentStatus | undefined) ?? 'Unpaid';
      return { label: PAYMENT_INSTALLMENT_STATUS_LABELS[s], cls: PAYMENT_INSTALLMENT_STATUS_CLASSES[s] };
    };

    const refundBadge = (isRefunded: boolean) => isRefunded
      ? { label: PAYMENT_STATE_LABELS.paid,   cls: PAYMENT_STATE_CLASSES.paid }
      : { label: PAYMENT_STATE_LABELS.unpaid, cls: PAYMENT_STATE_CLASSES.unpaid };

    const type = t.applicationType;
    if (type === 'payment_request')  return installmentBadge(t.paymentDetail?.paymentStatus);
    if (type === 'advance')          return installmentBadge(t.advanceDetail?.paymentStatus);
    if (type === 'travel')           return installmentBadge(t.travelDetail?.paymentStatus);
    // holiday_travel：津貼隨次月薪資發放、不走撥款流程，故不顯示款項 badge
    if (type === 'holiday_travel')   return null;
    if (type === 'travel_payment')   return installmentBadge(t.travelPaymentDetail?.paymentStatus);
    if (type === 'write_off') {
      const d = t.writeOffDetail;
      if (!d) return null;
      const overspent = (d.advanceGrandTotal - d.otherWrittenOffTotal - d.grandTotal) < 0;
      if (!overspent) return null;
      return refundBadge(!!d.refundedAt);
    }
    if (type === 'travel_write_off') {
      const d = t.travelWriteOffDetail;
      if (!d) return null;
      const overspent = (d.travelGrandTotal - d.otherWrittenOffTotal - d.grandTotal) < 0;
      if (!overspent) return null;
      return refundBadge(!!d.refundedAt);
    }
    return null;
  }

  /**
   * 是否已結案（第三個 badge）。僅預支 / 出差預支有結案概念（所有沖銷完成、差額核對完畢），
   * 與 advance-list / travel-list 的「已結案」badge 同一真相（AdvanceRequest.IsClosed / TravelRequest.IsClosed）。
   * holiday_travel 共用 TravelRequest 但不走沖銷、永不結案，故排除。
   */
  isClosed(t: ApprovalTask): boolean {
    if (t.applicationType === 'advance') return !!t.advanceDetail?.isClosed;
    if (t.applicationType === 'travel')  return !!t.travelDetail?.isClosed;
    return false;
  }

  /**
   * 預計撥款：撥款類取該單自己的分期撥款（installments 單一真相）。
   * - write_off 取「本次沖銷的超支差額」分期（公司補撥給同仁），未超支者無分期 → null
   * - travel_write_off / holiday_travel / 請假 / 加班等無撥款概念 → null（畫面顯示「—」）
   */
  getPaymentPlan(t: ApprovalTask): PaymentPlan | null {
    let inst: InstallmentDto[] | undefined;
    switch (t.applicationType) {
      case 'payment_request': inst = t.paymentDetail?.installments; break;
      case 'advance':         inst = t.advanceDetail?.installments; break;
      case 'travel':          inst = t.travelDetail?.installments; break;
      case 'travel_payment':  inst = t.travelPaymentDetail?.installments; break;
      case 'write_off':
        if (!t.writeOffDetail || !(t.writeOffDetail.refundDue ?? 0)) return null;
        inst = t.writeOffDetail.installments;
        break;
      default: return null;
    }
    const all = inst ?? [];
    if (all.length === 0) return {pending: [], amount: 0, state: 'unscheduled'};
    const pending = all.filter(i => !i.paidAt).sort((a, b) => a.installmentNo - b.installmentNo);
    if (pending.length === 0) return {pending: [], amount: 0, state: 'done'};
    return {pending, amount: pending.reduce((sum, i) => sum + i.amount, 0), state: 'pending'};
  }

  /** 'YYYY-MM-DD'（後端回 ISO 字串，直接截前 10 碼，不做時區換算） */
  ymd(d?: string | Date | null): string { return d ? String(d).slice(0, 10) : ''; }

  /**
   * 匯出 Excel：以目前的篩選條件（類型 / 申請人 / 申請日期 / 撥款子篩選）一次取回全部，不受分頁影響；
   * 一期一列（多期未撥款的單拆成多列），末列為預計撥款額合計。
   */
  exportExcel(): void {
    if (this.exporting()) return;
    this.exporting.set(true);
    this.service.getPaged(1, EXPORT_MAX_ROWS, 'approved', this.paymentStatus() || undefined,
                          this.applicationTypeFilter() || undefined, this.submittedByFilter() || undefined, undefined,
                          this.dateFromFilter() || undefined, this.dateToFilter() || undefined, undefined, true)
      .subscribe({
        next: res => {
          const items = res.items ?? [];
          if (res.totalCount > items.length) {
            this.toastr.warning(
              `本次查詢共 ${res.totalCount} 筆，超出單次匯出上限 ${EXPORT_MAX_ROWS} 筆，僅匯出前 ${items.length} 筆。請縮小申請日期區間後分次匯出。`,
              '匯出不完整');
          }

          let total = 0;
          // 一期一列：同一張單有多期未撥款時拆成多列，單據欄位每列重複帶出，Excel 依日期排序 / 篩選才不會掉資料
          const rows = items.flatMap(t => {
            const plan = this.getPaymentPlan(t);
            total += plan?.amount ?? 0;
            const base = {
              '類型': this.appTypeLabel[t.applicationType],
              '單號': this.getRequestNo(t),
              '申請人': t.submittedBy,
              '摘要': this.getSummary(t),
              '撥款狀態': this.getPaymentBadge(t)?.label ?? '',
              '申請日期': this.ymd(t.submittedAt),
            };
            if (plan?.state === 'pending') {
              // 數值欄留 number 型別，Excel 才能加總
              return plan.pending.map(i => ({...base, '預計撥款日': this.ymd(i.expectedDate), '預計撥款額': i.amount as number | string}));
            }
            // 無撥款概念或已撥畢者金額留空
            return [{...base,
              '預計撥款日': !plan ? '' : plan.state === 'unscheduled' ? '未排定' : '已撥畢',
              '預計撥款額': '' as number | string}];
          });
          rows.push({
            '類型': '合計', '單號': '', '申請人': '', '摘要': `共 ${items.length} 筆`,
            '撥款狀態': '', '申請日期': '', '預計撥款日': '', '預計撥款額': total,
          });

          const ws = XLSX.utils.json_to_sheet(rows);
          ws['!cols'] = [{wch: 12}, {wch: 18}, {wch: 10}, {wch: 50}, {wch: 10}, {wch: 12}, {wch: 12}, {wch: 14}];
          const wb = XLSX.utils.book_new();
          XLSX.utils.book_append_sheet(wb, ws, '已核准');
          XLSX.writeFile(wb, `簽核作業_已核准_${this.exportSuffix()}.xlsx`);
          this.exporting.set(false);
        },
        error: () => {
          this.toastr.error('匯出失敗，請稍後再試');
          this.exporting.set(false);
        },
      });
  }

  /** 檔名後綴：有申請日期區間帶區間，否則帶匯出當天 */
  private exportSuffix(): string {
    const from = this.dateFromFilter(), to = this.dateToFilter();
    if (from || to) return `${from || '起'}~${to || '今'}`;
    const d = new Date();
    return `${d.getFullYear()}${String(d.getMonth() + 1).padStart(2, '0')}${String(d.getDate()).padStart(2, '0')}`;
  }

  getSummary(t: ApprovalTask): string {
    if (t.paymentDetail) {
      const d = t.paymentDetail;
      const vendorPart = d.paymentType === 'vendor' && d.vendorName ? `・${d.vendorName}`
                       : d.paymentType === 'other' && d.payeeName ? `・${d.payeeName}` : '';
      return `${this.payTypeLabel[d.paymentType]}・${d.projectCode}${vendorPart}（${d.totalAmount.toLocaleString()} 元）`;
    }
    if (t.shiftChangeDetail) {
      const d = t.shiftChangeDetail;
      return `改班・${d.year}/${d.month} 調整 ${d.dates.length} 天`;
    }
    if (t.leaveRevocationDetail) {
      const d = t.leaveRevocationDetail;
      return `銷假・${this.leaveTypeLabel[d.leaveType]} 取消 ${d.dates.length} 天（${d.revokedHours} 小時）`;
    }
    if (t.leaveDetail) {
      return `${this.leaveTypeLabel[t.leaveDetail.leaveType]}・${t.leaveDetail.hours} 小時`;
    }
    // 假日執行活動：列出每位人員（申請人 + 參與者）的參與天數 + 全單津貼合計
    // 逐人金額刻意不顯示：津貼 ÷ 天數＝該員日薪，會反推出月薪
    if (t.applicationType === 'holiday_travel' && t.travelDetail) {
      const days = t.travelDetail.holidayDays ?? 0;
      const list = t.travelDetail.holidayAllowances ?? [];
      const total = t.travelDetail.holidayAllowanceTotal ?? 0;
      const head = `${t.travelDetail.destination}・${days} 天（津貼合計 ${total.toLocaleString()} 元）`;
      if (list.length === 0) return head;
      // 每人天數可因逐日勾選（含上/下半天）而與整單不同，故逐一列出
      const parts = list.map(a => `${a.userName} ${a.days} 天`).join('、');
      return `${head}｜${parts}`;
    }
    if (t.travelDetail) {
      return `${t.travelDetail.destination}（${t.travelDetail.grandTotal.toLocaleString()} 元）`;
    }
    if (t.overtimeDetail) {
      const d = t.overtimeDetail;
      const dateStr = new Date(d.overtimeDate).toLocaleDateString('zh-TW');
      const projects = (d.projects ?? []).map(p => `${p.projectCode} ${p.estimatedHours}h`).join('、');
      const prefix = d.requestKind === 'post_hoc' ? '事後申請・' : '';
      return projects
        ? `${prefix}${dateStr}・${d.estimatedHours} 小時（${projects}）・${d.reason}`
        : `${prefix}${dateStr}・${d.estimatedHours} 小時・${d.reason}`;
    }
    // 預支：加註本次送簽的批次（第1次 / 第N次追加）；追加批次另列本次金額與總額
    if (t.advanceDetail) {
      const d = t.advanceDetail;
      const round = d.currentRoundNo ?? 1;
      const head = `${d.activityName}・${roundLabel(round)}`;
      if (round <= 1) return `${head}（${d.grandTotal.toLocaleString()} 元）`;
      const roundTotal = d.rounds?.find(r => r.roundNo === round)?.grandTotal;
      const roundPart = roundTotal != null ? `本次 ${roundTotal.toLocaleString()} 元／` : '';
      return `${head}（${roundPart}總額 ${d.grandTotal.toLocaleString()} 元）`;
    }
    if (t.travelPaymentDetail) {
      return `${t.travelPaymentDetail.destination}（${t.travelPaymentDetail.grandTotal.toLocaleString()} 元）`;
    }
    return '—';
  }

  /** 取得申請單號（無單號類型如請假 / 加班回空字串）*/
  getRequestNo(t: ApprovalTask): string {
    return t.paymentDetail?.requestNo
        ?? t.travelDetail?.requestNo
        ?? t.advanceDetail?.requestNo
        ?? t.travelPaymentDetail?.requestNo
        ?? t.writeOffDetail?.requestNo
        ?? t.travelWriteOffDetail?.requestNo
        ?? '';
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
