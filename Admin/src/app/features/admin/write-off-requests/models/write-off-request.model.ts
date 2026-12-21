import type {SettlementLedger} from '@shared/models/settlement-ledger.model';
import {AdvanceRequest, AdvanceRequestItem, AdvanceRound} from '../../advance-requests/models/advance-request.model';
import {InstallmentDto, PaymentInstallmentStatus, WriteOffReturnedCash, WriteOffRound} from '../../approval-tasks/models/approval-task.model';

export type {WriteOffRound};

export type ApprovalStatus = 'draft' | 'pending' | 'approved' | 'rejected' | 'returned' | 'voided';

export const APPROVAL_STATUS_LABELS: Record<ApprovalStatus, string> = {
  draft:    '草稿',
  pending:  '待審核',
  approved: '已核准',
  rejected: '已拒絕',
  voided:   '已作廢',
  returned: '退回修改',
};

export const APPROVAL_STATUS_CLASSES: Record<ApprovalStatus, string> = {
  draft:    'bg-blue-subtle text-blue-emphasis',
  pending:  'bg-warning-subtle text-warning-emphasis',
  approved: 'bg-success-subtle text-success',
  rejected: 'bg-danger-subtle text-danger',
  voided:   'bg-secondary-subtle text-secondary line-through',
  returned: 'bg-secondary-subtle text-secondary',
};

export interface WriteOffItem {
  id: number;
  category: string;
  seqNo: number;
  itemName: string;
  unitPrice: number;
  quantity: string;
  totalPrice: number;
  cashAmount: number;
  checkAmount: number;
  note?: string;
  invoiceNo?: string;
  invoiceDate?: string;  // 發票日期（YYYY-MM-DD）
  buyerTaxId?: string | null;          // 買方統編（2026-12，統一發票必填）
  noBuyerTaxIdReason?: string | null;  // 「無統編」原因（與 buyerTaxId 擇一）
  fileName?: string;
  fileUrl?: string;
  sortOrder: number;
  /** 支票已由公司直接付給廠商（財務於簽核頁勾選）*/
  checkPaid?: boolean;
  checkPaidAt?: string;
  checkPaidBy?: string;
}

export interface DesignatedReviewer {
  id?: number;
  reviewerId: string;
  reviewerName?: string;
  stepOrder: number;
  approvalStepOrder?: number;           // 此 designee 屬於哪個 designated step 的 stepOrder
  selectedDepartmentId?: number | null; // 需選部門時的選定部門
  status?: string;
  reviewedAt?: string;
  comment?: string;
}

export interface WriteOffRequest extends WriteOffReturnedCash {
  id: number;
  /** 送簽時才取號，草稿為 null */
  requestNo: string | null;
  advanceRequestId: number;
  advanceRequestNo: string;
  writeOffNo: number;
  projectCode: string;
  projectName: string;
  activityName: string;
  activityPeriod: string;
  cashTotal: number;
  checkTotal: number;
  grandTotal: number;
  note?: string;
  approvalStatus: ApprovalStatus;
  submittedBy?: string;
  createdAt: string;
  submittedAt: string | null;   // 送簽日期（申請日期）；草稿為 null
  reviewedAt?: string;
  reviewNote?: string;
  items: WriteOffItem[];
  designatedReviewers?: DesignatedReviewer[];
  advanceGrandTotal: number;
  advanceWrittenOffTotal: number;
  /** 關聯預支單的月結（支票）預支；現金 ＝ 總額 − 月結 */
  advanceCheckTotal?: number;
  /** 本單之前已核准沖銷的月結合計（範圍同 advanceWrittenOffTotal） */
  advanceWrittenOffCheckTotal?: number;
  /** 關聯預支單撥款明細的應撥總額 ＝ 現金預支 ＋ 月結應撥（有已核准沖銷即改用沖銷月結實際金額；後端 AdvancePayable 單一真相，僅單筆詳情帶入）*/
  advancePayableTotal?: number | null;
  /** 上述應撥總額中的月結部分 */
  advancePayableCheckTotal?: number | null;
  advanceIsClosed: boolean;
  /** 關聯預支單的結案時間 */
  advanceClosedAt?: string;
  /** 以下兩個日期皆為**關聯預支單**的退款日期（後端取自 AdvanceRequest） */
  estimatedRefundDate?: string;
  refundedAt?: string;
  /** 關聯預支單的應退差額（系統自動計算） */
  advanceRefundAmount?: number;
  /** 關聯預支單的實際退款金額（財務手動填入） */
  advanceRefundedAmount?: number;

  /** 關聯母單的金額歷程（後端單一真相） */
  settlementLedger?: SettlementLedger | null;
  /** 整單批次附件（照片 / PDF） */
  attachments?: import('../../approval-tasks/models/approval-task.model').AttachmentItem[];
  /** 關聯預支單的各預支批次（含追加）*/
  advanceRounds?: AdvanceRound[];
  /** 同一預支單底下各次沖銷 */
  writeOffHistory?: WriteOffRound[];
  /** 關聯預支單的全批次費用明細（分類對照 / 預支明細唯讀卡） */
  advanceItems?: AdvanceRequestItem[];
  /** 本次沖銷造成的超支增額 = 財務應排的差額撥款（現金超支增額、補撥同仁，月結不計；後端算好帶回） */
  refundDue?: number;
  /** refundDue 之中補撥給同仁的部分；refundDue − 本值 ＝ 月結超支、付給廠商 */
  refundDueToEmployee?: number;
  /** 本沖銷單的差額撥款分期（SUM 須等於 refundDue）*/
  installments?: InstallmentDto[];
  paymentStatus?: PaymentInstallmentStatus;
  /** 關聯預支單的撥款分期（唯讀對照）*/
  advanceInstallments?: InstallmentDto[];
  advancePaymentStatus?: PaymentInstallmentStatus;
}

/**
 * 依預支單彙總檢視：一張預支單的完整資訊 + 該單底下全部沖銷單的完整資訊。
 * 由清單母層（同一預支單的沖銷群組）「檢視」開啟。
 */
export interface AdvanceWriteOffOverview {
  advance: AdvanceRequest;
  writeOffs: WriteOffRequest[];
}

/** 支票已支付註記的更新 payload */
export interface UpdateCheckPaymentsRequest {
  items: {itemId: number; checkPaid: boolean}[];
}

/** AdvanceRequest summary for dropdown selection（含全批次費用明細，供表單對照） */
export interface AdvanceSummary {
  id: number;
  requestNo: string;
  projectCode: string;
  activityName: string;
  /** Round 1 預支日期 */
  advanceDate: string;
  cashTotal: number;
  checkTotal: number;
  grandTotal: number;
  /** 已沖銷金額（只計已核准，與詳情頁 / 差額撥款同基準） */
  writtenOffTotal: number;
  /** 草稿 / 簽核中 / 已退回的沖銷金額（提示用，不計入待沖銷餘額） */
  pendingWriteOffTotal: number;
  /** 各預支批次（含 Round 1；Round ≥2 為追加） */
  rounds: AdvanceRound[];
  /** 全批次費用明細，已依 roundNo, sortOrder 排序 */
  items: AdvanceRequestItem[];
  /** 非已拒絕的前次沖銷（含明細、financePassed），供選定預支單後顯示前次沖銷紀錄 */
  writeOffHistory?: WriteOffRound[];
  /** 財務已通過、尚待後續關卡核准：沖銷可先送簽，最終核准須等預支單核准 */
  pendingApproval?: boolean;
}

/** 常用分類選項（與 advance-request.model.ts 的同名常數必須保持一致：沖銷表單會從母預支單複製 category） */
export const ITEM_CATEGORIES = [
  '交通費', '活動費', '設計費', '人事費', '餐費', '雜支', '收款人', '廠商',
  '食材進貨', '備品耗材', '商品進貨', '臨時人力',
] as const;
