import type {SettlementLedger} from '@shared/models/settlement-ledger.model';
import type {ShiftChangeMonthView} from '../../shift-schedules/models/shift-change.model';
import {
  PaymentType, InvoiceItem, DesignatedReviewer,
  APPROVAL_STATUS_LABELS, APPROVAL_STATUS_CLASSES,
  PAYMENT_STATE_LABELS, PAYMENT_STATE_CLASSES,
} from '../../payment-requests/models/payment-request.model';
import {LeaveType, LEAVE_TYPE_LABELS} from '../../leave-requests/models/leave-request.model';
import {ApplicationType, APPLICATION_TYPE_LABELS, APPLICATION_TYPE_CLASSES} from '../../approvals/models/approval.model';
import {TravelPaymentRequestItem} from '../../travel-payment-requests/models/travel-payment-request.model';
import {PreReviewItem} from '../../pre-review-requests/models/pre-review-request.model';
import {ParticipantDate} from '../../holiday-travel-requests/models/holiday-travel-request.model';
import {ShiftDayType} from '../../shift-schedules/models/shift-schedule.model';

export type TaskStatus = 'pending' | 'approved' | 'rejected' | 'returned' | 'voided';

/**
 * 作廢規則（2026-12），與後端 Common/ApprovalVoidRules.cs 同步：
 * 財務類 pending / returned / approved 可作廢（另須未撥款等，由後端擋並回訊息）；
 * 請假 / 銷假 / 加班 / 改班只限 pending / returned（逾時未簽）。假日執行活動不開放。
 */
export const VOID_FINANCE_TYPES: readonly ApplicationType[] =
  ['payment_request', 'advance', 'travel', 'travel_payment', 'write_off', 'travel_write_off', 'pre_review'];
export const VOID_ATTENDANCE_TYPES: readonly ApplicationType[] =
  ['leave', 'leave_revocation', 'overtime', 'shift_change'];

export function canVoidStatus(type: ApplicationType, status: string): boolean {
  if (VOID_FINANCE_TYPES.includes(type)) return status === 'pending' || status === 'returned' || status === 'approved';
  if (VOID_ATTENDANCE_TYPES.includes(type)) return status === 'pending' || status === 'returned';
  return false;
}

// 直接重用請款列表的 mapping 作為單一真相來源（pending 自動顯示為「待核准」與請款列表一致）
// 註：APPROVAL_STATUS_LABELS 多 'draft' key 不影響使用 — TaskStatus 是 ApprovalStatus 的子集
export const TASK_STATUS_LABELS  = APPROVAL_STATUS_LABELS;
export const TASK_STATUS_CLASSES = APPROVAL_STATUS_CLASSES;

export const PAYMENT_TYPE_LABELS: Record<PaymentType, string> = {
  vendor:        '廠商請款',
  general:       '一般請款',
  business_trip: '員工公出請款',
  other:         '其他',
};

export {LEAVE_TYPE_LABELS};

export {APPLICATION_TYPE_LABELS, APPLICATION_TYPE_CLASSES};

export {PAYMENT_STATE_LABELS, PAYMENT_STATE_CLASSES};

// ── Installments（分期撥款，4 種申請類型共用）────────────────────────────────────

/** 撥款 status 三態（後端 PaymentInstallmentStatus 對應）*/
export type PaymentInstallmentStatus = 'Unpaid' | 'PartiallyPaid' | 'FullyPaid';

export const PAYMENT_INSTALLMENT_STATUS_LABELS: Record<PaymentInstallmentStatus, string> = {
  Unpaid:        '未撥款',
  PartiallyPaid: '部分撥款',
  FullyPaid:     '已全數撥款',
};

export const PAYMENT_INSTALLMENT_STATUS_CLASSES: Record<PaymentInstallmentStatus, string> = {
  Unpaid:        'bg-secondary',
  PartiallyPaid: 'bg-warning',
  FullyPaid:     'bg-success',
};

/** 分期撥款明細（顯示用 DTO）*/
export interface InstallmentDto {
  id: number;
  installmentNo: number;
  expectedDate: string;
  paidAt?: string;
  amount: number;
  note?: string;
  paidByUserId?: string;
  paidByName?: string;
  paidBySignatureUrl?: string;
  /** 款別（僅預支單分期有值）：cash 現金 / check 月結；null ＝ 未分類（舊資料） */
  paymentMethod?: InstallmentPaymentMethod | null;
}

/** 分期撥款款別（預支單專用，2026-11-24）*/
export type InstallmentPaymentMethod = 'cash' | 'check';
export const INSTALLMENT_PAYMENT_METHOD_LABELS: Record<InstallmentPaymentMethod, string> = {
  cash:  '現金',
  check: '月結',
};

/** 分期撥款輸入（upsert request）— Id 缺省表示新增列 */
export interface InstallmentInput {
  id?: number;
  installmentNo: number;
  expectedDate: string;
  paidAt?: string;
  amount: number;
  note?: string;
  /** 款別；後端只對預支單分期寫入，其他類型忽略 */
  paymentMethod?: InstallmentPaymentMethod | null;
}

export interface UpsertInstallmentsRequest {
  installments: InstallmentInput[];
  approvalStatus?: string;
}

// ── Detail interfaces ────────────────────────────────────────────────────────

export interface ApprovalFlowStep {
  stepOrder: number;
  departmentName?: string;
  departmentCode?: string;
  jobTitleName?: string;
  jobTitleLevel?: number;  // 職稱層級（PDF 簽名欄判定總監 Level=1 用，避免依賴職稱名稱）
  useDirectSupervisor?: boolean;
  useApplicantDesignated?: boolean;
  note?: string;
}

export interface ApprovalFlow {
  id: number;
  name: string;
  steps: ApprovalFlowStep[];
}

/** 整單批次附件（照片 / PDF），請款一般請款 / 預支沖銷共用 */
export interface AttachmentItem {
  id: number;
  fileName: string;
  fileUrl?: string;
}

export interface PaymentTaskDetail {
  paymentRequestId: number;
  requestNo: string;
  paymentType: PaymentType;
  projectCode: string;
  projectName?: string;
  invoices: InvoiceItem[];
  totalAmount: number;
  reason?: string;
  vendorId?: number;
  vendorName?: string;
  vendorTaxId?: string;
  vendorContactPerson?: string;
  vendorPhone?: string;
  vendorBankAccount?: string;
  vendorAddress?: string;
  installments?: InstallmentDto[];
  paymentStatus?: PaymentInstallmentStatus;
  attachments?: AttachmentItem[];
  /** 受款人名稱（僅 type=other，申請人自填） */
  payeeName?: string | null;
}

export interface LeaveTaskDetail {
  leaveRequestId: number;
  requestNo?: string | null;   // LV-yyyyMMdd-NNN
  leaveType: LeaveType;
  startDate: Date;
  endDate: Date;
  hours: number;
  reason: string;
}

/** 銷假申請詳情（含原請假單資訊與被取消的逐日清單） */
export interface LeaveRevocationTaskDetail {
  leaveRevocationId: number;
  requestNo?: string | null;   // LVR-yyyyMMdd-NNN
  leaveRequestId: number;
  leaveType: LeaveType;
  leaveStartDate: Date;
  leaveEndDate: Date;
  leaveHours: number;      // 原請假時數
  leaveReason: string;
  revokedHours: number;
  reason: string;
  dates: {date: Date; hours: number}[];
}

/** 改班申請詳情（§3.5.2）。逐日「從什麼改成什麼」，簽核者不必自己去查班表 */
export interface ShiftChangeTaskDetail {
  shiftChangeRequestId: number;
  requestNo?: string | null;   // SC-yyyyMMdd-NNN
  year: number;
  month: number;
  reason: string;
  dates: {date: Date; fromDayType: string; toDayType: string}[];
  /** 套用後整月月曆 + 系統檢核（單筆詳情才有），與申請人表單看到的同一份 */
  view?: ShiftChangeMonthView | null;
}

export interface TravelTaskDetailItem {
  id: number;
  category: string;
  seqNo: number;
  itemName: string;
  unitPrice: number;
  quantity: string;
  totalPrice: number;
  note?: string;
  sortOrder: number;
  invoiceNo?: string;
  buyerTaxId?: string | null;          // 買方統編（2026-12）
  noBuyerTaxIdReason?: string | null;  // 「無統編」原因
  fileName?: string;
  fileUrl?: string;
  invoiceDate?: string;
}

/**
 * 假日活動每位人員（申請人 + 參與者）的參與明細。
 * 刻意不含個人津貼金額：津貼 ÷ 天數＝該員日薪，逐人揭露等同揭露月薪，
 * 故只呈現全單合計（travelDetail.holidayAllowanceTotal）。
 */
export interface HolidayAllowance {
  userId: string;
  userName: string;
  /** 個人假日天數（參與者為 COALESCE(個人, 整單)，逐日勾選上/下半天者為 0.5 的倍數；申請人固定為整單） */
  days: number;
  isApplicant: boolean;
  /** 逐日勾選的參與日期 + 時段（null / 空＝全程參與；申請人不逐日故恆為空） */
  dates?: ParticipantDate[];
}

export interface TravelTaskDetail {
  travelRequestId: number;
  requestNo: string;
  destination: string;
  startDate: Date;
  endDate: Date;
  /** 預支款需求日（選填；假日執行活動不使用） */
  advanceNeededDate?: string;
  grandTotal: number;
  purpose: string;
  projectCode?: string;
  isHolidayTravel: boolean;
  /** 假日天數（僅假日執行活動使用） */
  holidayDays?: number;
  items: TravelTaskDetailItem[];
  /** 預計退款日（沖銷退還差額） */
  estimatedRefundDate?: string;
  /** 差額退款完成時間 */
  refundedAt?: string;
  /** 假日活動每位人員參與明細（僅 isHolidayTravel=true 時提供；不含個人金額） */
  holidayAllowances?: HolidayAllowance[];
  /** 假日活動津貼合計（僅 isHolidayTravel=true 時提供） */
  holidayAllowanceTotal?: number;
  installments?: InstallmentDto[];
  paymentStatus?: PaymentInstallmentStatus;
  /** 是否已結案（沖銷完成）；假日執行活動不走沖銷，恆為 false */
  isClosed?: boolean;
  closedAt?: string;
  /** 應退還差額（沖銷累計 > 出差金額時系統自動計算） */
  refundAmount?: number;
  /** 實際退款金額（財務手動填入） */
  refundedAmount?: number;

  /** 結案實際金額（結案當下已核准沖銷合計；未結案為 null） */
  actualAmount?: number | null;
  /** 金額歷程（後端單一真相） */
  settlementLedger?: SettlementLedger | null;
}

/** 加班申請的關聯專案明細（含該案預估時數） */
export interface OvertimeTaskProject {
  projectId: number;
  projectCode: string;
  projectName: string;
  estimatedHours: number;
}

/** 加班費的分段計酬級距（倍率 + 該段時數）；**刻意不含金額** */
export interface OvertimeHourTier {
  multiplier: number;
  hours: number;
}

export interface OvertimeTaskDetail {
  overtimeRequestId: number;
  requestNo?: string | null;   // OT-yyyyMMdd-NNN
  overtimeDate: Date;
  /** 申請類別：normal 正常申請 / post_hoc 事後申請 */
  requestKind?: 'normal' | 'post_hoc';
  /** 事後申請的實際加班起訖（本地 naive ISO）；正常申請為 null */
  actualStartTime?: string | null;
  actualEndTime?: string | null;
  /** 預估總時數（= projects 各列加總） */
  estimatedHours: number;
  reason: string;
  projects?: OvertimeTaskProject[];
  /** 補償方式（compensatory 補休 / pay 加班費） */
  compensationType: 'compensatory' | 'pay';
  /**
   * 分段計酬級距（僅 compensationType='pay' 且已有快照時有值）。
   * ⚠ 簽核台**刻意不回金額** —— 金額 ÷ 時數 = 時薪 × 加權倍率 → 可反推底薪
   *   （與加班報表 reports-overtime:amount 同一顧慮）。申請人自己的
   *   overtime-request.model.ts 照常有 overtimePayAmount，**不要為了一致性補齊**。
   */
  hourTiers?: OvertimeHourTier[] | null;
  payableHours?: number | null;
  /** 舊快照欄；日別請讀 overtimeDayType */
  isHolidayOvertime?: boolean | null;
  /** 日別快照（`WorkDayTypes` 四值；既有列由後端 SnapshotDayType 還原） */
  overtimeDayType?: ShiftDayType | null;
  /**
   * 超出上限、不計酬的時數快照（後端 OvertimeRequest.ExcessHours，2026-09 新增）。
   * ⚠ 不可用 `estimatedHours − payableHours` 現場推算：國定假日來源 B 的申請時數含前 8 小時，
   * 是否為活動日預定人力屬送簽當下的事實，事後從 overtimeDayType 反推不出來，只能讀這個快照欄。
   * 2026-09 起超出上限已改為擋件，新單恆為 0；有值代表擋件上線前送出的歷史單。
   */
  excessHours?: number | null;
  /**
   * 結算時數（給付基準，2026-10 防灌工時）＝ min(核准的申請時數, 實際加班打卡時數)。
   * null ＝ 舊單（給付沿用申請時數）。審核者看到的 estimatedHours 是「申請時數」，實際給付依打卡結算。
   */
  settledHours?: number | null;
}

export interface AdvanceTaskDetailItem {
  id: number;
  /** 所屬預支批次（1 = 原始預支，≥2 = 第N次追加） */
  roundNo: number;
  category: string;
  seqNo: number;
  itemName: string;
  unitPrice: number;
  quantity: string;
  totalPrice: number;
  cashAmount: number;
  checkAmount: number;
  note?: string;
  sortOrder: number;
  fileName?: string;
  fileUrl?: string;
}

export interface AdvanceTaskDetail {
  advanceRequestId: number;
  requestNo: string;
  projectCode: string;
  activityName: string;
  activityPeriod: string;
  grandTotal: number;
  /** 月結（支票）合計；現金 ＝ grandTotal − checkTotal（撥款明細款別對照用）*/
  checkTotal: number;
  /** 撥款明細的應撥總額 ＝ 現金預支 ＋ 月結應撥（有已核准沖銷即改用沖銷月結實際金額；後端 AdvancePayable 單一真相，僅單筆詳情帶入）*/
  payableTotal?: number | null;
  /** 上述應撥總額中的月結部分 */
  payableCheckTotal?: number | null;
  /** 預計退款日（沖銷退還差額） */
  estimatedRefundDate?: string;
  /** 差額退款完成時間 */
  refundedAt?: string;
  items: AdvanceTaskDetailItem[];
  installments?: InstallmentDto[];
  paymentStatus?: PaymentInstallmentStatus;
  /** 各預支批次（含 Round 1 原始預支）；共用 advance-requests model 的 AdvanceRound */
  rounds?: import('../../advance-requests/models/advance-request.model').AdvanceRound[];
  /** 本次送簽的批次號；> 1 表示正在簽核追加批次 */
  currentRoundNo: number;
  /** 是否已結案（所有沖銷已完成，差額已核對）；與預支申請清單同一 badge */
  isClosed?: boolean;
  closedAt?: string;
  /** 應退還差額（沖銷累計 > 預支時系統自動計算） */
  refundAmount?: number;
  /** 實際退款金額（財務手動填入） */
  refundedAmount?: number;

  /** 結案實際金額（結案當下已核准沖銷合計；未結案為 null） */
  actualAmount?: number | null;
  /** 金額歷程（後端單一真相） */
  settlementLedger?: SettlementLedger | null;
  /** 預支款需求日（選填；Round 1 的值，逐批次值請看 rounds[]） */
  advanceNeededDate?: string;
  /** 關聯的預審單（供審核者對照；點開走 GET /approval-tasks/advance/{id}/pre-reviews/{preReviewId}） */
  preReviews?: import('../../advance-requests/models/advance-request.model').AdvanceLinkedPreReview[];
}

export interface WriteOffTaskDetailItem {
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
  buyerTaxId?: string | null;          // 買方統編（2026-12）
  noBuyerTaxIdReason?: string | null;  // 「無統編」原因
  invoiceDate?: string;
  fileName?: string;
  fileUrl?: string;
  /** 支票已由公司直接付給廠商（財務勾選）*/
  checkPaid?: boolean;
  checkPaidAt?: string;
  checkPaidBy?: string;
}

/** 同一張預支單底下的第 N 次沖銷 */
export interface WriteOffRound {
  id: number;
  writeOffNo: number;
  requestNo: string;
  grandTotal: number;
  approvalStatus: string;
  createdAt: string;
  /** 是否為目前檢視中的這張沖銷單 */
  isCurrent: boolean;
  /** 該次沖銷附帶的同仁匯回預支餘額（無則 null） */
  returnedAmount?: number | null;
  /** 該次繳回日期 */
  returnedAt?: string | null;
  /** 財務管理部關卡已核准（status=approved 時恆 true）；供「財務已審」badge */
  financePassed?: boolean;
  /** 前次沖銷的明細（本單列為 null / 不帶） */
  items?: WriteOffRoundItem[] | null;
  /** 該次沖銷明細「現金花費」合計（申請人代墊） */
  cashTotal?: number;
  /** 該次沖銷明細「支票（月結）」合計（公司月結支付，不屬申請人應繳 / 補撥） */
  checkTotal?: number;
}

/** 前次沖銷明細列（結構同 WriteOffItem 的子集，避免與 write-off-request.model 循環匯入） */
export interface WriteOffRoundItem {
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
  buyerTaxId?: string | null;          // 買方統編（2026-12）
  noBuyerTaxIdReason?: string | null;  // 「無統編」原因
  invoiceDate?: string;
}

/**
 * 「已沖銷」各列狀態 badge 的單一真相（write-off-summary / prior-write-offs / PDF 共用）。
 * approved→已核准；pending 且過財務→財務已審；pending→審核中；returned→退回修改；draft→草稿
 */
export function writeOffRoundStatus(
  r: Pick<WriteOffRound, 'approvalStatus' | 'financePassed'>): {label: string; cls: string} {
  switch (r.approvalStatus) {
    case 'approved': return {label: '已核准', cls: 'bg-success-subtle text-success'};
    case 'pending':
      return r.financePassed
        ? {label: '財務已審', cls: 'bg-info-subtle text-info-emphasis'}
        : {label: '審核中', cls: 'bg-warning-subtle text-warning-emphasis'};
    case 'returned': return {label: '退回修改', cls: 'bg-warning-subtle text-warning-emphasis'};
    case 'draft':    return {label: '草稿', cls: 'bg-secondary-subtle text-secondary'};
    default:         return {label: r.approvalStatus, cls: 'bg-secondary-subtle text-secondary'};
  }
}

/**
 * 「前次沖銷」單一真相：只取排在本單之前的沖銷（WriteOffNo 小於本單，同號再比 Id）。
 * history 內沒有本單（新增表單 / available-advances）時，全部都算前次。
 * 前次沖銷卡、分類對照表、沖銷 PDF 共用，避免檢視第 1 次沖銷時把較晚的第 2 次也列為「前次」。
 */
export function priorWriteOffRounds<T extends Pick<WriteOffRound, 'id' | 'writeOffNo' | 'isCurrent'>>(
  history: readonly T[] | null | undefined): T[] {
  const list = history ?? [];
  const cur = list.find(w => w.isCurrent);
  return list.filter(w => !w.isCurrent &&
    (!cur || w.writeOffNo < cur.writeOffNo || (w.writeOffNo === cur.writeOffNo && w.id < cur.id)));
}

/** 同仁匯回預支餘額（現金／匯款繳回）— 不計入沖銷金額；金額 > 0 時須附日期與匯款證明 */
export interface WriteOffReturnedCash {
  returnedAmount?: number | null;
  returnedAt?: string | null;
  returnedProofFileName?: string | null;
  returnedProofUrl?: string | null;
  /** 同預支單「其他」已核准沖銷單的繳回加總（不含本單） */
  advanceReturnedTotal?: number;
  /** 公司已補撥的超支差額合計（同預支單已核准 ∪ 本單的已撥款差額分期） */
  overspendPaidTotal?: number;
  /** 上述差額分期的最後撥款日 */
  overspendLastPaidAt?: string | null;
}

export interface WriteOffTaskDetail extends WriteOffReturnedCash {
  writeOffRequestId: number;
  advanceRequestId: number;
  requestNo: string;
  advanceRequestNo: string;
  projectCode: string;
  projectName: string;
  /** 關聯預支單的活動名稱 */
  activityName?: string;
  grandTotal: number;
  cashTotal: number;
  checkTotal: number;
  note?: string;
  items: WriteOffTaskDetailItem[];
  /** 預計退款日（改自 estimatedPaymentDate） */
  estimatedRefundDate?: string;
  refundedAt?: string;
  advanceGrandTotal: number;
  otherWrittenOffTotal: number;
  /** 關聯預支單的月結（支票）預支；現金 ＝ 總額 − 月結 */
  advanceCheckTotal?: number;
  /** 本單之前已核准沖銷的月結合計（範圍同 otherWrittenOffTotal） */
  otherWrittenOffCheckTotal?: number;
  /** 關聯預支單撥款明細的應撥總額 ＝ 現金預支 ＋ 月結應撥（有已核准沖銷即改用沖銷月結實際金額；後端 AdvancePayable 單一真相，僅單筆詳情帶入）*/
  advancePayableTotal?: number | null;
  /** 上述應撥總額中的月結部分 */
  advancePayableCheckTotal?: number | null;
  refundedBySignatureUrl?: string;
  advanceIsClosed?: boolean;
  /** 關聯預支單的結案時間 */
  advanceClosedAt?: string;
  /** 財務已於其簽核關卡登記結案，待整張沖銷單核准後才真正結案 */
  pendingClose?: boolean;
  /** 關聯預支單的應退差額（系統自動計算） */
  advanceRefundAmount?: number;
  /** 關聯預支單的實際退款金額（財務手動填入） */
  advanceRefundedAmount?: number;

  /** 關聯母單的金額歷程（後端單一真相） */
  settlementLedger?: SettlementLedger | null;
  attachments?: AttachmentItem[];
  /** 關聯預支單的各預支批次（含追加）*/
  advanceRounds?: import('../../advance-requests/models/advance-request.model').AdvanceRound[];
  /** 同一預支單底下各次沖銷 */
  writeOffHistory?: WriteOffRound[];
  /** 關聯預支單的全批次費用明細（簽核頁唯讀對照） */
  advanceItems?: import('../../advance-requests/models/advance-request.model').AdvanceRequestItem[];
  /** 本次沖銷造成的超支增額 = 財務應排的差額撥款（現金超支增額、補撥同仁，月結不計；後端 WriteOffRefundCalculator 算好帶回）*/
  refundDue?: number;
  /** refundDue 之中補撥給同仁的部分；refundDue − 本值 ＝ 月結超支、付給廠商 */
  refundDueToEmployee?: number;
  /** 本沖銷單的差額撥款分期（SUM 須等於 refundDue）*/
  installments?: InstallmentDto[];
  paymentStatus?: PaymentInstallmentStatus;
  /** 關聯預支單的撥款分期（簽核頁可編輯，與預支申請單同步）*/
  advanceInstallments?: InstallmentDto[];
  advancePaymentStatus?: PaymentInstallmentStatus;
}

export interface TravelWriteOffTaskDetailItem {
  id: number;
  category: string;
  seqNo: number;
  itemName: string;
  unitPrice: number;
  quantity: string;
  totalPrice: number;
  note?: string;
  invoiceNo?: string;
  buyerTaxId?: string | null;          // 買方統編（2026-12）
  noBuyerTaxIdReason?: string | null;  // 「無統編」原因
  invoiceDate?: string;
  fileName?: string;
  fileUrl?: string;
}

export interface TravelWriteOffTaskDetail {
  travelWriteOffRequestId: number;
  travelRequestId: number;
  requestNo: string;
  travelRequestNo: string;
  projectCode: string;
  projectName: string;
  destination: string;
  startDate: string;
  endDate: string;
  purpose: string;
  grandTotal: number;
  note?: string;
  items: TravelWriteOffTaskDetailItem[];
  travelGrandTotal: number;
  otherWrittenOffTotal: number;
  /** 預計退款日（改自 estimatedPaymentDate） */
  estimatedRefundDate?: string;
  refundedAt?: string;
  refundedBySignatureUrl?: string;
  travelIsClosed?: boolean;
  /** 關聯出差單的結案時間 */
  travelClosedAt?: string;
  /** 財務已於其簽核關卡登記結案，待整張沖銷單核准後才真正結案 */
  pendingClose?: boolean;
  /** 關聯出差單的應退差額（系統自動計算） */
  travelRefundAmount?: number;
  /** 關聯出差單的實際退款金額（財務手動填入） */
  travelRefundedAmount?: number;

  /** 關聯母單的金額歷程（後端單一真相） */
  settlementLedger?: SettlementLedger | null;
}

export interface TravelPaymentTaskDetail {
  travelPaymentRequestId: number;
  requestNo: string;
  destination: string;
  startDate: Date;
  endDate: Date;
  grandTotal: number;
  purpose: string;
  projectCode?: string;
  projectName?: string;
  items: TravelPaymentRequestItem[];
  installments?: InstallmentDto[];
  paymentStatus?: PaymentInstallmentStatus;
}

export interface PreReviewTaskDetail {
  preReviewRequestId: number;
  requestNo: string;
  paymentType: 'vendor' | 'designer';
  projectCode: string;
  projectName?: string;
  items: PreReviewItem[];
  totalAmount: number;
  taxAmount?: number;     // 稅金（手動輸入）
  reason?: string;
  vendorId?: number;
  vendorName?: string;
  vendorTaxId?: string;
  attachments?: AttachmentItem[];
}

// ── ApprovalRecord ───────────────────────────────────────────────────────────

export interface ApprovalRecord {
  stepOrder: number;
  action: 'approved' | 'returned' | 'rejected';
  reviewedBy: string;
  reviewedAt: Date;
  reviewNote?: string;
  onBehalfOf?: string;    // 代理審核：代替誰審核
  isEscalated: boolean;   // 是否為升級審核
  reviewerSignatureUrl?: string;  // 審核者簽名檔 URL
  reviewerJobTitle?: string;      // 審核者職稱（顯示用）
  reviewerJobTitleLevel?: number; // 審核者職稱層級（PDF 簽名欄判定總監 Level=1 用，避免依賴職稱名稱）
  reviewerDepartmentName?: string; // 審核者部門（指定審核步驟顯示用，區分同名審核者）
  roundNo?: number;                // 簽核批次（僅 advance 追加預支會 > 1；舊資料視為 1）
}

// ── ApprovalTask (polymorphic) ───────────────────────────────────────────────

export interface ApprovalTask {
  id: number;
  applicationType: ApplicationType;
  title: string;
  submittedBy: string;
  submittedAt: Date;
  status: TaskStatus;
  currentStepOrder: number;
  reviewedAt?: Date;
  reviewNote?: string;
  flow?: ApprovalFlow;
  paymentDetail?: PaymentTaskDetail;
  leaveDetail?: LeaveTaskDetail;
  leaveRevocationDetail?: LeaveRevocationTaskDetail;
  shiftChangeDetail?: ShiftChangeTaskDetail;
  travelDetail?: TravelTaskDetail;
  overtimeDetail?: OvertimeTaskDetail;
  advanceDetail?: AdvanceTaskDetail;
  writeOffDetail?: WriteOffTaskDetail;
  travelWriteOffDetail?: TravelWriteOffTaskDetail;
  travelPaymentDetail?: TravelPaymentTaskDetail;
  preReviewDetail?: PreReviewTaskDetail;
  approvalRecords: ApprovalRecord[];
  /** 指定審核者（含 approvalStepOrder，供 PDF 簽名欄判斷哪些步驟為指定審核，含例外指定審核命中者） */
  designatedReviewers?: DesignatedReviewer[];
  submittedBySignatureUrl?: string;  // 申請人簽名檔 URL
  /** 各關卡實際可簽核的人（僅 pending 單有值；某關為空陣列＝該關查無可簽核人員，單子會卡住） */
  stepReviewers?: StepReviewers[];
  /** 退回 / 拒絕歷程（舊→新）。重送不會清掉，已簽過的人再收到同一張單時看得到歷次退回原因 */
  returnHistory?: ApprovalReturnLog[];
  /** 曾被退回修改次數（僅清單端點帶回；「曾退回 N 次」徽章） */
  returnCount?: number;
  /** 作廢資訊（僅 voided 單的單筆詳情帶回） */
  voidInfo?: ApprovalVoidInfo;
}

/** 作廢資訊（後端 ApprovalVoidLogs）；previousStatus＝作廢前狀態（approved＝核准後作廢） */
export interface ApprovalVoidInfo {
  previousStatus: 'pending' | 'returned' | 'approved';
  voidedBy: string;
  voidedAt: string;
  reason: string;
}

/** 退回 / 拒絕歷程一列（後端 ApprovalReturnLogs，與 approvalRecords 不同：重送時不清） */
export interface ApprovalReturnLog {
  stepOrder: number;
  roundNo: number;
  action: 'returned' | 'rejected';
  reviewedBy: string;
  reviewerJobTitle?: string;
  reviewerDepartmentName?: string;
  onBehalfOf?: string;
  isEscalated: boolean;
  reviewedAt: Date;
  reviewNote?: string;
}

/** 一個簽核關卡的可簽核者（簽核流程時間軸把人名印在關卡名稱上） */
export interface StepReviewers {
  stepOrder: number;
  reviewers: PendingReviewer[];
}

/** 可簽核者顯示資訊 */
export interface PendingReviewer {
  id: string;
  name: string;
  jobTitleName?: string;
  departmentName?: string;
  /** 是否為升級審核指派（上層級關卡由上層部門主管接手） */
  isEscalated: boolean;
}

/** 簽核作業「申請人」下拉選項（僅財務體系部門可取得） */
export interface ApprovalTaskApplicant {
  id: string;
  name: string;
}
