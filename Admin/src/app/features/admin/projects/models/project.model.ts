export type ProjectStatus = 'active' | 'closed';

export interface ProjectPaymentSchedule {
  id: string;                 // UUID（後端 Guid）
  periodNo: number;           // 期別順序（1, 2, 3...）
  billingDate?: string | null;
  billingAmount?: number | null;
  invoiceDate?: string | null;
  invoiceAmount?: number | null;
  depositDate?: string | null;
  depositAmount?: number | null;
  deductionNote?: string | null;
}

export interface Project {
  id: number;
  code: string;
  name: string;
  status: ProjectStatus;
  startDate: string;
  endDate?: string;
  departmentId: number;
  departmentName?: string;
  receivedAmount?: number;    // 實收金額（後端衍生：SUM(ProjectPaymentSchedules.depositAmount)）
  contractAmount?: number;    // 契約金額
  businessAmount?: number;    // 業務執行金額
  remainingAmount?: number;   // 剩餘金額（系統導入時的契約剩餘預算，選填）
  googleDriveUrl?: string;
  /**
   * 關帳時間（yyyy-MM-ddTHH:mm，台北時間）：過了該分鐘起帳務類申請（請款 / 預審 / 預支 / 預支沖銷 / 出差 / 出差請款 / 出差沖銷）看不到也不能選此專案；
   * 加班與下班打卡工時佔比不受影響。可改可清空（後端單一真相 Common/ProjectAccountingClose）
   */
  accountingCloseDate?: string | null;
  /** 僅更新用：true＝清空關帳時間 */
  clearAccountingCloseDate?: boolean;
  createdAt: Date;
  paymentSchedules?: ProjectPaymentSchedule[];
  /** 它部門協助同仁（僅單筆詳情帶回）：原部門可見性之外，額外看得到此專案的人 */
  assistants?: ProjectAssistant[];
  /** 僅新增 / 更新用：它部門協助同仁整批替換（未帶＝不變更） */
  assistantUserIds?: string[];
}

export interface ProjectAssistant {
  userId: string;
  name: string;
  departmentName?: string | null;
  status: string;
}

/** 未填時間時的預設關帳時分（當天整天可用） */
export const DEFAULT_ACCOUNTING_CLOSE_TIME = '23:59';

/** 是否已過關帳時間（該分鐘仍可用，下一分鐘起關帳；以本地時間比對，closeAt 為 yyyy-MM-ddTHH:mm） */
export function isAccountingClosed(closeAt: string | null | undefined, now = new Date()): boolean {
  if (!closeAt) return false;
  const p = (n: number) => String(n).padStart(2, '0');
  const t = `${now.getFullYear()}-${p(now.getMonth() + 1)}-${p(now.getDate())}T${p(now.getHours())}:${p(now.getMinutes())}`;
  return t > closeAt.substring(0, 16);
}

export const PROJECT_STATUS_LABELS: Record<ProjectStatus, string> = {
  active: '進行中',
  closed: '已結案',
};

export const PROJECT_STATUS_CLASSES: Record<ProjectStatus, string> = {
  active: 'bg-success-subtle text-success',
  closed: 'bg-secondary-subtle text-secondary',
};
