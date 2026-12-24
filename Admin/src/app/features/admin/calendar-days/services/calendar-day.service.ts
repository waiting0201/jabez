import {Injectable, inject} from '@angular/core';
import {HttpClient} from '@angular/common/http';
import {Observable} from 'rxjs';
import {
  CalendarDay, CalendarDayCreateDto, CalendarDayUpdateDto, CalendarImportResult,
  DoublePayDay, DoublePayDayCreateDto, DoublePayDayUpdateDto,
  DeptLookupRow, UserLookupRow, DoublePayIneligibleUser, ElectionType,
} from '../models/calendar-day.model';
import {environment} from '@/environments/environment';

@Injectable({providedIn: 'root'})
export class CalendarDayService {
  private http = inject(HttpClient);
  private base = `${environment.apiUrl}/calendar-days`;

  /** 查詢指定年份所有日曆資料 */
  getByYear(year: number): Observable<CalendarDay[]> {
    return this.http.get<CalendarDay[]>(this.base, {params: {year}});
  }

  /** 從政府 API 匯入指定年份行事曆 */
  importYear(year: number): Observable<CalendarImportResult> {
    return this.http.post<CalendarImportResult>(`${this.base}/import`, null, {params: {year}});
  }

  /** 手動新增單筆日曆資料 */
  create(data: CalendarDayCreateDto): Observable<CalendarDay> {
    return this.http.post<CalendarDay>(this.base, data);
  }

  /** 更新單筆日曆資料 */
  update(id: number, changes: CalendarDayUpdateDto): Observable<CalendarDay> {
    return this.http.put<CalendarDay>(`${this.base}/${id}`, changes);
  }

  /** 刪除單筆日曆資料 */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  /** 查詢指定年份的加倍工資日 */
  getDoublePayDays(year: number): Observable<DoublePayDay[]> {
    return this.http.get<DoublePayDay[]>(`${this.base}/double-pay`, {params: {year}});
  }

  /** 新增加倍工資日 */
  createDoublePayDay(data: DoublePayDayCreateDto): Observable<DoublePayDay> {
    return this.http.post<DoublePayDay>(`${this.base}/double-pay`, data);
  }

  /** 該投票日不具投票權的員工（無投票權 / 未滿年齡），只回原因不回生日 */
  getDoublePayIneligible(date: string, electionType: ElectionType): Observable<DoublePayIneligibleUser[]> {
    return this.http.get<DoublePayIneligibleUser[]>(`${this.base}/double-pay/ineligible`, {params: {date, electionType}});
  }

  /** 修改加倍工資日的名稱與適用對象 */
  updateDoublePayDay(id: number, data: DoublePayDayUpdateDto): Observable<DoublePayDay> {
    return this.http.put<DoublePayDay>(`${this.base}/double-pay/${id}`, data);
  }

  /** 刪除加倍工資日 */
  deleteDoublePayDay(id: number): Observable<void> {
    return this.http.delete<void>(`${this.base}/double-pay/${id}`);
  }

  /** 部門清單（輕量端點，供加倍工資日挑選員工篩選） */
  getDepartmentLookup(): Observable<DeptLookupRow[]> {
    return this.http.get<DeptLookupRow[]>(`${environment.apiUrl}/departments/lookup`);
  }

  /** 員工清單（輕量端點，全公司；地區性選舉的投票權看戶籍，與部門可見性無關） */
  getUserLookup(): Observable<UserLookupRow[]> {
    return this.http.get<UserLookupRow[]>(`${environment.apiUrl}/users/lookup`);
  }
}
