import {ShiftDayType} from '../../shift-schedules/models/shift-schedule.model';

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

/**
 * 補償方式（整單二擇一）：
 * - compensatory 補休 → 時數計入補休統計（見請假申請的「補休」假別）
 * - pay 加班費       → 依勞基法分段累進倍率試算，隨「加班日次月」薪資發放
 */
export type OvertimeCompensationType = 'compensatory' | 'pay';

export type OvertimeRequestKind = 'normal' | 'post_hoc';
export const REQUEST_KIND_LABELS: Record<OvertimeRequestKind, string> = {
  normal: '正常申請',
  post_hoc: '事後申請',
};

/** GET /overtime-requests/post-hoc-context 回應 */
export interface PostHocContext {
  eligible: boolean;
  reason: string | null;
  clockOutTime: string | null;
  isClockOutAuto: boolean;
  regularEnd: string | null;
  hasOvertimePunch: boolean;
  /** 事後申請期限＝加班日之後第一個公司工作日（當日 23:59 前）；加班日晚於今天時 null */
  deadline?: string | null;
}

export const COMPENSATION_TYPE_LABELS: Record<OvertimeCompensationType, string> = {
  compensatory: '補休',
  pay:          '加班費',
};

export const COMPENSATION_TYPE_CLASSES: Record<OvertimeCompensationType, string> = {
  compensatory: 'bg-secondary-subtle text-secondary',
  pay:          'bg-primary-subtle text-primary',
};

/** 加班費試算的單一分段（倍率 / 該段時數 / 該段金額） */
export interface OvertimePaySegment {
  multiplier: number;
  hours: number;
  amount: number;
}

/** 加班費試算結果（GET /overtime-requests/estimate） */
export interface OvertimePayEstimate {
  overtimeDate: string;
  /**
   * 日別（`WorkDayTypes` 四值，與後端 `Api/Common/WorkDayType.cs` 同步）。
   * 2026-09 四週彈性工時由 `isHoliday: boolean` 改為三值語意：
   * 上班日與**國定假日**走平日級距（國定假日另在薪資端加發 1 日日薪）、
   * 休假日 / 例假日走假日級距。切換日之前後端會把國定假日收斂回 `rest_day`，舊資料不會突然變樣。
   */
  dayType: ShiftDayType;
  hourlyRate: number;
  requestedHours: number;
  /** = min(requestedHours, capHours) */
  payableHours: number;
  /** 超出上限、不計酬的時數 */
  excessHours: number;
  capHours: number;
  amount: number;
  segments: OvertimePaySegment[];
  /** false → 該員工未設定底薪，amount 必為 0 */
  hasBaseSalary: boolean;
  /** 同日已有已核准的假日執行活動 → 可能與假日津貼雙重給付 */
  hasHolidayTravelConflict: boolean;
  /**
   * 是否超出計酬上限（4 / 12 小時）。2026-09 起改為**擋件**，不分補休或加班費 ——
   * 加班工時上限是勞基法規範本身，與補償方式無關。true 時 blockMessage 必有值。
   */
  exceedsCap: boolean;
  /**
   * 非 null＝不可送出（超出加班上限）。
   * 兩種情境共用同一個欄位：exceedsCap 為 false 但 blockMessage 有值時，
   * 代表的是後者（這天根本不該提加班單），不是超時。
   */
  blockMessage: string | null;
}

/** 加班申請的關聯專案明細（一列一專案，含該案預估時數） */
export interface OvertimeProject {
  projectId: number;
  projectCode: string;
  projectName: string;
  estimatedHours: number;
}

// 讀取用（後端序列化的日期為 ISO 字串）；送出用見 OvertimeRequestPayload
export interface OvertimeRequest {
  id: number;
  requestNo?: string | null;  // OT-yyyyMMdd-NNN；送簽時取號，草稿為 null
  employeeId?: string;
  approvalItemId?: number;
  // 後端序列化為 ISO 字串（"2026-03-24T00:00:00"），runtime 實際型別是 string 而非 Date
  overtimeDate: string;
  projects: OvertimeProject[];
  /** 申請時數（= projects 各列加總，由後端計算，前端唯讀）；核准的上限，**不是**給付時數 */
  estimatedHours: number;
  /**
   * 結算時數（給付基準，2026-10 防灌工時）＝ min(核准的申請時數, 實際加班打卡時數)，沒打加班卡為 0。
   * null / undefined ＝ 舊單（給付沿用申請時數），畫面不顯示此欄。
   */
  settledHours?: number | null;
  /** 申請類別：normal 正常申請 / post_hoc 事後申請（已打下班卡後補報實際加班起訖） */
  requestKind?: OvertimeRequestKind;
  /** 事後申請的實際加班起訖（本地 naive ISO "yyyy-MM-ddTHH:mm:ss"）；正常申請為 null */
  actualStartTime?: string | null;
  actualEndTime?: string | null;
  reason: string;
  approvalStatus: ApprovalStatus;
  /** 補償方式（補休 / 加班費，整單二擇一） */
  compensationType: OvertimeCompensationType;
  /** 加班費快照（補休型為 null；核准當下寫入，日後調薪不回溯） */
  overtimePayAmount?: number | null;
  hourlyRateSnapshot?: number | null;
  payableHours?: number | null;
  /** 舊快照欄；日別請讀 overtimeDayType */
  isHolidayOvertime?: boolean | null;
  /** 日別快照（既有列由後端 SnapshotDayType 還原） */
  overtimeDayType?: ShiftDayType | null;
  designatedReviewers?: DesignatedReviewer[];
  createdAt: Date;
  submittedAt: Date | null;   // 送簽日期（申請日期）；草稿為 null
  reviewedAt?: Date;
  reviewNote?: string;
}

/** 新增 / 更新送出的 payload（總時數由後端加總，不送） */
export interface OvertimeRequestPayload {
  overtimeDate: Date;
  projects: {projectId: number; estimatedHours: number}[];
  reason: string;
  compensationType: OvertimeCompensationType;
  requestKind: OvertimeRequestKind;
  actualStartTime: string | null;
  actualEndTime: string | null;
  designatedReviewers?: DesignatedReviewer[];
}
