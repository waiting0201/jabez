export type PaymentType     = 'vendor' | 'general' | 'business_trip' | 'other';
export type ApprovalStatus  = 'draft' | 'pending' | 'approved' | 'rejected' | 'returned' | 'voided';

export const PAYMENT_TYPE_LABELS: Record<PaymentType, string> = {
  vendor:        '廠商請款',
  general:       '一般請款',
  business_trip: '員工公出請款',
  other:         '其他',
};

export const PAYMENT_TYPE_CLASSES: Record<PaymentType, string> = {
  vendor:        'bg-info-subtle text-info',
  general:       'bg-accent-subtle text-accent',
  business_trip: 'bg-primary-subtle text-primary',
  other:         'bg-secondary-subtle text-secondary',
};

export const APPROVAL_STATUS_LABELS: Record<ApprovalStatus, string> = {
  draft:    '草稿',
  pending:  '待核准',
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

export type PaymentState = 'unpaid' | 'paid';

export const PAYMENT_STATE_LABELS: Record<PaymentState, string> = {
  unpaid: '待撥款',
  paid:   '已撥款',
};

export const PAYMENT_STATE_CLASSES: Record<PaymentState, string> = {
  unpaid: 'bg-warning-subtle text-warning-emphasis',
  paid:   'bg-primary-subtle text-primary',
};

export interface InvoiceItem {
  id: string;
  fileName: string;
  invoiceNo: string;
  invoiceDate?: string;  // 發票日期（YYYY-MM-DD）
  buyerTaxId?: string | null;          // 買方統編（2026-12，統一發票必填）
  noBuyerTaxIdReason?: string | null;  // 「無統編」原因（與 buyerTaxId 擇一）
  amount: number;
  itemName?: string;     // 項目
  note?: string;         // 備註
  fileUrl?: string;      // Azure Blob Storage URL (from API)
  previewUrl?: string;   // local blob URL (new upload preview)
}

export interface DesignatedReviewer {
  id?: number;
  reviewerId: string;
  reviewerName?: string;
  stepOrder: number;
  approvalStepOrder?: number;           // 此 designee 屬於哪個 designated step 的 stepOrder
  selectedDepartmentId?: number | null; // 需選部門時的選定部門
  status?: string;       // pending | approved | returned
  reviewedAt?: string;
  comment?: string;
}

export interface PaymentRequest {
  id: number;
  /** 送簽時才取號，草稿為 null */
  requestNo: string | null;
  employeeId?: string;
  type: PaymentType;
  projectId: number;
  projectCode: string;
  projectName: string;
  invoices: InvoiceItem[];
  totalAmount: number;
  approvalStatus: ApprovalStatus;
  reason?: string;
  designatedReviewers?: DesignatedReviewer[];
  vendorId?: number;
  vendorName?: string;
  vendorTaxId?: string;
  /** 受款人名稱（僅 type=other，申請人自填） */
  payeeName?: string | null;
  createdAt: Date;
  submittedAt: Date | null;   // 送簽日期（申請日期）；草稿為 null
  // 分期撥款（共用 InstallmentDto / PaymentInstallmentStatus 定義於 approval-tasks model）
  installments?: import('../../approval-tasks/models/approval-task.model').InstallmentDto[];
  paymentStatus?: import('../../approval-tasks/models/approval-task.model').PaymentInstallmentStatus;
  // 整單批次附件（照片 / PDF），僅一般請款使用
  attachments?: import('../../approval-tasks/models/approval-task.model').AttachmentItem[];
  /** 曾被退回修改次數（重送不歸零；清單「曾退回 N 次」徽章） */
  returnCount?: number;
}
