import {isSafePreviewUrl} from '@/app/shared/utils/safe-url';
import {Component, computed, inject, OnInit, signal, viewChild} from '@angular/core';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {FormBuilder, ReactiveFormsModule, Validators} from '@angular/forms';
import {AsyncPipe, DatePipe, DecimalPipe} from '@angular/common';
import {HttpErrorResponse} from '@angular/common/http';
import {DomSanitizer} from '@angular/platform-browser';
import {EMPTY, Observable, catchError, tap} from 'rxjs';
import {NgbModal} from '@ng-bootstrap/ng-bootstrap';
import {ConfirmModal} from '../../../../../shared/components/confirm-modal';
import {FilePreviewModal, PreviewFileData} from '../../../../../shared/components/file-preview-modal';
import {PreReviewItemsReadonly} from '../../../../../shared/components/pre-review-items-readonly';
import {LinkedPreReviews} from '../../../../../shared/components/linked-pre-reviews';
import {StepReturnHistory} from '../../../../../shared/components/return-history';
import {FilePreviewLoader} from '../../../../../shared/services/file-preview-loader';
import {AttachmentsList} from '../../../../../shared/components/attachments-list';
import {InstallmentsEditorComponent} from '../../../../../shared/components/installments-editor';
import {WriteOffReturnedInfo} from '../../../../../shared/components/write-off-returned-info';
import {AdvanceItemsReadonlyComponent} from '../../../../../shared/components/advance-items-readonly';
import {PriorWriteOffsComponent} from '../../../../../shared/components/prior-write-offs';
import {CategorySubtotalsComponent} from '../../../../../shared/components/category-subtotals';
import {WriteOffSummaryComponent} from '../../../../../shared/components/write-off-summary';
import {AdvanceSettlementLedgerComponent} from '../../../../../shared/components/advance-settlement-ledger';
import type {SettlementLedger} from '../../../../../shared/models/settlement-ledger.model';
import {ClosureInfoCardComponent} from '../../../../../shared/components/closure-info-card';
import {AuthService} from '../../../../../core/auth/services/auth.service';
import {PaymentRequestService} from '../../../payment-requests/services/payment-request.service';
import {AdvanceRequestService} from '../../../advance-requests/services/advance-request.service';
import {roundLabel} from '../../../advance-requests/models/advance-request.model';
import {AdvancePdfService} from '../../../advance-requests/services/advance-pdf.service';
import {WriteOffRequestService} from '../../../write-off-requests/services/write-off-request.service';
import {WriteOffPdfService} from '../../../write-off-requests/services/write-off-pdf.service';
import {PaymentPdfService} from '../../../payment-requests/services/payment-pdf.service';
import {TravelRequestService} from '../../../travel-requests/services/travel-request.service';
import {TravelPdfService} from '../../../travel-requests/services/travel-pdf.service';
import {HolidayTravelRequestService} from '../../../holiday-travel-requests/services/holiday-travel-request.service';
import {HolidayTravelPdfService} from '../../../holiday-travel-requests/services/holiday-travel-pdf.service';
import {TravelWriteOffRequestService} from '../../../travel-write-off-requests/services/travel-write-off-request.service';
import {TravelWriteOffPdfService} from '../../../travel-write-off-requests/services/travel-write-off-pdf.service';
import {TravelPaymentRequestService} from '../../../travel-payment-requests/services/travel-payment-request.service';
import {TravelPaymentPdfService} from '../../../travel-payment-requests/services/travel-payment-pdf.service';
import {PreReviewPdfService} from '../../../pre-review-requests/services/pre-review-pdf.service';
import {ApprovalTaskService} from '../../services/approval-task.service';
import {
  ApprovalTask, ApprovalRecord, PendingReviewer, TaskStatus,
  TASK_STATUS_LABELS, TASK_STATUS_CLASSES,
  APPLICATION_TYPE_LABELS, APPLICATION_TYPE_CLASSES,
  PAYMENT_TYPE_LABELS, LEAVE_TYPE_LABELS,
  InstallmentDto, InstallmentInput, UpsertInstallmentsRequest, WriteOffTaskDetailItem, HolidayAllowance,
  PAYMENT_INSTALLMENT_STATUS_LABELS, PAYMENT_INSTALLMENT_STATUS_CLASSES,
  canVoidStatus,
} from '../../models/approval-task.model';
import {LeaveType, formatLeaveDuration} from '../../../leave-requests/models/leave-request.model';
import {formatParticipantDates, formatParticipantDays} from '../../../holiday-travel-requests/models/holiday-travel-request.model';

/**
 * 財務撥款步驟的部門 Code（須與後端 DepartmentCodes.FinanceStep 兩處同步）：
 * 僅財務管理部，含舊短碼 'FIN' 與改制後英文全名，避免組織改制後判定失效。
 * 註：approval-task-list.ts 的「總監室簽核」tab 2026-08 起改用較寬的
 * DIRECTOR_SCOPE_DEPT_CODES（另含會計室，純檢視），已不共用本集合。
 * 兩種比對對象：canSetPaymentDate / canCloseAdvance / canCloseTravelRequest 比對**簽核步驟綁定部門**；
 * checkPaidDisabledHint（支票已支付）比對**登入者自身部門**，與後端同一集合。
 */
const FINANCE_STEP_DEPT_CODES = new Set(['FIN', 'Financial Management Department']);

import {ScrollIntoViewDirective} from '@shared/directives/scroll-into-view.directive';
import {ShiftDayType, dateKey} from '../../../shift-schedules/models/shift-schedule.model';
import {ShiftMonthCalendar} from '../../../../../shared/components/shift-month-calendar/shift-month-calendar';
import {InvoiceBuyerTaxIdNote} from '../../../../../shared/components/invoice-buyer-tax-id';

@Component({
  selector: 'app-approval-task-review',
  templateUrl: './approval-task-review.html',
  imports: [InvoiceBuyerTaxIdNote, RouterLink, ReactiveFormsModule, AsyncPipe, DatePipe, DecimalPipe, FilePreviewModal, AttachmentsList, InstallmentsEditorComponent, WriteOffSummaryComponent, WriteOffReturnedInfo, ClosureInfoCardComponent, AdvanceSettlementLedgerComponent, ScrollIntoViewDirective, ShiftMonthCalendar, AdvanceItemsReadonlyComponent, PriorWriteOffsComponent, CategorySubtotalsComponent, PreReviewItemsReadonly, LinkedPreReviews, StepReturnHistory],
})
export class ApprovalTaskReview implements OnInit {
  private service           = inject(ApprovalTaskService);
  private paymentService    = inject(PaymentRequestService);
  private advanceService    = inject(AdvanceRequestService);
  protected advancePdfService = inject(AdvancePdfService);
  private writeOffService     = inject(WriteOffRequestService);
  protected writeOffPdfService = inject(WriteOffPdfService);
  protected paymentPdfService = inject(PaymentPdfService);
  private travelService               = inject(TravelRequestService);
  protected travelPdfService          = inject(TravelPdfService);
  private holidayTravelService        = inject(HolidayTravelRequestService);
  protected holidayTravelPdfService   = inject(HolidayTravelPdfService);
  private travelWriteOffService       = inject(TravelWriteOffRequestService);
  protected travelWriteOffPdfService  = inject(TravelWriteOffPdfService);
  private travelPaymentService        = inject(TravelPaymentRequestService);
  protected travelPaymentPdfService   = inject(TravelPaymentPdfService);
  protected preReviewPdfService       = inject(PreReviewPdfService);
  private auth              = inject(AuthService);
  private route             = inject(ActivatedRoute);
  private router            = inject(Router);
  private fb                = inject(FormBuilder);
  private sanitizer         = inject(DomSanitizer);
  private previewLoader     = inject(FilePreviewLoader);
  private modal             = inject(NgbModal);

  /**
   * 「返回列表」要帶回的清單狀態（頁籤 / 篩選 / 頁碼），由清單頁的 listQueryParams() 帶入本頁網址，
   * 這裡原封不動送回去。直接開單一網址（沒帶參數）時為空物件，退回清單預設的「待審核」第 1 頁。
   */
  readonly backQueryParams = this.route.snapshot.queryParams;

  /**
   * 從「已簽核（流程中）」頁籤進入＝唯讀檢視：這些單我已核准、目前多半不在我的關卡，
   * 不顯示審核區塊，避免按了才被後端 AuthorizeStepAsync 擋 403。
   */
  readonly viewOnly = this.backQueryParams['tab'] === 'reviewed';

  /** 審核送出後導頁用：沿用同一組篩選，但回第 1 頁（該筆已離開原頁籤，頁數可能縮短） */
  private get reviewedQueryParams(): Record<string, unknown> {
    const {page, ...rest} = this.backQueryParams;
    return rest;
  }

  task$!: Observable<ApprovalTask | undefined>;
  taskId = 0;
  applicationType = '';
  taskStatus = signal<TaskStatus>('pending');
  errorMsg = signal('');

  /** 審核送出進行中（鎖按鈕 + spinner）；連按會讓同一關卡寫入多筆 ApprovalRecord */
  submitting = signal(false);
  showNoteError = false;

  // ── 分期撥款（5 種申請類型共用；表單邏輯在 shared/components/installments-editor）─────
  /** 本申請單自身的撥款明細編輯器（payment_request / advance / travel / travel_payment / write_off）*/
  installmentsEditor = viewChild<InstallmentsEditorComponent>('installmentsEditor');
  /** 預支沖銷專用：關聯預支單的撥款明細編輯器（資料與預支申請單同步）*/
  advanceInstallmentsEditor = viewChild<InstallmentsEditorComponent>('advanceInstallmentsEditor');

  installmentsMsg   = signal('');
  installmentsError = signal('');
  advInstallmentsMsg   = signal('');
  advInstallmentsError = signal('');
  readonly installmentStatusLabel = PAYMENT_INSTALLMENT_STATUS_LABELS;
  readonly installmentStatusClass = PAYMENT_INSTALLMENT_STATUS_CLASSES;

  /** 預支沖銷：原始餘額（沖銷累計 > 預支時為負） */
  writeOffRawBalance(task: ApprovalTask): number {
    const d = task.writeOffDetail;
    if (!d) return 0;
    return d.advanceGrandTotal - d.otherWrittenOffTotal - d.grandTotal;
  }
  /** 出差沖銷：原始餘額（沖銷累計 > 出差時為負） */
  travelWriteOffRawBalance(task: ApprovalTask): number {
    const d = task.travelWriteOffDetail;
    if (!d) return 0;
    return d.travelGrandTotal - d.otherWrittenOffTotal - d.grandTotal;
  }
  /** 預支沖銷是否超支（需退款） */
  isWriteOffOverspent(task: ApprovalTask): boolean {
    return !!task.writeOffDetail && this.writeOffRawBalance(task) < 0;
  }
  /** 出差沖銷是否超支（需退款） */
  isTravelWriteOffOverspent(task: ApprovalTask): boolean {
    return !!task.travelWriteOffDetail && this.travelWriteOffRawBalance(task) < 0;
  }
  /** 沖銷類型是否需要顯示退款輸入卡片（僅超支情境） */
  shouldShowRefundCard(task: ApprovalTask): boolean {
    if (task.applicationType === 'write_off') return this.isWriteOffOverspent(task);
    if (task.applicationType === 'travel_write_off') return this.isTravelWriteOffOverspent(task);
    return false;
  }

  previewFile: PreviewFileData | null = null;
  openPreview(name: string, url: string) {
    // 只有白名單內的網址才 bypass；否則不給 safeUrl（modal 亦會再驗一次，退回下載）
    this.previewFile = {
      name, url,
      safeUrl: isSafePreviewUrl(url) ? this.sanitizer.bypassSecurityTrustResourceUrl(url) : undefined,
    };
  }
  closePreview() {
    this.previewLoader.revoke(this.previewFile);
    this.previewFile = null;
  }

  readonly statusLabel    = TASK_STATUS_LABELS;
  readonly statusClass    = TASK_STATUS_CLASSES;
  readonly appTypeLabel   = APPLICATION_TYPE_LABELS;
  readonly appTypeClass   = APPLICATION_TYPE_CLASSES;
  readonly payTypeLabel   = PAYMENT_TYPE_LABELS;
  /** 日別中文（改班申請詳情卡用）。與後端 WorkDayTypeNames 對應。 */
  /**
   * 改班簽核月曆：異動格 key → 原日別。
   * 以來源陣列參考做快取 —— 模板每次變更偵測都會呼叫，每次回新物件會讓月曆元件的 input 一直變動而反覆重繪。
   */
  private shiftChangedFromCache: {src: unknown; val: Record<string, ShiftDayType>} | null = null;
  shiftChangedFrom(dates: {date: Date | string; fromDayType: string}[]): Record<string, ShiftDayType> {
    if (this.shiftChangedFromCache?.src !== dates) {
      this.shiftChangedFromCache = {
        src: dates,
        val: Object.fromEntries(dates.map(d => [dateKey(String(d.date)), d.fromDayType as ShiftDayType])),
      };
    }
    return this.shiftChangedFromCache.val;
  }

  shiftDayTypeLabel(t: string): string {
    return ({work: '上班日', rest_day: '休假日', statutory_off: '例假日', public_holiday: '國定假日'} as Record<string, string>)[t] ?? t;
  }

  readonly leaveTypeLabel = LEAVE_TYPE_LABELS;

  /** 依假別單位格式化時數顯示 */
  formatLeaveDuration(type: string, hours: number): string {
    return formatLeaveDuration(type as LeaveType, hours);
  }

  /** 假日活動人員的參與日期（M/d，半天附時段；無逐日勾選＝全程參與，回空字串） */
  participantDates(a: HolidayAllowance): string {
    return formatParticipantDates(a.dates);
  }

  /** 天數顯示：整數不補小數（3）、半天顯示一位（2.5） */
  participantDays(days: number): string {
    return formatParticipantDays(days);
  }

  form = this.fb.group({
    action:               ['approved', Validators.required],
    reviewNote:           [''],
    estimatedRefundDate:  [''],
    refundedAt:           [''],
    closeAdvance:         [false],
  });

  ngOnInit() {
    this.applicationType = this.route.snapshot.paramMap.get('applicationType') ?? '';
    this.taskId = +this.route.snapshot.paramMap.get('id')!;
    this.task$  = this.service.getById(this.taskId, this.applicationType).pipe(
      tap(task => {
        if (!task) return;
        this.taskStatus.set(task.status);
      }),
      catchError((err: HttpErrorResponse) => {
        this.errorMsg.set(err.error?.message || '載入簽核作業失敗。');
        return EMPTY;
      }),
    );
  }

  getRecord(records: ApprovalRecord[], stepOrder: number): ApprovalRecord | undefined {
    return records.find(r => r.stepOrder === stepOrder);
  }

  /** 該關卡實際可簽核的人（後端解析；與共用元件 <app-approval-timeline> 的兩個 helper 保持同步）*/
  reviewersFor(task: ApprovalTask, stepOrder: number): PendingReviewer[] {
    return task.stepReviewers?.find(s => s.stepOrder === stepOrder)?.reviewers ?? [];
  }

  /** 「張三（總監室 · 總監）、李四」—— 部門 / 職稱有值才加括號 */
  reviewerNames(reviewers: PendingReviewer[]): string {
    return reviewers.map(r => {
      const extra = [r.departmentName, r.jobTitleName].filter(Boolean).join(' · ');
      return extra ? `${r.name}（${extra}）` : r.name;
    }).join('、');
  }

  // ── 分期撥款 helpers ────────────────────────────────────────────────────────

  /** 取得當前申請的撥款明細（5 種類型擇一）*/
  getInstallments(task: ApprovalTask): InstallmentDto[] | undefined {
    return task.paymentDetail?.installments
        ?? task.advanceDetail?.installments
        ?? task.travelDetail?.installments
        ?? task.travelPaymentDetail?.installments
        ?? task.writeOffDetail?.installments;
  }

  /**
   * 取得當前申請的應撥總額（5 種類型擇一）。
   * 預支沖銷不是整單金額，而是「本次沖銷造成的超支增額」refundDue（後端 WriteOffRefundCalculator 算好帶回）。
   */
  getInstallmentTotal(task: ApprovalTask): number {
    if (task.writeOffDetail) return task.writeOffDetail.refundDue ?? 0;
    return task.paymentDetail?.totalAmount
        ?? task.advanceDetail?.payableTotal   // 預支：應撥總額（月結有已核准沖銷即用實際金額，後端 AdvancePayable）
        ?? task.advanceDetail?.grandTotal
        ?? task.travelDetail?.grandTotal
        ?? task.travelPaymentDetail?.grandTotal
        ?? 0;
  }

  /**
   * 是否為支援分期撥款的申請類型。
   * write_off 僅在本次沖銷超支（refundDue > 0）時才有撥款可言，未超支不顯示撥款區塊。
   */
  isInstallmentApp(task: ApprovalTask): boolean {
    if (task.applicationType === 'write_off') return (task.writeOffDetail?.refundDue ?? 0) > 0;
    return ['payment_request', 'advance', 'travel', 'travel_payment'].includes(task.applicationType);
  }

  /** 取得當前撥款 status（後端三態）*/
  getPaymentStatus(task: ApprovalTask): string | undefined {
    return task.paymentDetail?.paymentStatus
        ?? task.advanceDetail?.paymentStatus
        ?? task.travelDetail?.paymentStatus
        ?? task.travelPaymentDetail?.paymentStatus
        ?? task.writeOffDetail?.paymentStatus;
  }

  /** Status badge class（容忍未知值）*/
  getStatusBadgeClass(status: string): string {
    return (this.installmentStatusClass as Record<string, string>)[status] ?? 'bg-secondary';
  }
  /** Status badge label（容忍未知值）*/
  getStatusBadgeLabel(status: string): string {
    return (this.installmentStatusLabel as Record<string, string>)[status] ?? status;
  }

  /** 送出 upsert（5 種類型各自 dispatch 到對應 service）*/
  submitInstallments(task: ApprovalTask, inputs: InstallmentInput[]) {
    this.installmentsMsg.set('');
    this.installmentsError.set('');

    const body: UpsertInstallmentsRequest = {installments: inputs};

    let update$: Observable<any>;
    if (task.paymentDetail)             update$ = this.paymentService.upsertInstallments(task.paymentDetail.paymentRequestId, body);
    else if (task.advanceDetail)        update$ = this.advanceService.upsertInstallments(task.advanceDetail.advanceRequestId, body);
    else if (task.travelDetail)         update$ = this.travelService.upsertInstallments(task.travelDetail.travelRequestId, body);
    else if (task.travelPaymentDetail)  update$ = this.travelPaymentService.upsertInstallments(task.travelPaymentDetail.travelPaymentRequestId, body);
    else if (task.writeOffDetail)       update$ = this.writeOffService.upsertInstallments(task.writeOffDetail.writeOffRequestId, body);
    else { this.installmentsError.set('不支援的申請類型。'); return; }

    update$.subscribe({
      next: () => {
        this.installmentsMsg.set(`已更新 ${inputs.length} 筆撥款明細。`);
        this.reloadTask();
      },
      error: (err: HttpErrorResponse) => {
        this.installmentsError.set(err.error?.message || '更新撥款明細失敗。');
      },
    });
  }

  /**
   * 預支沖銷簽核頁專用：直接更新「關聯預支申請單」的撥款明細。
   * 走既有的 PATCH /advance-requests/{id}/installments，資料與預支申請單完全同步。
   */
  submitAdvanceInstallments(task: ApprovalTask, inputs: InstallmentInput[]) {
    this.advInstallmentsMsg.set('');
    this.advInstallmentsError.set('');

    const advanceId = task.writeOffDetail?.advanceRequestId;
    if (!advanceId) { this.advInstallmentsError.set('找不到關聯的預支申請單。'); return; }

    this.advanceService.upsertInstallments(advanceId, {installments: inputs}).subscribe({
      next: () => {
        this.advInstallmentsMsg.set(`已更新預支單 ${inputs.length} 筆撥款明細。`);
        this.reloadTask();
      },
      error: (err: HttpErrorResponse) => {
        this.advInstallmentsError.set(err.error?.message || '更新預支單撥款明細失敗。');
      },
    });
  }

  // ── 支票已支付註記（預支沖銷）─────────────────────────────────────────────

  checkPaymentSaving = signal(false);

  /**
   * 「支票已支付」不可勾的原因（空字串＝可勾）。
   * 整欄一律顯示給所有審核者，非財務管理部只是 checkbox disabled 反白，並以 title 說明原因。
   */
  checkPaidDisabledHint(task: ApprovalTask): string {
    if (task.applicationType !== 'write_off') return '僅預支沖銷申請適用';
    if (!this.auth.isSuperAdmin() && !FINANCE_STEP_DEPT_CODES.has(this.auth.departmentCode() ?? ''))
      return '僅財務管理部可註記支票支付狀態';
    if (task.status !== 'pending' && task.status !== 'approved')
      return '只有待審核或已核准的沖銷申請可註記';
    return '';
  }

  /**
   * 是否可勾選「支票已支付」：財務管理部（FINANCE_STEP_DEPT_CODES）或 Superadmin，
   * 且單子在待審核 / 已核准狀態。範圍刻意與撥款日 / 撥款明細 / 結案一致，不含總監室 / 會計室。
   * 支票由公司直接付給廠商，不走撥款分期，僅以此旗標註記已付出。
   */
  canMarkCheckPaid(task: ApprovalTask): boolean {
    return this.checkPaidDisabledHint(task) === '';
  }

  /** checkbox 的 title：已勾選顯示勾選日期與勾選人，否則顯示 disabled 原因 */
  checkPaidTitle(task: ApprovalTask, item: WriteOffTaskDetailItem): string {
    if (item.checkPaid)
      return `已支付 ${(item.checkPaidAt ?? '').slice(0, 10)} ${item.checkPaidBy ?? ''}`.trim();
    return this.checkPaidDisabledHint(task);
  }

  /** 有支票金額的明細筆數 */
  checkItemCount(items: {checkAmount: number}[]): number {
    return items.filter(i => i.checkAmount > 0).length;
  }

  /** 已註記支票支付的明細筆數 */
  checkPaidCount(items: {checkAmount: number; checkPaid?: boolean}[]): number {
    return items.filter(i => i.checkAmount > 0 && i.checkPaid).length;
  }

  toggleCheckPaid(task: ApprovalTask, item: WriteOffTaskDetailItem, ev: Event) {
    const d = task.writeOffDetail;
    if (!d) return;
    const checked = (ev.target as HTMLInputElement).checked;

    this.checkPaymentSaving.set(true);
    this.writeOffService.updateCheckPayments(d.writeOffRequestId, {
      items: [{itemId: item.id, checkPaid: checked}],
    }).subscribe({
      next: () => {
        item.checkPaid = checked;   // 樂觀更新，避免整頁重載打斷勾選節奏
        this.checkPaymentSaving.set(false);
      },
      error: (err: HttpErrorResponse) => {
        (ev.target as HTMLInputElement).checked = !checked;
        this.errorMsg.set(err.error?.message || '更新支票支付狀態失敗。');
        this.checkPaymentSaving.set(false);
      },
    });
  }

  // ── 作廢（2026-12）────────────────────────────────────────────────────────

  /** 持 approval-tasks:void 或 Superadmin */
  readonly hasVoidPermission = computed(() =>
    this.auth.isSuperAdmin() || this.auth.hasPermission('approval-tasks:void'));

  /** 作廢送出中（鎖按鈕） */
  voiding = signal(false);

  /**
   * 是否顯示「作廢」按鈕：有權限且該類型在目前狀態可作廢（規則同後端 ApprovalVoidRules）。
   * 已撥款、底下有沖銷單等子單條件不在前端重算，按下後由後端擋並顯示原因。
   */
  canVoid(task: ApprovalTask): boolean {
    return this.hasVoidPermission() && canVoidStatus(task.applicationType, task.status);
  }

  async openVoid(task: ApprovalTask) {
    if (this.voiding()) return;
    const ref = this.modal.open(ConfirmModal, {centered: true});
    const ci = ref.componentInstance as ConfirmModal;
    ci.title = '作廢申請單';
    ci.tone = 'warning';
    ci.message = `確定要作廢這張${this.appTypeLabel[task.applicationType]}嗎？`;
    ci.detail = '作廢後無法恢復：單子會從簽核流程移除、改列於「已作廢」供查詢，系統只通知申請人。';
    ci.reasonLabel = '作廢原因';
    ci.reasonRequired = true;
    ci.reasonPlaceholder = '例：已更換廠商，改由新單申請；逾時未簽核，經雙方確認作廢';
    ci.confirmText = '確定作廢';
    let reason: string;
    try {
      reason = ((await ref.result) as {reason: string | null}).reason?.trim() ?? '';
    } catch {
      return;
    }
    if (!reason) return;

    this.errorMsg.set('');
    this.voiding.set(true);
    this.service.voidTask(this.taskId, this.applicationType, reason).subscribe({
      next: () => {
        this.voiding.set(false);
        this.reloadTask();
      },
      error: (err: HttpErrorResponse) => {
        this.voiding.set(false);
        this.errorMsg.set(err.error?.message || '作廢失敗。');
      },
    });
  }

  /** 重新載入 task（反映已撥款列鎖定 / paymentStatus 三態 / 支票支付註記）*/
  private reloadTask() {
    this.task$ = this.service.getById(this.taskId, this.applicationType).pipe(
      tap(t => { if (t) this.taskStatus.set(t.status); }),
      catchError((err: HttpErrorResponse) => { this.errorMsg.set(err.error?.message || '載入簽核作業失敗。'); return EMPTY; }),
    );
  }

  /**
   * 判斷是否可設定撥款明細：
   * - 待審核：須輪到財務簽核步驟（currentStepOrder 指向財務部步驟）
   * - 已核准：currentStepOrder 已停在流程最後一步（可能非財務，如總監室），
   *   改比對登入者自身部門是否屬財務體系，對齊後端 UpsertInstallmentsAsync 的權限判斷
   */
  canSetPaymentDate(task: ApprovalTask): boolean {
    if (this.auth.isSuperAdmin()) return true;
    if (task.status === 'approved') return this.auth.isFinanceDept();
    if (!task.flow) return false;
    const step = task.flow.steps.find(s => s.stepOrder === task.currentStepOrder);
    return !!step?.departmentCode && FINANCE_STEP_DEPT_CODES.has(step.departmentCode);
  }

  /**
   * 判斷是否顯示「預支結案」checkbox：預支沖銷申請 (write_off) 且當前步驟為財務部。
   * 母單已結案則不顯示（結案是一次性冪等動作，一條流程若設了兩個財務關卡，
   * 第二關不該再看到已無作用的勾選框）—— 改由 relatedAlreadyClosed() 顯示唯讀提示。
   */
  canCloseAdvance(task: ApprovalTask): boolean {
    if (task.applicationType !== 'write_off') return false;
    if (task.writeOffDetail?.advanceIsClosed || task.writeOffDetail?.pendingClose) return false;
    if (this.auth.isSuperAdmin()) return true;
    if (!task.flow) return false;
    const step = task.flow.steps.find(s => s.stepOrder === task.currentStepOrder);
    return !!step?.departmentCode && FINANCE_STEP_DEPT_CODES.has(step.departmentCode);
  }

  /** 判斷是否顯示「出差結案」checkbox：出差沖銷申請 (travel_write_off) 且當前步驟為財務部（規則同上） */
  canCloseTravelRequest(task: ApprovalTask): boolean {
    if (task.applicationType !== 'travel_write_off') return false;
    if (task.travelWriteOffDetail?.travelIsClosed || task.travelWriteOffDetail?.pendingClose) return false;
    if (this.auth.isSuperAdmin()) return true;
    if (!task.flow) return false;
    const step = task.flow.steps.find(s => s.stepOrder === task.currentStepOrder);
    return !!step?.departmentCode && FINANCE_STEP_DEPT_CODES.has(step.departmentCode);
  }

  /** 待審核中的沖銷單，其關聯母單是否已結案（供審核表單顯示唯讀提示，取代已無作用的 checkbox）*/
  relatedAlreadyClosed(task: ApprovalTask): boolean {
    return this.isRelatedClosure(task) && this.isClosedAfterApproval(task);
  }

  /**
   * 財務已勾選結案、但整張沖銷單尚未走完簽核 —— 結案要等最終核准才生效。
   * 供後續關卡（如總監）與財務自己看到「已登記，待核准後生效」，避免以為沒勾成功而重複操作。
   */
  closeRegistered(task: ApprovalTask): boolean {
    if (!this.isRelatedClosure(task)) return false;
    if (this.isClosedAfterApproval(task)) return false;
    const d = task.applicationType === 'write_off' ? task.writeOffDetail : task.travelWriteOffDetail;
    return !!d?.pendingClose;
  }

  /** 判斷已核准的沖銷申請是否可結案：財務部或 Superadmin，且關聯的預支/出差未結案 */
  canCloseAfterApproval(task: ApprovalTask): boolean {
    if (task.status !== 'approved') return false;
    if (!this.auth.isSuperAdmin() && !this.auth.isFinanceDept()) return false;
    if (task.applicationType === 'write_off')
      return !!task.writeOffDetail && !task.writeOffDetail.advanceIsClosed;
    if (task.applicationType === 'travel_write_off')
      return !!task.travelWriteOffDetail && !task.travelWriteOffDetail.travelIsClosed;
    return false;
  }

  /** 已核准後的沖銷申請是否已結案 */
  isClosedAfterApproval(task: ApprovalTask): boolean {
    if (task.applicationType === 'write_off')
      return !!task.writeOffDetail?.advanceIsClosed;
    if (task.applicationType === 'travel_write_off')
      return !!task.travelWriteOffDetail?.travelIsClosed;
    return false;
  }

  /**
   * 沖銷類（write_off / travel_write_off）的結案資訊呈現的是**關聯母單**（預支單 / 出差單）的狀態，
   * 沖銷單自身沒有結案概念。這兩類：卡片一律顯示（含「未結案」）且不列退款四欄
   * —— 同一組金額 / 日期在沖銷頁已以「撥款」語彙呈現，兩種標籤並存會語意混淆。
   */
  isRelatedClosure(task: ApprovalTask): boolean {
    return task.applicationType === 'write_off' || task.applicationType === 'travel_write_off';
  }

  /** 結案資訊卡標題：沖銷類需標明是哪張母單 */
  closureTitle(task: ApprovalTask): string {
    if (task.applicationType === 'write_off')        return '預支單結案資訊';
    if (task.applicationType === 'travel_write_off') return '出差單結案資訊';
    return '結案資訊';
  }

  /**
   * 加班日別的顯示文字（三值語意，2026-09 四週彈性工時）。
   * 與 overtime-request-form 的同名方法刻意各寫一份 —— 兩頁受眾不同（審核者 vs 申請人），
   * 但**級距與日別本身仍只有後端一份真相**，這裡只做文案。
   */
  overtimeDayLabel(t: ShiftDayType | null | undefined): string {
    switch (t) {
      case 'public_holiday': return '國定假日加班';
      case 'rest_day':
      case 'statutory_off':  return '假日加班';
      default:               return '平日加班';
    }
  }

  // 超出計酬上限、不計酬的時數：直接讀後端快照 `d.excessHours`（OvertimeRequest.ExcessHours），
  // **不可**在前端用 `estimatedHours - payableHours` 現場推算 —— 舊寫法對國定假日一律扣 8 小時，
  // 但那 8 小時只在「未排活動日」（來源 B）才該扣，活動日預定人力（來源 A）的申請時數本來就不含
  // 前 8 小時，會被誤扣成負值又被 max(0, …) 蓋掉，看起來「沒超時」但其實是算錯。
  // 是否為活動日預定人力屬送簽當下的事實，前端事後從 overtimeDayType 反推不出來，
  // 故 2026-09 起改由後端於送簽 / 核准當下算好存進 ExcessHours 快照，模板直接讀 `d.excessHours ?? 0`。

  /**
   * 結案 / 退款資訊（`<app-closure-info-card>` 的資料來源）。
   * - `advance` / `travel`：本申請單自身的結案狀態（六欄全空則回 null，卡片不顯示）
   * - `write_off` / `travel_write_off`：關聯母單的結案狀態，一律回傳（由 alwaysShow 顯示「未結案」）
   * 其餘類型無結案概念，回傳 null；holiday_travel 共用 TravelRequest 但不走沖銷、永不結案故排除。
   */
  closureInfo(task: ApprovalTask): {
    isClosed: boolean;
    closedAt?: string;
    refundAmount?: number;
    estimatedRefundDate?: string;
    refundedAt?: string;
  } | null {
    const d = task.applicationType === 'advance' ? task.advanceDetail
            : task.applicationType === 'travel'  ? task.travelDetail
            : null;
    const wo  = task.applicationType === 'write_off'        ? task.writeOffDetail       : null;
    const two = task.applicationType === 'travel_write_off' ? task.travelWriteOffDetail : null;
    if (!d && !wo && !two) return null;
    const info = wo
      ? {
          isClosed:            !!wo.advanceIsClosed,
          closedAt:            wo.advanceClosedAt,
          refundAmount:        wo.advanceRefundAmount,
          estimatedRefundDate: wo.estimatedRefundDate,
          refundedAt:          wo.refundedAt,
        }
      : two
      ? {
          isClosed:            !!two.travelIsClosed,
          closedAt:            two.travelClosedAt,
          refundAmount:        two.travelRefundAmount,
          estimatedRefundDate: two.estimatedRefundDate,
          refundedAt:          two.refundedAt,
        }
      : {
          isClosed:            !!d!.isClosed,
          closedAt:            d!.closedAt,
          refundAmount:        d!.refundAmount,
          estimatedRefundDate: d!.estimatedRefundDate,
          refundedAt:          d!.refundedAt,
        };
    // 沖銷類一律回傳：該頁需固定呈現關聯母單的已結案 / 未結案（元件 alwaysShow）
    if (wo || two) return info;
    const hasAny = info.isClosed
      || (info.refundAmount != null && info.refundAmount > 0)
      || !!info.estimatedRefundDate
      || !!info.refundedAt;
    return hasAny ? info : null;
  }

  /** 金額歷程：advance / travel 為本單、兩種沖銷為其關聯母單；其餘類型無（假日執行活動 ledger 為 null） */
  settlementLedger(task: ApprovalTask): SettlementLedger | null {
    switch (task.applicationType) {
      case 'advance':          return task.advanceDetail?.settlementLedger ?? null;
      case 'travel':           return task.travelDetail?.settlementLedger ?? null;
      case 'write_off':        return task.writeOffDetail?.settlementLedger ?? null;
      case 'travel_write_off': return task.travelWriteOffDetail?.settlementLedger ?? null;
      default:                 return null;
    }
  }

  ledgerTitle(task: ApprovalTask): string {
    return task.applicationType === 'write_off' ? '預支單金額歷程'
         : task.applicationType === 'travel_write_off' ? '出差單金額歷程'
         : '金額歷程';
  }

  closeCaseLoading = signal(false);

  /** 執行結案 */
  closeCase(task: ApprovalTask) {
    const type = task.applicationType as 'write_off' | 'travel_write_off';
    this.closeCaseLoading.set(true);
    this.service.closeCase(task.id, type).pipe(
      catchError((err: HttpErrorResponse) => {
        this.closeCaseLoading.set(false);
        this.errorMsg.set(err.error?.message || '結案失敗');
        return EMPTY;
      }),
    ).subscribe(() => {
      this.closeCaseLoading.set(false);
      // 重新載入 task 資料
      this.task$ = this.service.getById(this.taskId, this.applicationType).pipe(
        tap(t => { if (t) this.taskStatus.set(t.status as TaskStatus); }),
      );
    });
  }

  /** 列印請款單 PDF */
  printPaymentPdf(task: ApprovalTask) {
    this.paymentPdfService.printPaymentRequest(task);
  }

  /** 列印預支申請表 PDF */
  printAdvancePdf(task: ApprovalTask) {
    if (!task.advanceDetail) return;
    this.advanceService.getById(task.advanceDetail.advanceRequestId).subscribe({
      next: r => {
        this.advancePdfService.printAdvanceRequest(
          r,
          task.submittedBy,
          task.approvalRecords ?? [],
          task.flow,
          task.submittedBySignatureUrl,
        );
      },
      error: () => {
        this.errorMsg.set('載入預支申請資料失敗，無法匯出 PDF。');
      },
    });
  }

  /** 列印預支沖銷申請表 PDF */
  printWriteOffPdf(task: ApprovalTask) {
    if (!task.writeOffDetail) return;
    this.writeOffService.getById(task.writeOffDetail.writeOffRequestId).subscribe({
      next: r => {
        this.writeOffPdfService.printWriteOff(
          r,
          task.submittedBy,
          task.approvalRecords ?? [],
          task.flow,
          task.submittedBySignatureUrl,
          task.writeOffDetail?.refundedAt,
          task.writeOffDetail?.refundedBySignatureUrl,
        );
      },
      error: () => {
        this.errorMsg.set('載入預支沖銷申請資料失敗，無法匯出 PDF。');
      },
    });
  }

  /** 列印出差預支申請表 PDF */
  printTravelPdf(task: ApprovalTask) {
    if (!task.travelDetail) return;
    this.travelService.getById(task.travelDetail.travelRequestId).subscribe({
      next: r => {
        this.travelPdfService.printTravelRequest(
          r,
          task.submittedBy,
          task.approvalRecords ?? [],
          task.flow,
          task.submittedBySignatureUrl,
        );
      },
      error: () => {
        this.errorMsg.set('載入出差預支申請資料失敗，無法匯出 PDF。');
      },
    });
  }

  /** 列印假日執行活動申請表 PDF（與出差共用 TravelRequest，但版面與津貼欄位不同） */
  printHolidayTravelPdf(task: ApprovalTask) {
    if (!task.travelDetail) return;
    this.holidayTravelService.getById(task.travelDetail.travelRequestId).subscribe({
      next: r => {
        this.holidayTravelPdfService.printHolidayTravelRequest(
          r,
          task.submittedBy,
          task.approvalRecords ?? [],
          task.flow,
          task.submittedBySignatureUrl,
        );
      },
      error: () => {
        this.errorMsg.set('載入假日執行活動申請資料失敗，無法匯出 PDF。');
      },
    });
  }

  /** 列印出差請款申請表 PDF */
  printTravelPaymentPdf(task: ApprovalTask) {
    if (!task.travelPaymentDetail) return;
    this.travelPaymentService.getById(task.travelPaymentDetail.travelPaymentRequestId).subscribe({
      next: r => {
        this.travelPaymentPdfService.printTravelPaymentRequest(
          r,
          task.submittedBy,
          task.approvalRecords ?? [],
          task.flow,
          task.submittedBySignatureUrl,
          undefined,
        );
      },
      error: () => {
        this.errorMsg.set('載入出差請款申請資料失敗，無法匯出 PDF。');
      },
    });
  }

  /** 列印出差沖銷申請表 PDF */
  printTravelWriteOffPdf(task: ApprovalTask) {
    if (!task.travelWriteOffDetail) return;
    this.travelWriteOffService.getById(task.travelWriteOffDetail.travelWriteOffRequestId).subscribe({
      next: r => {
        this.travelWriteOffPdfService.printTravelWriteOff(
          r,
          task.submittedBy,
          task.approvalRecords ?? [],
          task.flow,
          task.submittedBySignatureUrl,
        );
      },
      error: () => {
        this.errorMsg.set('載入出差沖銷申請資料失敗，無法匯出 PDF。');
      },
    });
  }

  printPreReviewPdf(task: ApprovalTask) {
    if (!task.preReviewDetail) return;
    this.preReviewPdfService.printPreReviewRequest(task);
  }

  /** 計算陣列中指定數值欄位的加總 */
  sumField<T>(items: T[], field: keyof T): number {
    return items.reduce((acc, item) => acc + (item[field] as unknown as number), 0);
  }

  /** 追加預支批次標籤（與詳情頁 / PDF 共用同一份定義） */
  readonly roundLabel = roundLabel;

  /** 明細列是否為該批次第一列（同批次第二列起批次欄留白） */
  isFirstOfRound(items: {roundNo: number}[], index: number): boolean {
    return index === 0 || items[index - 1].roundNo !== items[index].roundNo;
  }

  submit(task: ApprovalTask) {
    if (this.taskStatus() !== 'pending') return;
    if (this.submitting()) return;   // 方法層再擋一次（連點的第二下可能早於變更偵測）
    const action = this.form.value.action as TaskStatus;
    const note   = this.form.value.reviewNote?.trim() ?? '';
    const estimatedRefundDate = this.form.value.estimatedRefundDate || undefined;
    const refundedAt = this.form.value.refundedAt || undefined;
    const closeAdvance = this.form.value.closeAdvance ?? false;
    if ((action === 'rejected' || action === 'returned') && !note) {
      this.showNoteError = true;
      return;
    }
    this.showNoteError = false;

    // 撥款類 + 財務步驟核准：撥款明細必填，與審核一起送出
    let installments: InstallmentInput[] | undefined;
    if (action === 'approved' && this.isInstallmentApp(task) && this.canSetPaymentDate(task)) {
      this.installmentsError.set('');
      const editor = this.installmentsEditor();
      if (!editor) {
        this.installmentsError.set('請填寫撥款明細。');
        return;
      }
      if (!editor.valid()) {
        this.installmentsError.set(
          editor.sumValid()
            ? '請填妥所有預計撥款日與金額。'
            : `各筆金額加總（${editor.sum().toFixed(2)}）需等於應撥總額（${this.getInstallmentTotal(task).toFixed(2)}）。`);
        editor.markAllAsTouched();
        return;
      }
      installments = editor.value();
    }

    this.errorMsg.set('');
    this.submitting.set(true);
    this.service.review(this.taskId, this.applicationType, action, note, estimatedRefundDate, refundedAt, closeAdvance, installments).subscribe({
      // 成功後導頁，維持鎖定狀態（不解鎖，避免導頁前的殘留點擊再送一次）
      next: () => this.router.navigate(['/admin/approval-tasks'], {queryParams: this.reviewedQueryParams}),
      error: (err: HttpErrorResponse) => {
        this.submitting.set(false);
        this.errorMsg.set(err.error?.message || '審核失敗，請稍後再試。');
      },
    });
  }
}
