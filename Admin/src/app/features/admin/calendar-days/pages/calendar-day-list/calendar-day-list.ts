import {Component, OnInit, inject, signal, computed} from '@angular/core';
import {FormsModule} from '@angular/forms';
import {CalendarDayService} from '../../services/calendar-day.service';
import {
  CalendarDay, DeptLookupRow, DoublePayDay, ELECTION_TYPE_LABELS, ElectionType, UserLookupRow,
} from '../../models/calendar-day.model';
import {ToastrService} from 'ngx-toastr';
import {DatePipe} from '@angular/common';
import {AuthService} from '@core/auth/services/auth.service';
import {MAX_REQUEST_DATE, MIN_REQUEST_DATE} from '@shared/utils/date-bounds';

/** 星期對照表（台灣中文） */
const WEEKDAY_LABELS = ['日', '一', '二', '三', '四', '五', '六'];

@Component({
  selector: 'app-calendar-day-list',
  templateUrl: './calendar-day-list.html',
  imports: [FormsModule, DatePipe],
})
export class CalendarDayList implements OnInit {
  private svc = inject(CalendarDayService);
  private toastr = inject(ToastrService);
  private auth = inject(AuthService);

  canWrite()  { return this.auth.hasPermission('calendar-days:write'); }
  canDelete() { return this.auth.hasPermission('calendar-days:delete'); }

  /** 目前選擇的年份，預設今年 */
  selectedYear = signal<number>(new Date().getFullYear());

  /** 選單可用的年份範圍（前後 3 年） */
  yearOptions = computed<number[]>(() => {
    const current = new Date().getFullYear();
    return Array.from({length: 7}, (_, i) => current - 3 + i);
  });

  /** 所有日曆資料（來自 API） */
  days = signal<CalendarDay[]>([]);

  /** 載入中狀態 */
  loading = signal<boolean>(false);

  /** 匯入中狀態 */
  importing = signal<boolean>(false);

  /** 行內編輯中的記錄 id（同時只允許一筆） */
  editingId = signal<number | null>(null);

  /** 行內編輯暫存值 */
  editingIsHoliday = signal<boolean>(false);
  editingDescription = signal<string>('');

  /** 加倍工資日（選舉投票日等），與行事曆分開存放 */
  doublePayDays = signal<DoublePayDay[]>([]);

  /** 加倍工資日的日期集合（yyyy-MM-dd），供表格列加註 badge */
  doublePayDates = computed(() => new Set(this.doublePayDays().map(d => d.date.slice(0, 10))));

  /** 加倍工資日表單（新增與編輯共用；editingDoublePayId 非 null＝編輯，日期不可改） */
  editingDoublePayId = signal<number | null>(null);
  newDoublePayDate = signal<string>('');
  newDoublePayName = signal<string>('');
  /** 適用對象：true＝全體員工；false＝指定員工（地區性選舉 / 補選） */
  newDoublePayAll = signal<boolean>(true);
  newDoublePayUserIds = signal<string[]>([]);
  /** 投票類型（決定年齡門檻）；'' ＝ 尚未選（編輯舊資料時） */
  newDoublePayElectionType = signal<ElectionType | ''>('election');
  savingDoublePay = signal<boolean>(false);
  readonly electionTypeLabels = ELECTION_TYPE_LABELS;

  /** 該投票日不具投票權的員工 → 原因（無投票權 / 未滿 N 歲），挑選區據此反灰 */
  ineligible = signal<Map<string, string>>(new Map());
  private ineligibleSeq = 0;

  /** 展開人名清單的加倍工資日 id */
  expandedDoublePayId = signal<number | null>(null);

  /** 挑選員工用的部門 / 員工清單（第一次切到「指定員工」才載入） */
  pickerDepartments = signal<DeptLookupRow[]>([]);
  pickerUsers = signal<UserLookupRow[]>([]);
  private pickerLoaded = false;
  pickerDeptId = signal<number | null>(null);
  pickerSearch = signal<string>('');

  /** 候選人：在職員工，依部門 / 姓名篩選 */
  readonly pickerCandidates = computed(() => {
    const deptId = this.pickerDeptId();
    const q = this.pickerSearch().trim();
    return this.pickerUsers().filter(u =>
      u.status === 'active'
      && (!deptId || u.departmentId === deptId)
      && (!q || u.name.includes(q)));
  });

  /** 已選員工（含已離職、不在候選清單者，名稱取自 lookup 或編輯中那筆的回傳）；reason 非 null＝不具投票權、儲存會被擋 */
  private editingUserNames = new Map<string, string>();
  readonly pickerSelected = computed(() => {
    const names = new Map(this.pickerUsers().map(u => [u.id, u.name]));
    const ineligible = this.ineligible();
    return this.newDoublePayUserIds().map(id => ({
      id, name: names.get(id) ?? this.editingUserNames.get(id) ?? '（未知員工）',
      reason: ineligible.get(id) ?? null,
    }));
  });

  readonly minDate = MIN_REQUEST_DATE;
  readonly maxDate = MAX_REQUEST_DATE;

  ngOnInit(): void {
    this.loadData();
  }

  /** 該日是否為加倍工資日 */
  isDoublePayDay(dateStr: string): boolean {
    return this.doublePayDates().has(dateStr.slice(0, 10));
  }

  /** 切換年份時重新載入 */
  onYearChange(year: number): void {
    this.selectedYear.set(Number(year));
    this.cancelEdit();
    this.resetDoublePayForm();
    this.loadData();
  }

  /** 取得星期中文標籤 */
  getWeekdayLabel(dateStr: string): string {
    const d = new Date(dateStr);
    return WEEKDAY_LABELS[d.getDay()];
  }

  /** 是否為週末（六日） */
  isWeekend(dateStr: string): boolean {
    const day = new Date(dateStr).getDay();
    return day === 0 || day === 6;
  }

  /** 載入該年行事曆資料 */
  loadData(): void {
    this.loading.set(true);
    this.svc.getByYear(this.selectedYear()).subscribe({
      next: (data) => {
        this.days.set(data);
        this.loading.set(false);
      },
      error: () => {
        this.toastr.error('載入行事曆資料失敗');
        this.loading.set(false);
      },
    });
    this.loadDoublePayDays();
  }

  /** 載入該年加倍工資日 */
  loadDoublePayDays(): void {
    this.svc.getDoublePayDays(this.selectedYear()).subscribe({
      next: (data) => this.doublePayDays.set(data),
      error: () => this.toastr.error('載入加倍工資日失敗'),
    });
  }

  /** 切換適用對象；切到「指定員工」時載入挑選清單 */
  setDoublePayAll(all: boolean): void {
    this.newDoublePayAll.set(all);
    if (!all) this.loadPicker();
    this.refreshIneligible();
  }

  onDoublePayDateChange(date: string): void {
    this.newDoublePayDate.set(date);
    this.refreshIneligible();
  }

  onElectionTypeChange(type: ElectionType | ''): void {
    this.newDoublePayElectionType.set(type);
    this.refreshIneligible();
  }

  /** 依日期 + 投票類型重查不具投票權名單（只在「指定員工」時需要；後回先到以序號丟棄舊回應） */
  private refreshIneligible(): void {
    const seq = ++this.ineligibleSeq;
    const date = this.newDoublePayDate();
    const type = this.newDoublePayElectionType();
    if (this.newDoublePayAll() || !date || !type) { this.ineligible.set(new Map()); return; }
    this.svc.getDoublePayIneligible(date, type).subscribe({
      next: list => { if (seq === this.ineligibleSeq) this.ineligible.set(new Map(list.map(x => [x.userId, x.reason]))); },
      error: () => { if (seq === this.ineligibleSeq) this.ineligible.set(new Map()); },
    });
  }

  ineligibleReason(userId: string): string | null {
    return this.ineligible().get(userId) ?? null;
  }

  private loadPicker(): void {
    if (this.pickerLoaded) return;
    this.pickerLoaded = true;
    this.svc.getDepartmentLookup().subscribe({
      next: d => this.pickerDepartments.set(d ?? []),
      error: () => {},
    });
    this.svc.getUserLookup().subscribe({
      next: u => this.pickerUsers.set(u ?? []),
      error: () => { this.pickerLoaded = false; this.toastr.error('載入員工清單失敗'); },
    });
  }

  isPicked(userId: string): boolean {
    return this.newDoublePayUserIds().includes(userId);
  }

  togglePicked(userId: string): void {
    // 不具投票權者只能移除、不能加入
    if (!this.isPicked(userId) && this.ineligibleReason(userId)) return;
    this.newDoublePayUserIds.update(ids =>
      ids.includes(userId) ? ids.filter(x => x !== userId) : [...ids, userId]);
  }

  /** 把目前篩選出的候選人全部加入名單（略過不具投票權者） */
  pickAllCandidates(): void {
    const add = this.pickerCandidates().filter(u => !this.ineligibleReason(u.id)).map(u => u.id);
    this.newDoublePayUserIds.update(ids => [...new Set([...ids, ...add])]);
  }

  /** 進入編輯：把該筆帶回表單 */
  editDoublePayDay(day: DoublePayDay): void {
    this.editingDoublePayId.set(day.id);
    this.newDoublePayDate.set(day.date.slice(0, 10));
    this.newDoublePayName.set(day.name);
    this.editingUserNames = new Map(day.users.map(u => [u.userId, u.name]));
    this.newDoublePayUserIds.set(day.users.map(u => u.userId));
    this.newDoublePayElectionType.set(day.electionType ?? '');
    this.setDoublePayAll(day.appliesToAll);
  }

  /** 清空表單（取消編輯 / 儲存成功後） */
  resetDoublePayForm(): void {
    this.editingDoublePayId.set(null);
    this.newDoublePayDate.set('');
    this.newDoublePayName.set('');
    this.newDoublePayAll.set(true);
    this.newDoublePayUserIds.set([]);
    this.newDoublePayElectionType.set('election');
    this.ineligibleSeq++;
    this.ineligible.set(new Map());
    this.editingUserNames = new Map();
    this.pickerDeptId.set(null);
    this.pickerSearch.set('');
  }

  /** 新增或儲存加倍工資日 */
  saveDoublePayDay(): void {
    const editId = this.editingDoublePayId();
    const date = this.newDoublePayDate();
    const name = this.newDoublePayName().trim();
    const appliesToAll = this.newDoublePayAll();
    const userIds = appliesToAll ? [] : this.newDoublePayUserIds();
    const electionType = this.newDoublePayElectionType();
    if (!date) { this.toastr.warning('請選擇日期'); return; }
    if (!name) { this.toastr.warning('請填寫名稱'); return; }
    if (!electionType) { this.toastr.warning('請選擇投票類型'); return; }
    if (!appliesToAll && userIds.length === 0) { this.toastr.warning('請至少勾選一位適用員工'); return; }
    if (this.savingDoublePay()) return;

    this.savingDoublePay.set(true);
    const req$ = editId === null
      ? this.svc.createDoublePayDay({date, name, appliesToAll, userIds, electionType})
      : this.svc.updateDoublePayDay(editId, {name, appliesToAll, userIds, electionType});
    req$.subscribe({
      next: () => {
        this.toastr.success(editId === null ? '已新增加倍工資日' : '已儲存加倍工資日');
        if (editId !== null && date < this.todayStr()) {
          this.toastr.info('該日已過，次月薪資的加倍工資會跟著重算，若已發薪請另行處理。');
        }
        this.resetDoublePayForm();
        this.savingDoublePay.set(false);
        // 新增的日期可能不在目前選擇的年份，切到該年才看得到
        const year = Number(date.slice(0, 4));
        if (year !== this.selectedYear()) this.onYearChange(year);
        else this.loadDoublePayDays();
      },
      error: (err) => {
        this.toastr.error(err?.error?.message ?? (editId === null ? '新增失敗' : '儲存失敗'));
        this.savingDoublePay.set(false);
      },
    });
  }

  private todayStr(): string {
    const d = new Date();
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  }

  toggleExpandDoublePay(id: number): void {
    this.expandedDoublePayId.update(cur => cur === id ? null : id);
  }

  /** 刪除加倍工資日 */
  deleteDoublePayDay(day: DoublePayDay): void {
    const label = day.date.slice(0, 10);
    if (!confirm(`確定要刪除加倍工資日 ${label}（${day.name}）嗎？\n刪除後，當天出勤者的加倍工資會從薪資中移除。`)) return;

    this.svc.deleteDoublePayDay(day.id).subscribe({
      next: () => {
        this.doublePayDays.update(list => list.filter(d => d.id !== day.id));
        if (this.editingDoublePayId() === day.id) this.resetDoublePayForm();
        this.toastr.success('刪除成功');
      },
      error: () => this.toastr.error('刪除失敗'),
    });
  }

  /** 從政府 API 匯入當年行事曆 */
  importYear(): void {
    const year = this.selectedYear();
    if (!confirm(`確定要匯入 ${year} 年行事曆資料嗎？\n若已有資料將會覆蓋（加倍工資日另外存放，不受影響）。`)) return;

    this.importing.set(true);
    this.svc.importYear(year).subscribe({
      next: (result) => {
        // 回傳的是摘要而非日期清單，清單一律重新查詢
        this.toastr.success(`已匯入 ${year} 年行事曆，共 ${result.totalDays} 天（假日 ${result.holidays} 天）`);
        this.importing.set(false);
        this.loadData();
      },
      error: () => {
        this.toastr.error('匯入失敗，請確認網路連線或稍後再試');
        this.importing.set(false);
      },
    });
  }

  /** 進入行內編輯模式 */
  startEdit(day: CalendarDay): void {
    this.editingId.set(day.id);
    this.editingIsHoliday.set(day.isHoliday);
    this.editingDescription.set(day.description ?? '');
  }

  /** 取消編輯 */
  cancelEdit(): void {
    this.editingId.set(null);
  }

  /** 儲存行內編輯 */
  saveEdit(day: CalendarDay): void {
    this.svc.update(day.id, {
      isHoliday: this.editingIsHoliday(),
      description: this.editingDescription(),
    }).subscribe({
      next: (updated) => {
        this.days.update(list =>
          list.map(d => d.id === updated.id ? updated : d)
        );
        this.toastr.success('更新成功');
        this.editingId.set(null);
      },
      error: () => this.toastr.error('更新失敗'),
    });
  }

  /** 刪除單筆記錄 */
  delete(day: CalendarDay): void {
    const label = new Date(day.date).toLocaleDateString('zh-TW');
    if (!confirm(`確定要刪除 ${label} 的行事曆資料嗎？`)) return;

    this.svc.delete(day.id).subscribe({
      next: () => {
        this.days.update(list => list.filter(d => d.id !== day.id));
        this.toastr.success('刪除成功');
      },
      error: () => this.toastr.error('刪除失敗'),
    });
  }
}
