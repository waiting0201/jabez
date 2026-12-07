import {ChangeDetectorRef, Component, inject, OnInit, signal} from '@angular/core';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {AbstractControl, FormArray, FormBuilder, FormsModule, ReactiveFormsModule, Validators} from '@angular/forms';
import {DecimalPipe} from '@angular/common';
import {DomSanitizer} from '@angular/platform-browser';
import {HttpErrorResponse} from '@angular/common/http';
import {firstValueFrom} from 'rxjs';
import {ToastrService} from 'ngx-toastr';
import {convertHeicIfNeeded, heicFailedMessage} from '@shared/utils/heic';
import {NgbModal} from '@ng-bootstrap/ng-bootstrap';
import {FilePreviewModal, PreviewFileData} from '../../../../../shared/components/file-preview-modal';
import {isWebcamSupported, openWebcamCapture} from '../../../../../shared/components/webcam-capture-modal';
import {SubmitSuccessModal} from '../../../../../shared/components/submit-success-modal';
import {DesignatedReviewersPicker, DesignatedReviewerPayload} from '../../../../../shared/components/designated-reviewers-picker/designated-reviewers-picker';
import {TravelWriteOffRequestService} from '../../services/travel-write-off-request.service';
import {PaymentRequestService, OcrItem} from '../../../payment-requests/services/payment-request.service';
import {
  buyerTaxIdPayload, invoiceBuyerTaxIdValidator, resolveOcrBuyerTaxId, validateInvoiceBuyer,
} from '../../../../../shared/utils/invoice-buyer-validator';
import {InvoiceBuyerTaxId} from '../../../../../shared/components/invoice-buyer-tax-id';
import {TravelSummary, ITEM_CATEGORIES, DesignatedReviewer} from '../../models/travel-write-off-request.model';
import {JobTitleService} from '../../../job-titles/services/job-title.service';
import {UserService} from '../../../users/services/user.service';
import {ApprovalService} from '../../../approvals/services/approval.service';
import {DepartmentService} from '../../../departments/services/department.service';
import {JobTitleLookup} from '../../../job-titles/models/job-title.model';
import {UserLookup} from '../../../users/models/user.model';
import {ApprovalFlowStepSummary} from '../../../approvals/models/approval.model';
import {Department} from '../../../departments/models/department.model';

import {ScrollIntoViewDirective} from '@shared/directives/scroll-into-view.directive';
import {MAX_REQUEST_DATE, MIN_REQUEST_DATE} from '@shared/utils/date-bounds';
import {saveErrorMessage, uploadTooLargeMessage} from '@shared/utils/upload-error';

@Component({
  selector: 'app-travel-write-off-form',
  templateUrl: './travel-write-off-form.html',
  imports: [ReactiveFormsModule, FormsModule, RouterLink, DecimalPipe, FilePreviewModal, DesignatedReviewersPicker, ScrollIntoViewDirective, InvoiceBuyerTaxId],
})
export class TravelWriteOffForm implements OnInit {
  private fb             = inject(FormBuilder);
  private toastr = inject(ToastrService);
  private service        = inject(TravelWriteOffRequestService);
  private paymentService = inject(PaymentRequestService);
  private jobTitleSvc    = inject(JobTitleService);
  private userSvc        = inject(UserService);
  private approvalSvc    = inject(ApprovalService);
  private deptSvc        = inject(DepartmentService);
  private route          = inject(ActivatedRoute);
  private router         = inject(Router);
  private cdr            = inject(ChangeDetectorRef);
  private modal          = inject(NgbModal);
  private sanitizer      = inject(DomSanitizer);

  /** 瀏覽器支援鏡頭擷取時才顯示「用鏡頭拍攝」按鈕 */
  readonly webcamSupported = isWebcamSupported();

  /**
   * 「已存在於後端的沖銷單 ID」：編輯模式進場即有；新增模式在 create 成功後填入。
   * 有值即代表後續儲存 / 送出一律走 update，不會再建一張新單。
   */
  editId: number | null = null;
  /** 路由模式旗標（僅影響版面呈現），create 成功後不改動 */
  isEdit = false;
  /** 儲存 / 送出進行中：鎖按鈕 + spinner，避免 multipart 上傳期間連按建出多張單（見 docs/frontend-design.md §8.4.1） */
  saving = signal(false);
  /** 日期欄位合理範圍：擋民國年誤植（見 shared/utils/date-bounds.ts） */
  readonly minDate = MIN_REQUEST_DATE;
  readonly maxDate = MAX_REQUEST_DATE;

  /** 選擇的出差申請 ID（新增模式中由使用者選擇） */
  selectedTravelId: number | null = null;

  /** 已核准的出差申請清單（供新增模式下拉選擇） */
  travelRequests = signal<TravelSummary[]>([]);

  /** 選中的出差申請摘要（供右側顯示金額資訊） */
  get selectedTravel(): TravelSummary | null {
    return this.travelRequests().find(a => a.id === this.selectedTravelId) ?? null;
  }
  loadingTravels = true;

  /** 編輯模式時顯示的出差申請資訊（唯讀） */
  editModeTravelNo = '';
  editModeDestination = '';
  editModeDateRange = '';
  editModeTravelGrandTotal = 0;
  editModeTravelWrittenOffTotal = 0;

  errorMsg = signal('');
  categories = ITEM_CATEGORIES;

  /** 指定審核者相關 */
  hasDesignatedStep = false;
  /** 流程中所有 useApplicantDesignated=true 的步驟（傳給 picker） */
  designatedSteps: ApprovalFlowStepSummary[] = [];
  jobTitles: JobTitleLookup[] = [];
  allUsers: UserLookup[] = [];
  departments: Department[] = [];
  /** 編輯回填給 picker 的 initial（含 approvalStepOrder / selectedDepartmentId） */
  pickerInitial: DesignatedReviewer[] = [];
  /** picker 每次 change 後存放最新 payload，送出時使用 */
  private _pickerPayload: DesignatedReviewerPayload[] = [];
  /** 被抑制（部門最高層級 → 自動略過）的指定步驟 stepOrder，驗證時排除 */
  private _suppressedSteps: number[] = [];

  onPickerChange(payload: DesignatedReviewerPayload[]) {
    this._pickerPayload = payload;
  }

  onSuppressedSteps(stepOrders: number[]) {
    this._suppressedSteps = stepOrders;
  }

  getUserName(userId: string | null): string {
    if (!userId) return '—';
    return this.allUsers.find(u => u.id === userId)?.name ?? userId;
  }

  /** invoice id → File 物件（新上傳的檔案） */
  fileMap = new Map<string, File>();

  /** IDs of rows currently being OCR-processed */
  ocrLoadingIds = new Set<string>();
  get isAnyOcrPending(): boolean { return this.ocrLoadingIds.size > 0; }

  /** 發票買方抬頭/統編驗證警告（key = 列 id，value = 警告訊息）；僅供顯示，不阻擋送出 */
  invoiceWarnings = new Map<string, string>();

  /**
   * 使用者對買方警告勾選「確認無誤」的列 id。
   * OCR 誤判（抬頭缺字 / 手寫誤讀）時讓使用者自行放行，警告由紅字轉為灰字已確認樣式。
   * 與警告本身一樣**僅供顯示**：不阻擋送出、不寫入 DB、重開草稿不重現。
   */
  invoiceConfirmed = new Set<string>();

  /** 警告列的「確認無誤」勾選切換 */
  toggleInvoiceConfirm(rowId: string, event: Event) {
    (event.target as HTMLInputElement).checked
      ? this.invoiceConfirmed.add(rowId)
      : this.invoiceConfirmed.delete(rowId);
  }

  /** OCR 填值後驗證買方抬頭/統編（僅統一發票）；不符則記錄該列警告 */
  private _checkBuyer(rowId: string, item: OcrItem) {
    this.invoiceConfirmed.delete(rowId); // 同一列重新辨識 → 舊的人工確認失效
    if (item.docType !== 'invoice') { this.invoiceWarnings.delete(rowId); return; }
    const r = validateInvoiceBuyer(item.buyerName ?? '', item.buyerTaxId ?? '', item.sellerTaxId ?? '');
    if (r.level === 'warn') this.invoiceWarnings.set(rowId, r.message!);
    else this.invoiceWarnings.delete(rowId);
  }

  /** File preview modal */
  previewFile: PreviewFileData | null = null;
  openPreview(name: string, url: string) {
    this.previewFile = {name, url, safeUrl: this.sanitizer.bypassSecurityTrustResourceUrl(url)};
  }
  closePreview() { this.previewFile = null; }

  form = this.fb.group({
    note:  [''],
    items: this.fb.array([]),
  });

  get itemArray(): FormArray { return this.form.get('items') as FormArray; }
  get itemControls(): AbstractControl[] { return this.itemArray.controls; }

  get grandTotal(): number {
    return this.itemArray.controls.reduce((s, c) => s + (+(c.get('totalPrice')?.value) || 0), 0);
  }

  ngOnInit() {
    // 檢查簽核流程是否有「申請人指定審核」步驟（呼叫輕量端點，免 approvals:read 權限）
    this.approvalSvc.getActiveByType('travel_write_off').subscribe(flow => {
      const designated = (flow?.steps ?? []).filter(s => s.useApplicantDesignated);
      this.hasDesignatedStep = designated.length > 0;
      this.designatedSteps = designated;
      if (this.hasDesignatedStep) {
        this.jobTitleSvc.getLookup().subscribe({ next: jts => { this.jobTitles = jts; this.cdr.markForCheck(); } });
        this.userSvc.getLookup().subscribe({ next: users => { this.allUsers = users; this.cdr.markForCheck(); } });
        if (designated.some(s => s.designatedRequiresDepartment)) {
          this.deptSvc.getAll().subscribe({ next: d => { this.departments = d; this.cdr.markForCheck(); } });
        }
      }
      this.cdr.markForCheck();
    });

    const idParam = this.route.snapshot.paramMap.get('id');
    if (idParam) {
      // 編輯模式：載入現有出差沖銷申請
      this.isEdit = true;
      this.editId = +idParam;
      this.service.getById(this.editId).subscribe(r => {
        this.editModeTravelNo    = r.travelRequestNo;
        this.editModeDestination = r.destination;
        this.editModeDateRange   = `${r.startDate?.slice(0, 10) ?? ''} ~ ${r.endDate?.slice(0, 10) ?? ''}`;
        this.selectedTravelId    = r.travelRequestId;
        this.editModeTravelGrandTotal      = r.travelGrandTotal;
        this.editModeTravelWrittenOffTotal  = r.travelWrittenOffTotal;
        this.form.patchValue({note: r.note ?? ''});
        // 回填指定審核者清單
        if (r.designatedReviewers?.length) {
          this.pickerInitial = r.designatedReviewers;
        }
        // 回填明細行（保留既有檔案 URL）
        r.items.forEach((item, idx) => {
          this.itemArray.push(this._itemGroup(
            `existing-${item.id}`,
            item.fileName ?? '',
            item.seqNo,
            item.itemName,
            item.unitPrice,
            item.quantity,
            item.totalPrice,
            item.note ?? '',
            idx,
            '',           // 無本地 blob URL
            item.fileUrl ?? '',
          ));
          const ctrl = this.itemArray.at(idx);
          // invoiceDate 需切掉後端回傳的時間部分（"2026-03-24T00:00:00"），
          // <input type="date"> 只接受 yyyy-MM-dd，否則會顯示空白
          ctrl.patchValue({
            invoiceNo:   item.invoiceNo ?? '',
            invoiceDate: item.invoiceDate?.toString().slice(0, 10) ?? '',
            category:    item.category,
            buyerTaxId:         item.buyerTaxId ?? '',
            noBuyerTaxId:       !!item.noBuyerTaxIdReason,
            noBuyerTaxIdReason: item.noBuyerTaxIdReason ?? '',
          });
        });
        this.cdr.markForCheck();
      });
    } else {
      // 新增模式：載入已核准的出差申請清單
      this.service.getAvailableTravels().subscribe({
        next: list => {
          this.travelRequests.set(list);
          this.loadingTravels = false;
          this.cdr.markForCheck();
        },
        error: () => {
          this.loadingTravels = false;
          this.errorMsg.set('載入出差申請清單失敗。');
          this.cdr.markForCheck();
        },
      });
    }
  }

  addItem() {
    this.itemArray.push(this._itemGroup('', '', 0, '', 0, '', 0, '', this.itemArray.length));
  }

  removeItem(i: number) {
    const ctrl = this.itemArray.at(i);
    const id  = ctrl.get('id')?.value as string;
    const url = ctrl.get('previewUrl')?.value as string;
    if (url?.startsWith('blob:')) URL.revokeObjectURL(url);
    this.fileMap.delete(id);
    this.invoiceWarnings.delete(id);
    this.invoiceConfirmed.delete(id);
    this.itemArray.removeAt(i);
  }

  /** 發票檔案上傳 — 自動新增行、OCR 辨識 */
  onFilesSelected(event: Event) {
    const input = event.target as HTMLInputElement;
    if (!input.files?.length) return;
    const rawFiles = Array.from(input.files);
    input.value = '';
    return this.processInvoiceFiles(rawFiles);
  }

  /** 用鏡頭拍攝發票：拍好的 JPEG 與選檔走同一條 HEIC 轉檔 / OCR 流程 */
  async openWebcam() {
    const files = await openWebcamCapture(this.modal);
    if (files.length) await this.processInvoiceFiles(files);
  }

  async processInvoiceFiles(rawFiles: File[]) {

    const files = (await Promise.all(rawFiles.map(f => this._convertHeicIfNeeded(f))))
      .filter((f): f is File => f !== null);
    if (!files.length) return;

    const entries = files.map(file => {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2)}`;
      const previewUrl = URL.createObjectURL(file);
      this.ocrLoadingIds.add(id);
      this.fileMap.set(id, file);
      this.itemArray.push(this._itemGroup(id, file.name, 0, '', 0, '', 0, '', this.itemArray.length, previewUrl));
      return {id, file};
    });

    // OCR 辨識（並行；一張圖只辨識一張發票 → 一列）
    await Promise.all(entries.map(async ({id, file}) => {
      try {
        const results = await firstValueFrom(this.paymentService.ocrInvoice(file));
        const idx = this.itemArray.controls.findIndex(c => c.get('id')?.value === id);
        // 辨識結果填入 placeholder 列（多張發票請分開拍 / 上傳，2026-10-20 關閉一圖多列展開）
        if (results.length >= 1 && idx >= 0) {
          this.itemArray.controls[idx].patchValue({
            invoiceNo:   results[0].invoiceNo ?? '',
            invoiceDate: results[0].invoiceDate ?? '',
            unitPrice:   results[0].amount ?? 0,
            totalPrice:  results[0].amount ?? 0,
            quantity:    '1式',
            ...(results[0].docType === 'ticket' ? { note: '票號' } : {}),
            buyerTaxId:  results[0].docType === 'invoice'
              ? resolveOcrBuyerTaxId(results[0].buyerName ?? '', results[0].buyerTaxId ?? '', results[0].sellerTaxId ?? '')
              : '',
          });
          this._checkBuyer(id, results[0]);
        }
      } catch {
        // OCR 失敗 — 保留空白欄位
      } finally {
        // OCR 辨識完成（無論成功或失敗）立即標記該列 touched，讓漏填的必填欄位馬上顯示紅框，
        // 避免使用者不知道表單無效、送出按鈕鎖住卻找不到原因
        this.itemArray.controls.find(c => c.get('id')?.value === id)?.markAllAsTouched();
        this.ocrLoadingIds.delete(id);
        this.cdr.markForCheck();
      }
    }));
  }

  /**
   * HEIC/HEIF → JPEG（iPhone 預設格式，瀏覽器無法顯示）。共用 shared/utils/heic：
   * 轉不了就提示並回 null（拒收），不可再把 HEIC 原檔送出 —— 存進去後就無法線上預覽。
   */
  private async _convertHeicIfNeeded(file: File): Promise<File | null> {
    try {
      return await convertHeicIfNeeded(file);
    } catch {
      this.toastr.error(heicFailedMessage(file.name), '無法轉換圖片');
      return null;
    }
  }

  calcTotal(ctrl: AbstractControl) {
    const unitPrice = +(ctrl.get('unitPrice')?.value) || 0;
    const qtyStr = (ctrl.get('quantity')?.value ?? '').toString();
    const qtyNum = parseFloat(qtyStr) || 0;
    const total = Math.round(unitPrice * qtyNum);
    ctrl.get('totalPrice')?.setValue(total, {emitEvent: false});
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
    if (this.itemArray.length === 0) return;
    if (!this.isEdit && !this.selectedTravelId) {
      this.errorMsg.set('請選擇出差單。');
      return;
    }
    const fd = this._buildFormData();
    const tooLarge = uploadTooLargeMessage(fd);
    if (tooLarge) { this.errorMsg.set(tooLarge); return; }
    this.errorMsg.set('');
    this.saving.set(true);
    // 判斷依據是「後端已有這張單」，不是路由模式：create 成功後重送必須走 update
    const obs = this.editId
      ? this.service.update(this.editId, fd)
      : this.service.create(fd);
    obs.subscribe({
      next: () => this.router.navigate(['/admin/travel-write-off-requests']),
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.errorMsg.set(saveErrorMessage(err, '儲存失敗，請稍後再試。'));
      },
    });
  }

  /** 送出申請（先儲存再將狀態改為 pending） */
  submitForApproval() {
    if (this.saving()) return;
    if (this.itemArray.length === 0) return;
    if (!this.isEdit && !this.selectedTravelId) {
      this.errorMsg.set('請選擇出差單。');
      return;
    }
    // 流程含「申請人指定審核」步驟時，每個 designated step 至少需要 1 位指定審核者（fail-fast，避免送出後才被後端擋下）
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
    const fd = this._buildFormData();
    const tooLarge = uploadTooLargeMessage(fd);
    if (tooLarge) { this.errorMsg.set(tooLarge); return; }
    this.errorMsg.set('');
    this.saving.set(true);
    const save$ = this.editId
      ? this.service.update(this.editId, fd)
      : this.service.create(fd);
    save$.subscribe({
      next: saved => {
        // 草稿已建立 → 記住 ID，後續重送走 update，避免同一筆沖銷被建成兩張單
        this.editId = saved.id;
        this.service.submit(saved.id).subscribe({
          next: () => {
            this.saving.set(false);
            this._onSubmitted(['/admin/travel-write-off-requests']);
          },
          error: (err: HttpErrorResponse) => {
            this.saving.set(false);
            this.errorMsg.set(
              saveErrorMessage(err, '送出失敗，請稍後再試。') + '（草稿已保留，修正後可直接再送出）');
          },
        });
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.errorMsg.set(saveErrorMessage(err, '儲存失敗，請稍後再試。'));
      },
    });
  }

  private _onSubmitted(target: unknown[]) {
    const ref = this.modal.open(SubmitSuccessModal, { centered: true, backdrop: 'static', keyboard: false });
    ref.componentInstance.formType = 'travel_write_off';
    ref.result.then(() => this.router.navigate(target))
              .catch(() => this.router.navigate(target));
  }

  private _buildFormData(): FormData {
    const fd = new FormData();
    fd.append('note', this.form.get('note')?.value || '');

    // 新增模式需帶入 travelRequestId
    if (!this.isEdit && this.selectedTravelId) {
      fd.append('travelRequestId', String(this.selectedTravelId));
    }

    // 指定審核者（從 picker payload 組成，含 approvalStepOrder 與 selectedDepartmentId）
    if (this._pickerPayload.length > 0) {
      fd.append('designatedReviewers', JSON.stringify(this._pickerPayload));
    }

    const itemsMeta: object[] = [];
    let fileIndex = 0;
    let sortIdx = 0;

    for (const ctrl of this.itemArray.controls) {
      const id   = ctrl.get('id')?.value;
      const file = this.fileMap.get(id);
      const meta = {
        category:    ctrl.get('category')?.value || '',
        seqNo:       itemsMeta.length + 1,   // 項次依列序自動編號
        itemName:    ctrl.get('itemName')?.value || '',
        unitPrice:   +(ctrl.get('unitPrice')?.value) || 0,
        quantity:    ctrl.get('quantity')?.value || '',
        totalPrice:  +(ctrl.get('totalPrice')?.value) || 0,
        note:        ctrl.get('note')?.value || null,
        invoiceNo:   ctrl.get('invoiceNo')?.value || null,
        invoiceDate: ctrl.get('invoiceDate')?.value || null,
        fileName:    ctrl.get('fileName')?.value || null,
        fileUrl:     ctrl.get('fileUrl')?.value || null,
        fileIndex:   file ? fileIndex : -1,
        sortOrder:   sortIdx++,
        ...buyerTaxIdPayload(ctrl),
      };
      if (file) {
        fd.append('files', file, file.name);
        fileIndex++;
      }
      itemsMeta.push(meta);
    }

    fd.append('items', JSON.stringify(itemsMeta));
    return fd;
  }

  /** 買方統編列是否渲染（統一發票格式才出現） */
  readonly showBuyerTaxIdRow = InvoiceBuyerTaxId.shouldRender;

  private _itemGroup(
    id: string, fileName: string, seqNo: number, itemName: string, unitPrice: number,
    quantity: string, totalPrice: number,
    note: string, sortOrder: number, previewUrl = '', fileUrl = ''
  ) {
    return this.fb.group({
      id:          [id || `${Date.now()}-${Math.random().toString(36).slice(2)}`],
      fileName:    [fileName],
      invoiceNo:   [''],
      invoiceDate: [''],
      category:    [''],
      seqNo:       [seqNo],
      itemName:    [itemName],
      unitPrice:   [unitPrice, [Validators.min(0)]],
      quantity:    [quantity],
      totalPrice:  [totalPrice],
      note:        [note],
      previewUrl:  [previewUrl],
      fileUrl:     [fileUrl],
      sortOrder:   [sortOrder],
      // 買方統編（2026-12）：統一發票必填且須為公司統編，或勾「無統編」填原因；規則見 invoiceBuyerTaxIdValidator
      buyerTaxId:         [''],
      noBuyerTaxId:       [false],
      noBuyerTaxIdReason: [''],
    }, { validators: invoiceBuyerTaxIdValidator });
  }
}
