import {Component, input} from '@angular/core';
import {AbstractControl, FormGroup, ReactiveFormsModule} from '@angular/forms';
import {extractUniformInvoiceNo, NO_BUYER_TAX_ID_REASON_MAX} from '../utils/invoice-buyer-validator';

/**
 * 發票明細列的「買方統編」區塊（2026-12）— 請款 / 預支沖銷 / 出差請款 / 出差沖銷四支表單共用。
 *
 * 編輯模式：發票號碼為統一發票格式時顯示，買方統編必填（須為公司統編），
 * 發票未打統編者勾「無統編」改填原因。驗證邏輯在 `invoiceBuyerTaxIdValidator`（掛在該列 FormGroup 上），
 * 本元件只負責輸入與顯示錯誤訊息。
 * 唯讀模式：有統編或無統編原因才顯示。
 *
 * `group` 需含 invoiceNo / buyerTaxId / noBuyerTaxId / noBuyerTaxIdReason 四個 control。
 */
@Component({
  selector: 'app-invoice-buyer-tax-id',
  imports: [ReactiveFormsModule],
  template: `
    @if (readonly()) {
      @if (group().get('noBuyerTaxId')?.value) {
        <span class="small text-warning-emphasis">無統編：{{ group().get('noBuyerTaxIdReason')?.value }}</span>
      } @else if (group().get('buyerTaxId')?.value) {
        <span class="small text-muted">買方統編：<span class="font-monospace">{{ group().get('buyerTaxId')?.value }}</span></span>
      }
    } @else if (isInvoice) {
      <div [formGroup]="group()" class="flex flex-wrap items-center gap-x-3 gap-y-1">
        <span class="small text-muted">買方統編<span class="text-danger">*</span></span>
        @if (!group().get('noBuyerTaxId')?.value) {
          <input class="form-control form-control-sm font-monospace w-auto"
                 style="max-width: 9rem"
                 [class.is-invalid]="showError"
                 formControlName="buyerTaxId" inputmode="numeric" maxlength="8" placeholder="8 碼統編">
        }
        <span class="form-check mb-0">
          <input type="checkbox" class="form-check-input" formControlName="noBuyerTaxId" [id]="'noTaxId-' + uid">
          <label class="form-check-label small" [for]="'noTaxId-' + uid">無統編</label>
        </span>
        @if (group().get('noBuyerTaxId')?.value) {
          <input class="form-control form-control-sm grow"
                 style="min-width: 12rem"
                 [class.is-invalid]="showError"
                 formControlName="noBuyerTaxIdReason" [maxlength]="reasonMax"
                 placeholder="請說明發票未打統編的原因">
        }
        @if (showError) {
          <span class="small text-danger w-full">{{ group().errors?.['buyerTaxId'] }}</span>
        }
      </div>
    }
  `,
})
export class InvoiceBuyerTaxId {
  group    = input.required<FormGroup>();
  readonly = input(false);

  readonly reasonMax = NO_BUYER_TAX_ID_REASON_MAX;
  readonly uid = Math.random().toString(36).slice(2);

  /** 發票號碼是否為統一發票格式（收據 / 票根 / 空白不需填統編） */
  get isInvoice(): boolean {
    return !!extractUniformInvoiceNo(this.group().get('invoiceNo')?.value);
  }

  /** 有錯誤且使用者已碰過該列（OCR 完成時整列會被標 touched）才顯示紅字 */
  get showError(): boolean {
    const g = this.group();
    return !!g.errors?.['buyerTaxId'] && (g.touched || !!g.get('invoiceNo')?.touched);
  }

  /** 父層決定要不要渲染這一列：編輯模式看是否為統一發票，唯讀模式看有沒有內容 */
  static shouldRender(g: AbstractControl, readonly: boolean): boolean {
    return readonly
      ? !!g.get('noBuyerTaxId')?.value || !!g.get('buyerTaxId')?.value
      : !!extractUniformInvoiceNo(g.get('invoiceNo')?.value);
  }
}

/**
 * 唯讀頁的發票號碼下方小字（2026-12）：「統編 28830371」或「無統編：原因」，兩者皆空不顯示。
 * 申請詳情頁 / 沖銷彙總頁 / 簽核詳情頁共用（財務審核時看得到無統編原因）。
 */
@Component({
  selector: 'app-invoice-buyer-tax-id-note',
  template: `
    @if (reason()) {
      <div class="text-warning-emphasis text-wrap" style="font-size: .75rem; font-family: inherit">無統編：{{ reason() }}</div>
    } @else if (taxId()) {
      <div class="text-muted" style="font-size: .75rem">統編 {{ taxId() }}</div>
    }
  `,
})
export class InvoiceBuyerTaxIdNote {
  taxId  = input<string | null | undefined>(null);
  reason = input<string | null | undefined>(null);
}
