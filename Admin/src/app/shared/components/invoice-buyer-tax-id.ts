import {Component, input} from '@angular/core';
import {AbstractControl, FormGroup, ReactiveFormsModule} from '@angular/forms';
import {buyerTaxIdCheckApplies, buyerTaxIdError, companyTitleOf, extractUniformInvoiceNo} from '../utils/invoice-buyer-validator';

/**
 * 發票明細列的「買方統編」區塊（2026-12）— 請款 / 預支沖銷 / 出差請款 / 出差沖銷四支表單共用。
 *
 * 編輯模式：發票號碼為統一發票格式時顯示。統編空白或不是公司統編 → **立即**紅框＋紅字警示（不等 touched），
 * 但**不擋儲存 / 送出**（2026-12-08：水電 / 電信帳單可能為房東或個人名義、本來就沒有公司統編）；
 * 統編正確時旁邊顯示對應公司抬頭。原「無統編＋原因」勾選已移除。
 * 唯讀模式：有統編或舊單「無統編原因」才顯示。
 *
 * `group` 需含 invoiceNo / buyerTaxId 兩個 control（舊單唯讀顯示另讀 noBuyerTaxIdReason，可無）。
 */
@Component({
  selector: 'app-invoice-buyer-tax-id',
  imports: [ReactiveFormsModule],
  template: `
    @if (readonly()) {
      @if (group().get('noBuyerTaxIdReason')?.value) {
        <span class="small text-warning-emphasis">無統編：{{ group().get('noBuyerTaxIdReason')?.value }}</span>
      } @else if (group().get('buyerTaxId')?.value) {
        <span class="small" [class.text-muted]="!warning" [class.text-danger]="!!warning">買方統編：<span class="font-monospace">{{ group().get('buyerTaxId')?.value }}</span></span>
      }
    } @else if (isInvoice) {
      <div [formGroup]="group()" class="flex flex-wrap items-center gap-x-3 gap-y-1">
        <span class="small text-muted">買方統編</span>
        <input class="form-control form-control-sm font-monospace w-auto"
               style="max-width: 9rem"
               [class.is-invalid]="!!warning"
               formControlName="buyerTaxId" inputmode="numeric" maxlength="8" placeholder="8 碼統編">
        @if (title) {
          <span class="small text-muted">{{ title }}</span>
        }
        @if (warning) {
          <span class="small text-danger w-full">
            <svg class="sa-icon" style="stroke: currentColor; width: .9em; height: .9em; vertical-align: -.1em"><use href="/assets/icons/sprite.svg#alert-triangle"></use></svg> {{ warning }}<span class="text-muted">（仍可送出，財務審核時會看到此提醒）</span>
          </span>
        }
      </div>
    }
  `,
})
export class InvoiceBuyerTaxId {
  group    = input.required<FormGroup>();
  readonly = input(false);

  /** 發票號碼是否為統一發票格式（收據 / 票根 / 空白不需填統編） */
  get isInvoice(): boolean {
    return !!extractUniformInvoiceNo(this.group().get('invoiceNo')?.value);
  }

  /** 警示訊息（null ＝ 無警示）；即時顯示、不擋送出 */
  get warning(): string | null {
    const g = this.group();
    return buyerTaxIdError(g.get('invoiceNo')?.value, g.get('buyerTaxId')?.value);
  }

  /** 統編命中白名單時的公司抬頭 */
  get title(): string | null {
    return companyTitleOf(this.group().get('buyerTaxId')?.value);
  }

  /** 父層決定要不要渲染這一列：編輯模式看是否為統一發票，唯讀模式看有沒有內容 */
  static shouldRender(g: AbstractControl, readonly: boolean): boolean {
    return readonly
      ? !!g.get('noBuyerTaxIdReason')?.value || !!g.get('buyerTaxId')?.value
      : !!extractUniformInvoiceNo(g.get('invoiceNo')?.value);
  }
}

/**
 * 唯讀頁的發票號碼下方小字（2026-12）：「統編 28830371」或舊單「無統編：原因」；
 * 統一發票且統編空白 / 非公司統編時改顯示紅字警示（2026-12-08，供財務審核）。
 * 申請詳情頁 / 沖銷彙總頁 / 簽核詳情頁共用。
 * 帶 `submittedAt`：欄位上線前送簽的歷史單不提示（見 BUYER_TAX_ID_SINCE）。
 */
@Component({
  selector: 'app-invoice-buyer-tax-id-note',
  template: `
    @if (reason()) {
      <div class="text-warning-emphasis text-wrap" style="font-size: .75rem; font-family: inherit">無統編：{{ reason() }}</div>
    } @else if (warning) {
      <div class="text-danger text-wrap" style="font-size: .75rem; font-family: inherit">
        <svg class="sa-icon" style="stroke: currentColor; width: .9em; height: .9em; vertical-align: -.1em"><use href="/assets/icons/sprite.svg#alert-triangle"></use></svg> {{ taxId() ? '統編 ' + taxId() + ' 非公司統編' : '無公司統編' }}
      </div>
    } @else if (taxId()) {
      <div class="text-muted" style="font-size: .75rem">統編 {{ taxId() }}</div>
    }
  `,
})
export class InvoiceBuyerTaxIdNote {
  invoiceNo   = input<string | null | undefined>(null);
  taxId       = input<string | null | undefined>(null);
  reason      = input<string | null | undefined>(null);
  submittedAt = input<string | Date | null | undefined>(null);

  get warning(): boolean {
    return buyerTaxIdCheckApplies(this.submittedAt()) && !!buyerTaxIdError(this.invoiceNo(), this.taxId());
  }
}
