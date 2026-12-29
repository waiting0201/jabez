export interface ActiveLeave {
  id: number;
  leaveType: string;
  startDate: string; // ISO datetime (Asia/Taipei)
  endDate: string;
}

export interface TodayAttendance {
  id: number;
  userId: string;
  recordDate: string;
  clockInTime?: string;
  clockInLatitude?: number;
  clockInLongitude?: number;
  clockOutTime?: string;
  clockOutLatitude?: number;
  clockOutLongitude?: number;
  overtimeStartTime?: string;
  overtimeStartLatitude?: number;
  overtimeStartLongitude?: number;
  overtimeEndTime?: string;
  overtimeEndLatitude?: number;
  overtimeEndLongitude?: number;
  overtimeRequestId?: number;
  /** 當日已核准請假時段（含尚未開始 / 已結束的時段；空陣列代表當日無請假） */
  todayLeaves: ActiveLeave[];
  /**
   * 今日免下班卡即可打「加班開始」（休假日或全日請假）。
   * 由後端計算，與 POST /attendances/overtime-start 的放行條件同源，前端不自行重組規則。
   */
  canOvertimeWithoutClockOut: boolean;
  /** 該日已被標記為出差（供打卡頁勾選框帶回既有狀態） */
  isBusinessTrip: boolean;
  /** 該日已填的出差地（供打卡頁輸入框帶回既有值） */
  businessTripLocation?: string | null;

  // ── 四週彈性工時（切換日之前一律為預設值，前端據此維持舊行為）──────────
  /** 新制是否已對今日生效。false 時不顯示確認對話框、不判早退逾時 */
  flexibleEnabled: boolean;
  /** 今日日別：work / rest_day / statutory_off / public_holiday */
  dayType?: ShiftDayTypeValue | null;
  /** 本人是否為今日活動日的預定人力（國定假日據此解鎖上下班打卡） */
  isActivityAssignee: boolean;
  /** 今日可否打上下班卡。**前端不自行重組日別規則**，只吃這個旗標 */
  canClockInOut: boolean;
  /** 不可打卡時的說明，可直接顯示給使用者 */
  clockLockReason?: string | null;
  /** 應下班時間 ＝ 實際上班打卡 ＋ 9 小時，依當日請假調整（請到下班者為假開始時刻）；尚未打上班卡為 null */
  expectedClockOutTime?: string | null;
  /** 正常下班帶終點（公司預設與自訂上下班時段皆為應下班 +30 分），晚於此即逾時 */
  normalClockOutUntil?: string | null;
  /** 早於此刻打下班卡才算早退；一般等於應下班時間，請到下班者往前留 5 分鐘交接 */
  earlyLeaveBefore?: string | null;
  /** 今日遲到界線（公司 09:30、自訂上下班時段 S+10 分、一上班就請假者為該回來的時刻 +5 分），晚於此打上班卡須填遲到原因；未切換為 null */
  lateAfter?: string | null;
  /** 今日下班打卡時填的專案工時佔比（尚未下班或系統補卡為空陣列） */
  projectAllocations?: ProjectAllocation[];
  /** 今天下班打卡是否須填專案佔比（已到專案工時上線日）；false 時維持上線前流程、不顯示今日專案工時卡片 */
  projectAllocationRequired?: boolean;
  /** 上班卡最晚可打的時間（當日有已核准請假才有值；全日請假為當日 00:00＝今日不開放）；無請假為 null */
  clockInNotAfter?: string | null;
}

/** 專案工時佔比（讀取：含案號與名稱供顯示） */
export interface ProjectAllocation {
  projectId: number;
  projectCode: string;
  projectName: string;
  /** 佔比 %（0.01 ~ 100，全部加總須為 100） */
  percentage: number;
}

/** 專案工時佔比（送出） */
export interface ProjectAllocationInput {
  projectId: number;
  percentage: number;
}

/** 系統補下班卡、尚未填專案佔比的日子（GET /attendances/missing-project-allocations） */
export interface MissingAllocationDay {
  id: number;
  /** yyyy-MM-dd */
  recordDate: string;
  clockInTime: string | null;
  clockOutTime: string | null;
}

export type ShiftDayTypeValue = 'work' | 'rest_day' | 'statutory_off' | 'public_holiday';

export const SHIFT_DAY_TYPE_LABELS: Record<ShiftDayTypeValue, string> = {
  work: '上班日',
  rest_day: '休假日',
  statutory_off: '例假日',
  public_holiday: '國定假日',
};

/**
 * 逾時下班原因的固定選項（2026-11）：下班打卡視窗以 radio 列出，另有自填欄「非以上請改填寫本欄位」。
 * 選項文字**原樣存入** `AttendanceRecord.ClockOutReason`（無分類欄位），故改字會讓新舊資料統計對不起來。
 * 早退原因、遲到原因仍為自由文字。
 */
export const OVERTIME_REASON_OPTIONS: readonly string[] = ['忘記打卡', '等候家人接送', '非處理公務', '加班'];

/** 選此項＝打卡成功後導向加班申請（鎖定事後申請）；無 `overtime-requests:write` 者不顯示 */
export const OVERTIME_REASON_APPLY = '加班';

export type ClockActionType ='clock-in' | 'clock-out' | 'overtime-start' | 'overtime-end';

export interface ClockActionRequest {
  latitude?: number;
  longitude?: number;
  overtimeRequestId?: number;
  /** 本次打卡為出差：後端以此值覆寫當日紀錄的 isBusinessTrip */
  isBusinessTrip?: boolean;
  /** 出差地（勾出差時必填、才送；未帶＝後端沿用當日既有值，皆空回 400） */
  businessTripLocation?: string;
  /** 上班打卡的遲到原因／下班打卡的早退・逾時原因。遲到／早退／逾時時為必填（出差亦同），後端會擋 */
  reason?: string | null;
  /** 瀏覽器回報的定位精度（公尺），僅供稽核 */
  accuracy?: number;
  /** POST /attendances/clock-challenge 取得的一次性挑戰碼（防機器人打卡，後端必填） */
  challengeToken?: string;
  /** Cloudflare Turnstile token（防機器人打卡；是否必填依後端 Turnstile:Mode） */
  turnstileToken?: string;
  /** 下班打卡必填：專案工時佔比，至少一筆、專案不重複、合計 100 */
  projectAllocations?: ProjectAllocationInput[];
}

/** 打卡挑戰碼：簽發後須等 minWaitMs 才可使用、expiresInMs 內有效（後端 AttendancePunchGuard） */
export interface ClockChallenge {
  token: string;
  minWaitMs: number;
  expiresInMs: number;
}
