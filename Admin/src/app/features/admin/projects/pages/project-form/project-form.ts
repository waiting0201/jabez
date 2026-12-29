import {ChangeDetectorRef, Component, computed, inject, OnInit, signal} from '@angular/core';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {DecimalPipe} from '@angular/common';
import {FormArray, FormBuilder, FormGroup, ReactiveFormsModule, Validators} from '@angular/forms';
import {HttpErrorResponse} from '@angular/common/http';
import {ProjectService} from '../../services/project.service';
import {DEFAULT_ACCOUNTING_CLOSE_TIME, isAccountingClosed, ProjectPaymentSchedule, ProjectStatus} from '../../models/project.model';
import {DepartmentService} from '../../../departments/services/department.service';
import {Department} from '../../../departments/models/department.model';
import {AuthService} from '../../../../../core/auth/services/auth.service';
import {UserService} from '../../../users/services/user.service';
import {UserLookup} from '../../../users/models/user.model';

import {ScrollIntoViewDirective} from '@shared/directives/scroll-into-view.directive';

@Component({
  selector: 'app-project-form',
  templateUrl: './project-form.html',
  imports: [ReactiveFormsModule, RouterLink, DecimalPipe, ScrollIntoViewDirective],
})
export class ProjectForm implements OnInit {
  private fb = inject(FormBuilder);
  private projectService = inject(ProjectService);
  private deptService = inject(DepartmentService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private cdr = inject(ChangeDetectorRef);
  private auth = inject(AuthService);
  private userService = inject(UserService);

  departments: Department[] = [];
  loadingDepts = true;
  isEdit = false;
  isClosed = false;
  /** 唯讀模式：已結案 OR 無 projects:write 權限 */
  isReadOnly = false;
  projectId = 0;
  errorMsg = signal('');
  businessPercentage = signal<number | null>(null);
  reservedAmount = signal<number | null>(null);
  reservedPercentage = signal<number | null>(null);
  /** 實收金額（自動計算：SUM(schedules.depositAmount)） */
  computedReceivedAmount = signal<number>(0);

  // ── 它部門協助同仁（原部門可見性之外，被圈選者也看得到此專案）──
  assistantUsers = signal<UserLookup[]>([]);
  /** 已圈選的使用者 Id */
  assistantIds = signal<string[]>([]);
  /** 名單內已離職 / 不在 lookup 者的顯示名稱（取自專案詳情回傳） */
  private assistantNames = signal<Map<string, string>>(new Map());
  /** 專案所屬部門（同部門者原本就看得到，不列入候選） */
  projectDeptId = signal<number | null>(null);
  pickerDeptId = signal<number | null>(null);
  pickerSearch = signal('');

  readonly assistantCandidates = computed(() => {
    const own = this.projectDeptId();
    const dept = this.pickerDeptId();
    const q = this.pickerSearch().trim();
    return this.assistantUsers().filter(u =>
      u.status === 'active'
      && (own == null || u.departmentId !== own)
      && (dept == null || u.departmentId === dept)
      && (!q || u.name.includes(q)));
  });

  readonly assistantSelected = computed(() => {
    const users = new Map(this.assistantUsers().map(u => [u.id, u]));
    const names = this.assistantNames();
    return this.assistantIds().map(id => {
      const u = users.get(id);
      return {
        id,
        name: u?.name ?? names.get(id) ?? '（未知）',
        deptName: this.deptName(u?.departmentId),
        inactive: !u || u.status !== 'active',
      };
    });
  });

  form = this.fb.group({
    code:            ['', Validators.required],
    name:            ['', Validators.required],
    status:          ['active' as ProjectStatus, Validators.required],
    startDate:       ['', Validators.required],
    endDate:         [''],
    departmentId:    [{value: null as number | null, disabled: true}, Validators.required],
    contractAmount:  [null as number | null, [Validators.required, Validators.min(0)]],
    businessAmount:  [null as number | null, [Validators.required, Validators.min(0)]],
    remainingAmount: [null as number | null, [Validators.min(0)]],
    googleDriveUrl:  ['', Validators.required],
    accountingCloseDate: [''],
    accountingCloseTime: [''],   // 留空＝23:59（當天整天可用）
    schedules:       this.fb.array<FormGroup>([]),
  });

  /** 目前填的關帳時間是否已過（標籤旁「已關帳」badge） */
  closedNow(): boolean {
    return isAccountingClosed(this.accountingCloseAt());
  }

  /** 日期＋時分合併為 yyyy-MM-ddTHH:mm:00；未填日期回空字串（＝不設關帳） */
  private accountingCloseAt(): string {
    const {accountingCloseDate: date, accountingCloseTime: time} = this.form.getRawValue();
    return date ? `${date}T${time || DEFAULT_ACCOUNTING_CLOSE_TIME}:00` : '';
  }

  get schedulesArray(): FormArray<FormGroup> {
    return this.form.get('schedules') as FormArray<FormGroup>;
  }

  get scheduleControls(): FormGroup[] {
    return this.schedulesArray.controls as FormGroup[];
  }

  ngOnInit() {
    // 預設依權限決定唯讀（新增模式或尚未載入專案資料時亦適用）
    this.isReadOnly = !this.auth.hasPermission('projects:write');

    this.deptService.getAll().subscribe({
      next: d => {
        this.departments = d;
        this.loadingDepts = false;
        if (!this.isReadOnly) this.form.get('departmentId')!.enable();
        this.cdr.markForCheck();
      },
      error: () => {
        this.loadingDepts = false;
        if (!this.isReadOnly) this.form.get('departmentId')!.enable();
        this.errorMsg.set('載入部門資料失敗。');
      },
    });
    this.userService.getLookup().subscribe({
      next: u => this.assistantUsers.set(u ?? []),
      error: () => {},
    });
    this.form.get('departmentId')!.valueChanges.subscribe(v => this.projectDeptId.set(v ?? null));

    this.form.get('contractAmount')!.valueChanges.subscribe(val => {
      const computed = val != null && val >= 0 ? Math.round(val * 0.6) : null;
      this.form.get('businessAmount')!.setValue(computed, { emitEvent: false });
      this.updateBusinessPercentage();
    });
    this.form.get('businessAmount')!.valueChanges.subscribe(() => {
      this.updateBusinessPercentage();
    });
    // schedules 任何變動都即時重算實收金額
    this.schedulesArray.valueChanges.subscribe(() => this.recomputeReceivedAmount());

    const id = this.route.snapshot.paramMap.get('id');
    if (id) {
      this.isEdit = true;
      this.projectId = +id;
      this.projectService.getById(this.projectId).subscribe({
        next: p => {
          if (!p) return;
          this.isClosed = p.status === 'closed';
          this.isReadOnly = this.isClosed || !this.auth.hasPermission('projects:write');
          this.form.patchValue({
            code:            p.code,
            name:            p.name,
            status:          p.status,
            startDate:       p.startDate ? p.startDate.substring(0, 10) : '',
            endDate:         p.endDate ? p.endDate.substring(0, 10) : '',
            departmentId:    p.departmentId ?? null,
            contractAmount:  p.contractAmount ?? null,
            businessAmount:  p.businessAmount ?? null,
            remainingAmount: p.remainingAmount ?? null,
            googleDriveUrl:  p.googleDriveUrl ?? '',
            accountingCloseDate: p.accountingCloseDate ? p.accountingCloseDate.substring(0, 10) : '',
            accountingCloseTime: p.accountingCloseDate ? p.accountingCloseDate.substring(11, 16) : '',
          });

          this.projectDeptId.set(p.departmentId ?? null);
          this.assistantIds.set((p.assistants ?? []).map(a => a.userId));
          this.assistantNames.set(new Map((p.assistants ?? []).map(a => [a.userId, a.name])));

          this.schedulesArray.clear();
          const schedules = [...(p.paymentSchedules ?? [])].sort((a, b) => a.periodNo - b.periodNo);
          schedules.forEach(s => this.schedulesArray.push(this.buildScheduleGroup(s)));
          this.recomputeReceivedAmount();

          if (this.isReadOnly) this.form.disable();
          this.cdr.markForCheck();
        },
        error: () => this.errorMsg.set('載入專案資料失敗。'),
      });
    }
  }

  private buildScheduleGroup(s?: Partial<ProjectPaymentSchedule>): FormGroup {
    return this.fb.group({
      id:            [s?.id ?? (typeof crypto !== 'undefined' && crypto.randomUUID ? crypto.randomUUID() : this.fallbackUuid())],
      billingDate:   [s?.billingDate ? String(s.billingDate).substring(0, 10) : ''],
      billingAmount: [s?.billingAmount ?? null],
      invoiceDate:   [s?.invoiceDate ? String(s.invoiceDate).substring(0, 10) : ''],
      invoiceAmount: [s?.invoiceAmount ?? null],
      depositDate:   [s?.depositDate ? String(s.depositDate).substring(0, 10) : ''],
      depositAmount: [s?.depositAmount ?? null],
      deductionNote: [s?.deductionNote ?? ''],
    });
  }

  /** 舊瀏覽器或非 HTTPS 情境下的簡易 UUID fallback */
  private fallbackUuid(): string {
    return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, c => {
      const r = Math.random() * 16 | 0;
      const v = c === 'x' ? r : (r & 0x3 | 0x8);
      return v.toString(16);
    });
  }

  private deptName(id: number | null | undefined): string {
    return id == null ? '' : (this.departments.find(d => d.id === id)?.name ?? '');
  }

  isAssistant(userId: string): boolean {
    return this.assistantIds().includes(userId);
  }

  toggleAssistant(userId: string) {
    if (this.isReadOnly) return;
    this.assistantIds.update(ids => ids.includes(userId) ? ids.filter(x => x !== userId) : [...ids, userId]);
  }

  onPickerDeptChange(value: string) {
    this.pickerDeptId.set(value ? +value : null);
  }

  onPickerSearch(value: string) {
    this.pickerSearch.set(value);
  }

  addSchedule() {
    if (this.isReadOnly) return;
    this.schedulesArray.push(this.buildScheduleGroup());
  }

  removeSchedule(index: number) {
    if (this.isReadOnly) return;
    this.schedulesArray.removeAt(index);
  }

  /** 即時計算某一期扣款金額（發票 − 入帳），兩值任一缺失則回傳 null */
  deductionFor(index: number): number | null {
    const g = this.scheduleControls[index];
    if (!g) return null;
    const inv = g.get('invoiceAmount')!.value as number | null;
    const dep = g.get('depositAmount')!.value as number | null;
    if (inv == null || dep == null) return null;
    return inv - dep;
  }

  private updateBusinessPercentage() {
    const contract = this.form.get('contractAmount')!.value;
    const business = this.form.get('businessAmount')!.value;
    if (contract != null && contract > 0 && business != null && business >= 0) {
      const pct = Math.round((business / contract) * 100);
      this.businessPercentage.set(pct);
      this.reservedAmount.set(contract - business);
      this.reservedPercentage.set(100 - pct);
    } else {
      this.businessPercentage.set(null);
      this.reservedAmount.set(null);
      this.reservedPercentage.set(null);
    }
  }

  private recomputeReceivedAmount() {
    const total = this.scheduleControls.reduce((sum, g) => {
      const v = this.toNumberOrNull(g.get('depositAmount')!.value);
      return sum + (v ?? 0);
    }, 0);
    this.computedReceivedAmount.set(total);
  }

  submit() {
    if (this.form.invalid || this.isReadOnly) return;
    const v = this.form.getRawValue();
    if (!v.departmentId) {
      this.errorMsg.set('請選擇部門。');
      return;
    }
    if (v.status === 'closed' && !confirm('確定要將此專案設為「已結案」嗎？結案後將無法再修改或刪除。')) return;
    const dept = this.departments.find(d => d.id === v.departmentId);
    const schedules = this.scheduleControls.map((g, idx) => ({
      id:            g.get('id')!.value as string,
      periodNo:      idx + 1,
      billingDate:   (g.get('billingDate')!.value as string) || null,
      billingAmount: this.toNumberOrNull(g.get('billingAmount')!.value),
      invoiceDate:   (g.get('invoiceDate')!.value as string) || null,
      invoiceAmount: this.toNumberOrNull(g.get('invoiceAmount')!.value),
      depositDate:   (g.get('depositDate')!.value as string) || null,
      depositAmount: this.toNumberOrNull(g.get('depositAmount')!.value),
      deductionNote: (g.get('deductionNote')!.value as string) || null,
    }));

    const payload = {
      code:             v.code!,
      name:             v.name!,
      status:           v.status! as ProjectStatus,
      startDate:        v.startDate!,
      endDate:          v.endDate || undefined,
      departmentId:     v.departmentId!,
      departmentName:   dept?.name,
      contractAmount:   v.contractAmount ?? undefined,
      businessAmount:   v.businessAmount ?? undefined,
      remainingAmount:  v.remainingAmount ?? undefined,
      googleDriveUrl:   v.googleDriveUrl || undefined,
      paymentSchedules: schedules,
      assistantUserIds: this.assistantIds(),
      // 關帳時間：有值即設定；編輯時清空欄位＝送 clear 旗標（後端 null 代表「不變更」）
      accountingCloseDate:      this.accountingCloseAt() || undefined,
      ...(this.isEdit && !v.accountingCloseDate ? {clearAccountingCloseDate: true} : {}),
    };
    const obs = this.isEdit
      ? this.projectService.update(this.projectId, payload)
      : this.projectService.create(payload);
    this.errorMsg.set('');
    obs.subscribe({
      next: () => this.router.navigate(['/admin/projects']),
      error: (err: HttpErrorResponse) => {
        this.errorMsg.set(err.error?.message || '儲存失敗，請稍後再試。');
      },
    });
  }

  private toNumberOrNull(val: unknown): number | null {
    if (val === null || val === undefined || val === '') return null;
    const n = Number(val);
    return Number.isFinite(n) ? n : null;
  }
}
