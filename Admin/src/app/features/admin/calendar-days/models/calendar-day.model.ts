export interface CalendarDay {
  id: number;
  date: string;        // "2026-01-01T00:00:00"
  isHoliday: boolean;
  description: string;
  year: number;
}

/** 匯入結果摘要（POST /calendar-days/import 回傳的是摘要，不是日期清單） */
export interface CalendarImportResult {
  year: number;
  totalDays: number;
  holidays: number;
  workdays: number;
}

export interface CalendarDayCreateDto {
  date: string;
  isHoliday: boolean;
  description?: string;
}

export interface CalendarDayUpdateDto {
  isHoliday: boolean;
  description?: string;
}

/**
 * 加倍工資日（選舉投票日等）：不改任何人的日別，當天照個人排班出勤，
 * 有上班打卡者於次月薪資加發 1 日日薪（併入「國定假日／加倍工資日」一行）。
 * 與行事曆分開存放，年度匯入不會覆蓋。
 *
 * 適用對象（2026-12）：appliesToAll＝全體員工（全國性選舉）；false＝僅 users 名單
 * （地區性選舉 / 補選只有設籍於該選區、有投票權者適用）。
 */
export interface DoublePayDay {
  id: number;
  date: string;        // "2026-11-28T00:00:00"
  name: string;
  appliesToAll: boolean;
  users: DoublePayDayUser[];
  /** election 選舉（年滿 20 歲）/ referendum 公民投票（年滿 18 歲）；null＝2026-12 前的舊資料，不檢查年齡 */
  electionType: ElectionType | null;
}

export type ElectionType = 'election' | 'referendum';

export const ELECTION_TYPE_LABELS: Record<ElectionType, string> = {
  election:   '選舉',
  referendum: '公民投票',
};

/** 該投票日不具投票權的員工（無投票權 / 未滿 N 歲），挑選畫面據此反灰 */
export interface DoublePayIneligibleUser {
  userId: string;
  reason: string;
}

export interface DoublePayDayUser {
  userId: string;
  name: string;
}

export interface DoublePayDayCreateDto {
  date: string;        // yyyy-MM-dd
  name: string;
  appliesToAll: boolean;
  userIds: string[];   // appliesToAll = false 時至少 1 人
  electionType: ElectionType;
}

/** 修改名稱與適用對象（日期不可改）；名單整批替換 */
export interface DoublePayDayUpdateDto {
  name: string;
  appliesToAll: boolean;
  userIds: string[];
  electionType: ElectionType;
}

/** 加倍工資日挑選員工用（/departments/lookup、/users/lookup 輕量端點） */
export interface DeptLookupRow { id: number; name: string; parentId: number | null; }
export interface UserLookupRow { id: string; name: string; departmentId?: number | null; status: string; }
