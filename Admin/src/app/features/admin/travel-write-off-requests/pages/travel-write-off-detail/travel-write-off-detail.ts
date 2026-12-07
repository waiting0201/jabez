import {Component, inject, OnInit, signal} from '@angular/core';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {DatePipe, DecimalPipe} from '@angular/common';
import {DomSanitizer} from '@angular/platform-browser';
import {HttpErrorResponse} from '@angular/common/http';
import {FilePreviewModal, PreviewFileData} from '../../../../../shared/components/file-preview-modal';
import {TravelWriteOffRequestService} from '../../services/travel-write-off-request.service';
import {TravelWriteOffPdfService} from '../../services/travel-write-off-pdf.service';
import {ApprovalTaskService} from '../../../approval-tasks/services/approval-task.service';
import {ApprovalTask} from '../../../approval-tasks/models/approval-task.model';
import {TravelWriteOffRequest, APPROVAL_STATUS_LABELS, APPROVAL_STATUS_CLASSES} from '../../models/travel-write-off-request.model';
import {ApprovalTimeline} from '../../../../../shared/components/approval-timeline';
import {AdvanceSettlementLedgerComponent} from '../../../../../shared/components/advance-settlement-ledger';
import {ClosureInfoCardComponent} from '../../../../../shared/components/closure-info-card';
import {SubmitSuccessModal} from '../../../../../shared/components/submit-success-modal';
import {NgbModal} from '@ng-bootstrap/ng-bootstrap';

import {ScrollIntoViewDirective} from '@shared/directives/scroll-into-view.directive';
import {InvoiceBuyerTaxIdNote} from '../../../../../shared/components/invoice-buyer-tax-id';

@Component({
  selector: 'app-travel-write-off-detail',
  templateUrl: './travel-write-off-detail.html',
  imports: [InvoiceBuyerTaxIdNote, RouterLink, DecimalPipe, DatePipe, FilePreviewModal, ApprovalTimeline, ClosureInfoCardComponent, ScrollIntoViewDirective, AdvanceSettlementLedgerComponent],
})
export class TravelWriteOffDetail implements OnInit {
  private service     = inject(TravelWriteOffRequestService);
  private pdfService  = inject(TravelWriteOffPdfService);
  private taskService = inject(ApprovalTaskService);
  private route       = inject(ActivatedRoute);
  private router      = inject(Router);
  private sanitizer   = inject(DomSanitizer);
  private modal       = inject(NgbModal);

  /** File preview modal */
  previewFile: PreviewFileData | null = null;
  openPreview(name: string, url: string) {
    this.previewFile = {name, url, safeUrl: this.sanitizer.bypassSecurityTrustResourceUrl(url)};
  }
  closePreview() { this.previewFile = null; }

  request      = signal<TravelWriteOffRequest | null>(null);
  approvalTask = signal<ApprovalTask | null>(null);
  submitting   = signal(false);
  errorMsg     = signal('');

  readonly statusLabel = APPROVAL_STATUS_LABELS;
  readonly statusClass = APPROVAL_STATUS_CLASSES;

  ngOnInit() {
    const id = +this.route.snapshot.paramMap.get('id')!;
    this.loadData(id);
  }

  private loadData(id: number) {
    this.service.getById(id).subscribe(r => this.request.set(r));
    this.taskService.getById(id, 'travel_write_off').subscribe({
      next: t  => this.approvalTask.set(t),
      error: () => {}, // 草稿狀態尚無簽核任務
    });
  }

  /** 送出申請（draft → pending） */
  submit() {
    const r = this.request();
    if (!r) return;
    if (confirm('確定要送出出差預支沖銷申請嗎？送出後將進入簽核流程。')) {
      this.submitting.set(true);
      this.errorMsg.set('');
      this.service.submit(r.id).subscribe({
        next: updated => {
          this.request.set(updated);
          this.submitting.set(false);
          this.loadData(r.id);
          const ref = this.modal.open(SubmitSuccessModal, { centered: true, backdrop: 'static', keyboard: false });
          ref.componentInstance.formType = 'travel_write_off';
        },
        error: (err: HttpErrorResponse) => {
          this.errorMsg.set(err.error?.message || '送出失敗，請稍後再試。');
          this.submitting.set(false);
        },
      });
    }
  }

  get pdfLoading() { return this.pdfService.pdfLoading; }

  /** 列印出差沖銷申請表 PDF */
  printTravelWriteOff() {
    const r = this.request();
    const t = this.approvalTask();
    if (r) this.pdfService.printTravelWriteOff(r, r.submittedBy ?? '', t?.approvalRecords ?? [], t?.flow, t?.submittedBySignatureUrl);
  }

  /** 刪除申請（僅 draft） */
  delete() {
    const r = this.request();
    if (!r) return;
    if (confirm('確定要刪除此出差預支沖銷申請嗎？此操作無法復原。')) {
      this.service.delete(r.id).subscribe({
        next: () => this.router.navigate(['/admin/travel-write-off-requests']),
        error: (err: HttpErrorResponse) => this.errorMsg.set(err.error?.message || '刪除失敗。'),
      });
    }
  }
}
