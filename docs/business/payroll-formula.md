# 薪水計算公式（人事薪資模組）

> ⚠️ **兩制並存中。** 系統已實作《勞基法》§30-1「四週彈性工時」（09:00–18:00、午休 12:30–13:30、個人排例假／休假日），
> 但**是否生效由 `SystemSetting.FlexibleWorkStartDate` 決定**：`null` ＝ 尚未切換，全系統行為與本檔所述的現行制度
> （每日 08:00–17:00、午休 12:00–13:00）完全一致。判定基準一律是**資料自己的日期**（薪資看該月、加班看加班日），
> 不是「今天」—— 故切換後的歷史月份仍走舊制。規格見 [flexible-work-hours.md](flexible-work-hours.md)。
>
> 本檔中標註「四週彈性工時」的項目（第 13 條國定假日加倍工資、
> 第 12 條的三值日別）在切換日之前恆為 0 / 恆為舊行為。**加班時數上限（4 / 12 小時）例外**：
> 該上限與切換日無關，舊制（切換日之前）沿用相同數字，2026-09 起兩制皆已改為擋件（見第 12 條）。

0. **全薪**（2026-12 新增）= 底薪 + 伙食費 + 加班費(免稅)（`User.BaseSalary + MealAllowance + OvertimePay`）
   - 單一真相 [Api/Common/FullSalary.cs](../../Api/Common/FullSalary.cs)，**不入庫**（純衍生值）；員工管理 Tab1 薪資區顯示唯讀「全薪」欄（前端 `user-form.ts` 的 `fullSalary` 同一公式，兩處須同步）。
   - 用途：**勞保 / 健保級距 lookup、勞退自提提繳級距**（第 3、4、11 條）與**加班類時薪**（第 12 條加班費、第 14 條補休未休完津貼、補休總表金額）。
   - ⚠️ **日薪仍以底薪計**（第 1 條）：請假 / 颱風假扣薪、假日津貼、國定假日 / 加倍工資日加發一日薪皆不受影響（2026-12 業務決議）。
   - 薪資即時重算、無月結快照 → 查詢歷史月份時勞健保 / 勞退 / 補休津貼亦以新規則重算；已核准加班單的 `OvertimePayAmount` 快照不追溯，待下次結算（打加班結束卡 / 改出缺勤）才以全薪重算。
1. **日薪** = 底薪 ÷ 30（四捨五入至整數；**不用全薪**）
2. **假日津貼** = 日薪 × 假日執行活動天數（**上個月**歸月：以已核准假日執行活動申請的 `EndDate` 所屬月份歸月，獎金計入次月薪資。例：3 月活動 → 4 月薪資；跨月活動（如 3/30~4/2）EndDate=4/2 歸 4 月 → 5 月薪資）
   - **領津貼的人＝`TravelRequestParticipants` 清單上的人**，每人領 `COALESCE(TravelRequestParticipant.HolidayDays, TravelRequest.HolidayDays)` — 有勾選個人參與日期者領「勾選日期中屬假日者的**時段權重總和**」（全天 1.0 / 上半天 0.5 / 下半天 0.5，Submit 時快照至 `decimal(5,1)`）；未勾選（NULL）＝全程參與，沿用整單天數。清單為空＝該單無人領津貼。
   - **申請人不會自動計入（2026-09 改）**：要領津貼就得把自己加進參與執行人員清單（表單人員下拉本來就含自己），屆時比照一般參與者，可逐日勾選與半天。
     - 舊制另有一支 `SELECT tr.EmployeeId FROM TravelRequests` 的 `UNION ALL`，讓申請人**無條件**領整單 `HolidayDays`；申請人若又把自己勾進清單（實務上多數人都會），同一人會被 SUM 兩次而**領到雙倍**。移除該分支即同時修掉這個溢發。
     - 影響歷史：薪資為即時重算、無月結快照，故過去月份會跟著變。既有單以 [`Api/Data/Scripts/08-backfill-holiday-travel-applicant-participant.sql`](../../Api/Data/Scripts/08-backfill-holiday-travel-applicant-participant.sql) 把未列入清單的申請人補成參與者（全程參與，金額不變）；已列入者則由雙倍回正為單份。
   - 跨月活動不依個人參與日期拆月，一律以整單 `EndDate` 歸月。
   - **中點捨入**：天數可為 0.5 的倍數，奇數日薪 × .5 天必然落在 `.5` 中點，故金額一律 `Math.Round(日薪 × 天數, 0, MidpointRounding.AwayFromZero)`（`Math.Round` 預設是銀行家捨入，會少 1 元）。[PayrollReadService](../../Api/Services/Dapper/PayrollReadService.cs) 與簽核台預估 [PaymentRequestReadService.BuildHolidayAllowances](../../Api/Services/Dapper/PaymentRequestReadService.cs) 兩處須一致。
3. **勞保費** = `User.LaborInsuranceOverride ?? lookupBracket(全薪).EmployeeLabor`（2026-12 由底薪改全薪；覆寫優先；無覆寫則查級距表向上取最近級距）
4. **健保費** = `(User.HealthInsuranceOverride ?? lookupBracket(全薪).EmployeeHealth) × (1 + min(健保眷屬數, 3))`（覆寫優先；眷屬上限 3 口，第 4 口起不再加；眷屬數來自 `HealthInsuranceDependents` 表）
5. **事假扣薪** = 日薪 × 事假天數（按天數扣除全額薪資）
6. **病假扣薪** = 日薪 × 0.5 × 病假天數（按天數扣除半薪）
7. **生理假扣薪** = 日薪 × 0.5 × 生理假天數（按天數扣除半薪）
   - 限女性（`EmployeeProfile.Gender == "F"`）；每月 1 天、全年 12 天上限（見 [leave-rules.md](leave-rules.md)）。
   - **前 3 天/年（24h）為純生理假**，列「生理假扣薪」；**超過 3 天的部分併入「病假扣薪」**（兩者皆半薪，淨薪不變，差異僅在歸類）。
   - 拆分依「本年度本月之前已用生理假時數」判斷前 3 天額度是否用罄：`pureThisMonth = min(本月生理假時數, max(0, 24 − 本年度本月前生理假時數))`，餘額併入病假天數。
8. **家庭照顧假扣薪** = 日薪 × 家庭照顧假天數（按天數扣除全額薪資，公式同事假但**獨立一列**呈現）
   - 全年 7 日（56 小時）上限，法源《性別平等工作法》§20（見 [leave-rules.md](leave-rules.md#家庭照顧假規則2026-08-新增)）。
9. **育嬰留職停薪按比例**（2026-08 新增；非扣項，而是**應發項目的折減**）
   - 該月留停日曆天數由 `parentalSql` **逐日歸月**計算（假單區間 ∩ 當月區間），涵蓋 `parental_leave` 與 `parental_leave_daily`。
   - `留停天數 ≥ 當月天數` **且當月無其他應發／扣項**（加班費、上月假日津貼、`PayrollAdjustment` 其他加項／扣項皆為 0）→ **整月留停，該員工不產生薪資列**。有其中任一項仍會出單（底薪與加給折為 0），避免已賺得的金額憑空消失、且不計入月合計。
   - 折減率 `workRatio = max(0, 1 − 留停天數 ÷ 30)`，**底薪 + 伙食費 + 2 種加給**乘上此比例。與事假等無薪假的「日薪 × 天數」**完全等價**（日薪即底薪 ÷ 30）。
   - ⚠️ 刻意**不用**「(當月天數 − 留停天數) ÷ 30」：31 天的月份請 1 天留停時該式為 30/30 = 1，會完全不折減，「不支薪」形同無效。
   - **不折減**：勞保費、健保費（續保者仍繳全額）、勞退自提、加班費、假日津貼。實作上另存 `insuredSalary`（折減前**全薪**，2026-12 前為底薪）供**級距 lookup 與勞退自提**使用 —— 若用折減後薪資查級距會掉到低級距，等於把保費也按比例少扣。
   - `dailySalary` 在折減前先算好，避免事假 / 病假等扣薪被雙重折減。
   - ⚠️ **實領可能為負數**：在職天數少但保費全額時，差額即員工**應補繳的保費**。薪資編輯頁與薪資明細信皆顯示警示，提醒人事另行收取或辦理個人負擔部分遞延繳納（最長 3 年），勿直接寄送明細。系統**不做遞延帳**。
   - 詳見 [leave-rules.md §育嬰留職停薪規則](leave-rules.md#育嬰留職停薪規則2026-08-新增)。
10. **實領薪水** = 底薪 + 伙食費 + 加班費 + **加班費（加班申請）** + 加給合計 + 假日津貼 + **國定假日加倍工資** + **補休未休完津貼** + 其他加項 − 勞保費 − 健保費 − 事假扣薪 − 病假扣薪 − 生理假扣薪 − 家庭照顧假扣薪 − 其他扣項 − 勞退自提扣款
   - **加給合計** = 其他加給 + 代扣代付款（2 種來自 User 表，由最新生效 SalaryAdjustmentRecord 同步而來，亦可在基本資料手動覆寫，null/未填視為 0）
     - 2026-08 移除職務加給 / 主管加給 / 外派加給。DB 欄位（`Users` / `SalaryAdjustmentRecords` 各 3 欄）**刻意保留不 DROP** 作歷史封存，程式已完全不讀寫；同步用的 no-op migration 見 `RemoveThreeAllowancesFromModel`。
   - **加班費** 即 `User.OvertimePay`，畫面名稱為 **「加班費(免稅)」**（2026-11-05 更名）。員工另有 `User.ShowOvertimePay`（預設 true）：false 時薪資明細卡（人事薪資編輯與個人資訊共用）、個人資訊過往薪資表、薪資信**不列這一行**，但**金額照常計入實領**（業務決議只控制顯示，故明細加總會比實領少該金額）；Excel 總表不受影響。
   - **假日執行活動天數 / 假日津貼自 2026-12 薪資月份起不顯示**（假日執行活動已於四週彈性工時切換後退場，最後一批 10 月活動歸屬 11 月薪資）：明細卡、薪資清單欄與總計卡、Excel 兩欄、個人資訊、薪資信皆隱藏；該月仍有人有假日津貼時照常顯示（防呆，避免藏起實際發放的金額）。判定單一真相 `PayrollReadService.HolidayAllowanceHiddenFrom`，經 `EmployeePayrollDto.ShowHolidayAllowance` / `MonthlyPayrollDto.ShowHolidayAllowance` 帶給前端。
   - **加班費（加班申請）** 見第 12 條 —— 與 `User.OvertimePay`（人事手填的固定月額）**併存、不取代**，兩者是不同來源的兩筆錢，薪資單分列兩行。
   - 底薪與加給若當月有育嬰留停，已為折減後的金額（見第 9 條）。
11. **勞退自提扣款** = `lookupBracket(全薪).SalaryBracket` × `User.LaborPensionSelfContributionRate`（%，0~6 整數，員工自願提撥）÷ 100（四捨五入至整數）
   - **2026-12 改**：原為「底薪 × 自提率」不查級距，改為全薪查勞健保級距表（與第 3、4 條同一筆級距）後取級距金額 × 自提率；級距表為空時退回全薪本身。系統只有一張勞健保級距表，未另建勞退月提繳工資分級表。
   - 性質同 `LaborInsuranceOverride`/`HealthInsuranceOverride`：User 表直接欄位，**不**經過 SalaryAdjustmentRecord 歷史同步，可在基本資料 Tab 直接編輯（null 視為 0%）。
   - 查級距用 `insuredSalary`（育嬰留停折減前的全薪）。

12. **加班費（加班申請）** = Σ（該員工「上個月」加班日、已核准且 `CompensationType='pay'` 的加班單 `OvertimePayAmount`）（2026-08 新增）
    - **歸月：加班日所屬月份的「次月」薪資**（例：2026/08/15 加班 → 2026/09 薪資），與假日津貼同為「次月發放」。
    - **金額為快照**，於加班單核准當下寫入 `OvertimeRequest.OvertimePayAmount`，薪資端只做 `SUM`，**不即時重算**。
      刻意如此：薪資本身無月結快照表（見下方已知限制），若加班費也即時算，一次調薪會回溯改動所有歷史月份的加班費且無從稽核。
    - **倍率（分段累進，不是整段套一個倍率）**，單一真相 [Api/Common/OvertimePayCalculator.cs](../../Api/Common/OvertimePayCalculator.cs)：

      | 日別（`WorkDayTypes`） | 級距 | 計酬上限 |
      |---|---|---|
      | 上班日 `work` | 1–2h ×1.34、第 3 小時起 ×1.67 | 4 小時 |
      | 休假日 `rest_day` / 例假日 `statutory_off` | 1–2h ×1.34、第 3–8 小時 ×1.67、第 9 小時起 ×2.67 | 12 小時 |
      | **國定假日 `public_holiday`**（四週彈性工時才有） | **前 8 小時不計加班費**（改走第 13 條的薪資加項）、第 9 小時起**沿用上班日級距** | 4 小時（＝當日總工時 12 小時） |

      - **日別是三值、不是 `bool`（2026-09 改）**：原本只有 `isHoliday`，國定假日會誤落到 ×2.67 那套。
        解析走 `IShiftScheduleReadService.ResolveDayTypeAsync`（個人排班 → 國定假日 → 舊制行事曆）。
      - ⚠️ **切換日之前，國定假日一律收斂回 `rest_day`**（`OvertimePayCalculator.EffectiveDayType`）——
        舊制沒有第四種日別，不收斂的話地基上線當天所有歷史國定假日加班單的級距會靜默變動。
      - ⚠️ 收斂函式**不可套 `WorkDayTypes.Normalize`**：那支的語意是「員工可勾選的三值」，
        會把 `public_holiday` 當非法值打回 `work`（實測症狀：切換日打開後國定假日加班反而變回平日級距、前 8 小時也沒扣掉）。
      - **國定假日的申請時數有兩種語意**（§6.3.1）：主管排了活動日且本人為預定人力者（來源 A）打的是正常上下班卡，
        加班單只填第 9 小時起；未排活動日者（來源 B）上下班卡鎖定，加班單填**當日全部出勤時數**。
        `OvertimePayCalculator.ToPayableTierHours` 依 `IsActivityAssigneeAsync` 判定，只對來源 B 扣掉前 8 小時。
      - **快照欄**：`OvertimeRequest.OvertimeDayType`（nvarchar(20)）為新真相，舊的 `IsHolidayOvertime`（bit）
        兩欄一起寫；既有列**刻意不 backfill**，讀取端一律走 `OvertimePayCalculator.SnapshotDayType` 退回舊欄。
      - **超出上限（2026-09 起改為擋件，不分補休或加班費）**：原「截斷計酬、不擋送出」設計曾以
        「只在加班費側硬擋並不對稱」為由兩種補償方式都不擋，但工時上限是勞基法規範本身，與員工
        選擇補休或領加班費無關，不擋等於系統放行違法排班。`OvertimeRequestHandler` 的
        Create / Update / Submit 一律以 `OvertimePayCalculator.ExceedsCap` 檢查，超出時回 400（訊息見
        `OvertimePayCalculator.CapMessage`，依日別與是否為活動日預定人力給不同文案）；與切換日無關
        （`ResolveDayContextAsync` 本就把切換日前的日別收斂回 work / rest_day，沿用相同 4 / 12 小時上限）。
        試算端點 `GET /overtime-requests/estimate` 同步回傳 `exceedsCap` / `blockMessage`，
        表單改為**兩種補償方式都查詢試算**（不再只在選「加班費」時才打 API），
        `blockMessage` 非 null 時前端擋下儲存／送出按鈕。
        超出上限、不計酬的時數另存快照 `OvertimeRequest.ExcessHours`（2026-09 新增，新單恆為 0，
        僅擋件上線前送出的歷史單可能有值）：簽核詳情頁 `OvertimeTaskDetailDto.ExcessHours` 直接讀
        這個快照欄，**不可**用 `EstimatedHours − PayableHours` 現場推算 —— 是否為活動日預定人力
        屬送簽當下的事實，事後從日別反推不出來（舊寫法對國定假日一律扣 8 小時，活動日預定人力
        的申請時數其實不含前 8 小時，會被誤扣成負值又被 `max(0, …)` 蓋掉，看起來「沒超時」但其實算錯）。

13. **國定假日出勤加倍工資**（2026-09 新增，四週彈性工時 §6.3.1）＝ 上月國定假日出勤天數 × 日薪
    - 月薪已內含當日 1 日工資，故**另加發 1 日日薪**，當日合計 2 倍。**出勤即加發一日，不按時數比例折算**。
    - **歸月同加班費與假日津貼：加班日所屬月份的次月薪資。**
    - ⚠️ **出勤事實有兩種來源，取數必須 UNION 兩張表並依 (人, 日期) 去重**：
      | 來源 | 事實 | 憑證 |
      |---|---|---|
      | A | 主管排了活動日、本人為預定人力 | 只有 `AttendanceRecords` 的上班打卡，**根本不會有加班單** |
      | B | 未排活動日 | 只有已核准的 `OvertimeRequests` |

      只掃加班單 → 來源 A 整批領不到；兩表相加而不去重 → 來源 A 又提第 9 小時起加班單者**領兩份日薪**。
      實作以 `UNION`（非 `UNION ALL`）達成去重，故一天恆計 1（見 `PayrollReadService` 的 `publicHolidayWorkSql`）。
    - **國定假日的判準是 `CalendarDay.IsHoliday` 且 `Description` 非空** —— 行事曆把週六日也標成 `IsHoliday = 1`，
      只是沒有名稱。只看旗標會把每個週末都算成國定假日。
      **反過來說，名稱打什麼字都會算國定假日**：某天不給加倍工資（例：2027 春節初四、初五來源為「補假」→ 匯入成「彈性休假日」，預設比照國定假日）
      須到〈行事曆管理〉把名稱**清空**，不可改成其他文字；改完勿再按年度匯入（整年重建會蓋回）。行事曆管理頁頂端有說明提示（2026-12）。
    - **切換日（`SystemSetting.FlexibleWorkStartDate`）之前一律不計**，`null` ＝ 尚未切換 ＝ 全部為 0。
      這個薪資項是新制才有的東西，回溯到舊月份會讓歷史薪資憑空變大。
    - 日薪用**折減前**的值（同假日津貼）；育嬰留停整月剔除的判定也要看這個天數，否則整月留停卻在國定假日
      出勤過的人會整列消失、該筆加倍工資憑空不見。
    - **加倍工資日（`DoublePayDay`，選舉投票日等，2026-11 新增）併入同一行**（顯示為「國定假日／加倍工資日」，欄位不改名、Excel 不增欄）：
      HR 於行事曆管理頁登錄，**當天不改任何人的日別**（照個人排班：上班日照常打卡、休假日需加班單、例假日全鎖），
      只對**當天有上班打卡（`ClockInTime` 非空）**者加發 1 日日薪 —— 含賣店／餐廳排班人員、原排定上班者、活動日預定人力（活動日優先已把當天改成上班日）。
      ⚠️ **刻意不收加班單**：原排定休假日者的加班照一般休假日計酬、不加發（休假日上下班卡鎖定，只有加班卡，`ClockInTime` 為空，故不會被算進來）。
      不套切換日條件。⚠️ **不可改在行事曆上填名稱**：有名稱就會被 `PublicHolidayRule` 判成國定假日、蓋過所有人的排班與配額，且年度匯入會洗掉。
      不可與國定假日同日（後端擋）。薪資即時重算，刪除後該月加倍工資即消失。
      **適用對象（2026-12）**：每筆加倍工資日設「全體員工」或「指定員工」（`AppliesToAll` + 子表 `DoublePayDayUser`）。
      依勞動部函釋，投票日只有**具投票權**的勞工應放假、出勤才須加倍；**地區性選舉 / 補選**只有**設籍**於該選區者有投票權，
      判斷依據是戶籍地（不是工作地，故不可借用颱風假的 `WorkCounty`）。戶籍地址為自由文字、補選常只到鄉鎮層級，
      故由 HR 依人事資料卡逐一勾選名單，系統不自動判定；挑選畫面刻意**不顯示**戶籍資訊（個資，2026-12 決議）。
      **投票資格（2026-12，單一真相 `Common/VotingEligibility`）**：不論全體或指定，再排除 ① 員工管理勾選「無中華民國投票權」者（外籍等，`User.HasNoVotingRight`）；
      ② 投票日前一日未達年齡者 —— 選舉年滿 20 歲、公民投票年滿 18 歲（`DoublePayDay.ElectionType`，選舉與公投同日選公投），
      年齡算至投票日前一日（選罷法 §4），即 `Birthday < 投票日 − N 年`；`ElectionType` 為 NULL（2026-12 前的舊資料）不檢查年齡、生日未填視為符合。
      指定名單內含不具投票權者時後端點名擋下。
      SQL 條件：`p.AppliesToAll = 1 OR EXISTS (名單內有此人)`。名單內的人若之後被刪除，該列隨之清掉，名單可能變成 0 人＝不對任何人加發（安全側）。

14. **補休未休完加班津貼**（2026-09 新增，四週彈性工時 §7.5）＝ Σ(到期 lot 剩餘時數 × **原始加班費率快照**) × 時薪
    - 補休改為逐筆 lot 後才有的項目，規則見 [leave-rules.md §逐筆 lot 制](leave-rules.md)。
    - **結算月＝到期月的次月**：7/31 到期 → 8 月薪資；隔年 1/31 → 隔年 2 月。
      取數視窗是「`ExpiresAt` 落在上個月」的半開區間，故同一個 lot 只會被結算到一次。
    - **費率必須取 lot 上的 `RateSnapshot`**（加班核准當下寫入），**不可事後重算** —— 重算會拿到改版後的費率。
      時薪則取**現行**全薪的 `ROUND(全薪 ÷ 240, 2)`（2026-12 由底薪改全薪；薪資本來就是即時重算、無月結快照）。
    - 全薪取**折減前**的值 —— 這批時數是過去半年賺得的，不該因為結算當月剛好在育嬰留停而縮水。
    - 薪資單上的項目名稱含民國年期間（例「115年7-12月補休時數未完畢津貼」），由
      `CompensatoryLotService.SettlementLabel(expiresAt)` 產生並以 `CompensatorySettlementNote` 帶到三個顯示層。
    - ⚠️ **期初 lot 的 `RateSnapshot` 為 NULL**（無從得知當時費率），SQL 以 `ISNULL(RateSnapshot, 0)` 計算，
      故期初餘額到期時金額為 0、**不會**自動換成津貼，交人工處理。
    - ⚠️ 本項**不寫 `CompensatoryLots.SettledAt` / `SettledAmount`**：薪資即時重算，另寫一份落地金額
      等於製造第二個真相，兩者遲早對不起來。

    - **時薪** = `ROUND(全薪 ÷ 240, 2)`（月薪 ÷ 30 ÷ 8；**2026-12 起以全薪＝底薪 + 伙食費 + 加班費(免稅)為基礎**，原為底薪；試算 / 快照 / 補休總表三個取數點皆走 `FullSalary.Of`）。分母直接寫 240 而非除兩次；**刻意不沿用 `dailySalary`**（該值已先 ROUND 到整數元，再除 8 會繼承取整誤差）。
    - **捨入**：各分段保留原始小數，**只在總額捨入一次**（`AwayFromZero`，同假日津貼；逐段捨入再加總會漂移）。
    - **時數來源（2026-10 防灌工時改版）**：給付基準 ＝ `OvertimeSettlement.BillableHours` ＝ `SettledHours ?? EstimatedHours`。
      **新單依實際加班打卡結算**（`SettledHours = min(核准的 EstimatedHours, 加班結束 − 開始)`，捨去到 0.1 小時，沒打加班卡＝0），
      **舊單（`SettledHours` 為 null）沿用申請時數 `EstimatedHours`** —— 薪資即時重算、無月結快照，舊單改規則＝改寫歷史月份薪資，故絕不 backfill。
      終局核准當下與每次打加班結束卡 / 管理者修改出缺勤時重算快照（`PayableHours` / 金額 / 級距），**送簽中**的快照仍以申請時數算（簽核台級距顯示用）。
      舊文「與補休的換算基準一致、送簽當下即可確定金額」已不成立 —— 新單金額在核准後、依打卡才確定。詳見 [attendance-clock-rules.md §加班給付依實際打卡結算](attendance-clock-rules.md)。
    - **日別判定**走 `WorkCalendarHelper.IsHolidayAsync`（行事曆有資料看 `IsHoliday`、沒資料退回六日）。
      ⚠️ **排班制員工（`IsShiftWorker`）恆判為平日**（4 小時上限），這是與請假同源的既定語意，刻意不為加班開特例。
      勞基法 §36 / §39 對排班制的例假 / 休息日另有規定，**此點待 HR 確認**；若需區分，正解是給 `CalendarDay` 加排班制專屬日別，不是在計算器裡挖洞。
    - **超出上限截斷計酬、但不擋送出**（⚠ 此條為歷史說明：2026-09 起已改為**擋件**，不分補休或加班費，見 [flexible-work-hours.md](flexible-work-hours.md)；僅擋件上線前送出的舊單可能仍有 `ExcessHours`）：`EstimatedHours` 是預估值，擋件會讓員工無法如實登記加班事實；補休路徑本來就沒有上限，只在加班費側硬擋並不對稱。超出部分以 `ExcessHours` 於表單 / 簽核台 / 快照全鏈路可見。
    - **加班申請送件檢查（2026-10 防灌工時，Create / Update / Submit 共用 `OvertimeRequestGuard`，每月上限於核准時再檢一次）**：
      ① 補登期限：加班日期最早為今天往前 7 天（`MaxBackdateDays`）；
      ② 同一人同一日只能有一張非「已拒絕」的加班單（草稿 / 簽核中 / 退回修改中 / 已核准皆算，編輯自己那張不算）；
      ③ ~~當日已有涵蓋全天的已核准有薪假不可申請加班~~ **2026-12 取消**：正常上班日請全天假者可申請加班（事前 / 事後），上班日的加班結算一律扣除正常上班時段重疊、只計下班後時段，故不與請假重複給付；改為**例假日不可申請**（`ClockDayPolicy.AllowsOvertimeRequest`，原本只在打加班卡時擋）；
      ④ 每月上限 `SystemSetting.MonthlyOvertimeLimit`（預設 46，≤ 0 視為不限制）：該加班日所屬月份「已核准 ＋ 簽核中 ＋ 本單」的**申請時數**合計不得超過；核准時只計「已核准 ＋ 本單」，避免調低上限後互卡；
      ④-2 每期（三個月）上限 `SystemSetting.QuarterlyOvertimeLimit`（預設 138，≤ 0 不限制，2026-10-28 新增）：期別固定 11–1 / 2–4 / 5–7 / 8–10 月（`OvertimeRequestGuard.QuarterRange`），口徑與核准時再檢同每月上限；期起日早於 2026-11-01（`QuarterlyLimitEffectiveFrom`）的期別不檢查；
      ⑤ 單日時數上限（上班日 4h / 假日 12h）本就**不分補休或加班費**一律擋件（沿用，未改）。
    - **國定假日出勤加倍工資的加班單來源（`publicHolidayWorkSql`）**：只計 `ISNULL(SettledHours, EstimatedHours) > 0` 的已核准加班單 —— 新單沒打加班卡（結算 0）不算出勤一天。
    - **與補休二擇一**：`CompensationType='pay'` 的加班單**不計入補休池**（`LeaveRequestHandler.ComputeCompensatoryAsync` 已加此條件），避免同一段工時領兩次。詳見 [leave-rules.md §補休](leave-rules.md)。
    - **不折減、不計投保薪資**：育嬰留停不按比例折減（本就是實績金額）、不計入勞健保投保薪資與勞退自提提繳基準（已知簡化）。⚠ 手填的 `User.OvertimePay`（加班費(免稅)）2026-12 起屬全薪的一部分、**有**計入級距；本項（加班申請算出的加班費）仍不計入。
    - **育嬰留停出單判斷**：`hasOtherItems` 已納入本項，否則整月留停者上月已賺得的加班費會憑空消失。
    - **揭露範圍（2026-09）**：金額只給**申請人本人**（表單即時試算 / 唯讀快照 / 加班申請清單）與
      `GET /reports/overtime` 持 `reports-overtime:amount` 者。**簽核詳情頁一律不顯示金額**
      —— 金額 ÷ 時數 = 時薪 × 加權倍率 → 可反推底薪，而審核者是全公司每一位主管、無從整批授予薪資權限。
      改列 `OvertimePayCalculator.SplitHourTiers(PayableHours, IsHolidayOvertime)` 導出的**分段計酬級距**
      （`2.0 小時 × 1.34`、`1.0 小時 × 1.67`），該值只是 DTO 內既有兩欄的重新排版，資訊量為零，故不另立權限碼。
      ⚠️ 申請人本人從簽核詳情頁進入時同樣看不到金額（他在自己的表單 / 清單頁照常看得到），屬刻意取捨。

15. ~~**彈性休假日出勤加班費**~~（2026-09-28 新增，**2026-09-29 移除**）
    - 彈性休假日（原行事曆「補假」）改回**比照國定假日**：出勤計入第 13 條「國定假日加倍工資」
      （前 8 小時加發 1 日日薪），第 9 小時起走加班申請。原本「依打卡時數自動計酬（1.34／1.67／2.33）」
      的薪資項目、Excel 總表兩欄（彈性休假日出勤時數／加班費）與薪資單列已整批移除。

> 人事薪資為動態計算，不儲存於資料庫。可於清單頁「匯出總表」輸出當月 Excel（一位員工一列 × 40 欄的全部薪資欄位 + 合計列，合計取自後端 `MonthlyPayrollDto` 的 Total* 欄，不在前端重算）。
> 薪資編輯頁與薪資明細信件額外顯示該月**所有已核准的請假紀錄**（全假別，非僅事假/病假/家庭照顧假）。

### 銷假對扣薪的影響（2026-08）

`LeaveRequest.Hours` 的語意是**剩餘有效時數** —— 銷假核准後由 [`LeaveRevocationService.ApplyAsync`](../../Api/Services/LeaveRevocationService.cs) 從逐日重算並遞減，全數銷完則 `ApprovalStatus` 轉 `cancelled`（不在 `approved` 集合內）。因此 [`PayrollReadService`](../../Api/Services/Dapper/PayrollReadService.cs) 的三段 SQL（`leaveSql` / `priorMenstrualSql` / `leaveDetailSql`）**不需任何改動即自動正確**。

- 銷假只能取消**今天（含）以後**的請假日，故不會回頭更動已休完的日子。
- 生理假「年度前 3 天半薪」的門檻只決定金額掛「生理假扣薪」還是「病假扣薪」哪一行 —— 兩者扣薪率同為 `日薪 × 0.5`，**對實領薪水零影響**。
- 補休池（`ComputeCompensatoryAsync`）公式不需改：銷假只把來自 `earned` 的時數還回池子，不會讓已到期作廢的期初額度復活。

> **月底當天的小時假（2026-12-16 修正）**：原本只比 `StartDate <= 當月最後一天 00:00`，月底當天 09:00 起的事假 / 病假 / 家庭照顧假
> 兩個月都不會扣到；現另納入 `EndDate < 次月 1 日` 者（請假明細同步）。月底開始、跨到次月的假單維持由次月扣整張，避免重複扣。
>
> **既有已知限制（非銷假引入）**：`leaveSql` 以「區間相交 + 整單 `SUM(Hours)`」計算扣薪，**跨月假單會被兩個月各扣一次全額**。銷假後 `Hours` 遞減，兩個月等比例變小，錯誤形態不變、不會惡化。若要修正，正解是把扣薪改為「逐日歸月」（需要一張請假逐日明細表）。
>
> ⚠️ **新增長期型假別時不得沿用 `leaveSql` 的寫法** —— 2026-08 新增的育嬰留職停薪動輒橫跨數月，若沿用區間相交會災難性放大這個 bug，故 `parentalSql` 改以「假單區間 ∩ 當月區間」的日期交集逐日歸月。`parental_leave` 為連續日曆天型、`parental_leave_daily` 強制單日，兩者用同一段交集即可正確歸月，不需 `LeaveDayExpander` 逐日展開。
> 健保費若眷屬數 ≥ 1，PDF 與信件會在金額右側補註腳「（含健保眷屬 N 口）」。

---

## 薪資欄位連動規則（重要 / 避免遺忘）

人事薪資模組仰賴 `User` 表的 **4 個薪資欄位**，這 4 個欄位的「真實來源」是員工人事資料卡的「薪資調整歷史（`SalaryAdjustmentRecord`）」。**每次新增 / 修改 / 刪除欄位時，三個位置必須同步更新**。

### 資料流（Source of Truth）

```
SalaryAdjustmentRecord（人事資料卡 Tab 2，多筆歷史）
   │
   │  PUT /users/{id}/profile
   │  → EmployeeProfileHandler.UpsertAsync
   │  → 取 EffectiveDate ≤ Asia/Taipei 今日 中 EffectiveDate 最大的那一筆
   │  → 寫回 User 表（4 個欄位一次同步）
   ▼
User 表 4 個薪資欄位（基本資料 Tab 1 可手動覆寫）
   │
   │  GET /payroll?year=YYYY&month=MM
   │  → PayrollReadService 直接讀 User.* 計算
   ▼
EmployeePayrollDto / 月度合計 / 薪資編輯頁 / 薪資明細 Email + PDF
```

### 4 個欄位對照表

| # | 名稱 | SalaryAdjustmentRecord | User 欄位 | EmployeePayrollDto | NetSalary 角色 |
|---|---|---|---|---|---|
| 1 | 底薪 | `BaseSalary` | `BaseSalary` | `BaseSalary` | 加項 |
| 2 | 伙食費 | `MealAllowance` | `MealAllowance` | `MealAllowance` | 加項 |
| 3 | 其他加給 | `OtherAllowance` | `OtherAllowance` | `OtherAllowanceAmount` ⚠️ | 加項 |
| 4 | 代扣代付款 | `AdjustmentDifference` | `AdjustmentDifference` | `AdjustmentDifference` | 加項 |

> ⚠️ **代扣代付款的顯示名稱與識別字刻意不一致**：2026-08 由「調整差額」更名為「代扣代付款」，
> 但程式識別字（entity 屬性 / DTO / DB 欄位 / 前端 formControlName）**一律沿用 `AdjustmentDifference`**，
> 未做 rename migration。改動只在顯示層（表單 label、表格表頭「代扣代付」、薪資明細頁、薪資明細信、人事資料卡 PDF）。
> 這是 2 種加給中**唯一允許負數**的欄位（前端無 `min="0"`），代員工扣繳 / 代墊款項走這一欄。

> ⚠️ `EmployeePayrollDto.OtherAllowanceAmount` 命名特例：因 DTO 既有 `OtherAddition`/`OtherDeduction` 用「Other」字首，為避免歧義改用 `OtherAllowanceAmount`，前端 model 對應 `otherAllowanceAmount`。其它 3 個欄位三層命名一致。

> **2026-08 已移除**：職務加給 `PositionAllowance` / 主管加給 `DutyAllowance` / 外派加給 `OverseasAllowance`。
> 程式碼（entity / DTO / Dapper SQL / 公式 / 前端表單與薪資單 / PDF）已全數移除，
> 但 `Users` 與 `SalaryAdjustmentRecords` 兩張表的 6 個 DB 欄位**刻意保留不 DROP** —— 薪資調整歷史是稽核紀錄，DROP 無法回復。
> `RemoveThreeAllowancesFromModel` 是一支 Up / Down 皆留空的 no-op migration，唯一作用是讓 ModelSnapshot 追上 entity，
> 避免日後 `dotnet ef migrations add` 自動夾帶 `DropColumn`。

### 同步觸發 & 規則

- **觸發點**：`PUT /users/{id}/profile`（人事資料卡 Tab 2 儲存）
- **挑選紀錄**：`EffectiveDate <= Clock.Now.Date`（Asia/Taipei）中 `EffectiveDate` 最大的一筆
- **無符合紀錄**：完全不動 `User` 表（沿用既有值）
- **null 處理**：SalaryAdjustmentRecord 上的加給為 `decimal?`，`null` 同步後寫回 `User` 仍為 `null`；薪資公式視 `null` 為 `0`
- **手動覆寫**：基本資料 Tab 1 可直接編輯這 4 個欄位（呼叫 `PATCH /users/{id}`）；下次儲存人事資料卡時又會被最新生效紀錄覆蓋——以薪資調整歷史為**最終真實來源**

### 加 / 改 / 刪薪資欄位的 Checklist

新增或修改其中一個欄位，**必須同步以下 14 處**（漏一處就會壞掉；其中第 6 / 12 項漏改是**外洩**，比壞掉更嚴重）：

1. `Api/Models/Entities/SalaryAdjustmentRecord.cs` — entity 欄位
2. `Api/Models/Entities/User.cs` — entity 欄位 + 對應 Configuration / Migration
3. `Api/Models/Dtos/UserDtos.cs` — `UserDto` / `CreateUserRequest` / `UpdateUserRequest`
4. `Api/Services/Dapper/UserReadService.cs` — 3 處 SELECT / tuple / 映射
5. `Api/Handlers/UserHandler.cs` — Create + Update 接收 form 欄位（薪資段落包在 `PayrollFieldAccess.CanSeeSalary` 內）
6. ⚠️ `Api/Common/PayrollFieldAccess.cs` — `Mask(UserDto)` 的抹除清單（**漏改＝無 `users:salary-read` 者看得到該欄**）
7. `Api/Handlers/EmployeeProfileHandler.cs` — 同步邏輯 `user.Xxx = latestSalary.Xxx`
8. `Api/Services/Dapper/PayrollReadService.cs` — `employeeSql` SELECT、迴圈讀取、`netSalary` 公式、月度 `Sum`
9. `Api/Models/Dtos/PayrollDtos.cs` — `EmployeePayrollDto` + `MonthlyPayrollDto` 的 `Total*`
10. `Api/Handlers/PayrollHandler.cs` — `BuildPaySlipHtml` 應發項目區塊
11. 前端：`Admin/.../users/models/user.model.ts` + `user-form.ts` (FormGroup / patchValue / submit) + `user-form.html`
12. ⚠️ 前端：`Admin/.../users/pages/user-form/user-form.ts` 的 `SALARY_CONTROLS` 常數（**漏改＝該欄不會被 disable，會出現在無權者的畫面與送出的 payload**）
13. 前端：`Admin/.../payroll/models/payroll.model.ts` + `payroll-list.html` (summary 或 column) + `payroll-form.html` (應發項目)
14. 文件：本檔（更新 7 個欄位對照表 + 公式 + Checklist 數字）+ [hr-profile.md](hr-profile.md)（薪資自動同步條目）

> **新增「薪資項目」（非 User 欄位、由 SQL 算出的加減項，例如國定假日加倍工資）時**另有一組地雷，
> 與上表 14 處部分重疊但**不可只做上表**：
>
> | # | 位置 | 漏改的症狀 |
> |---|---|---|
> | a | `EmployeePayrollDto` 的**位置參數** | 39 個參數多為 `decimal`，插在中間會**靜默錯位**、編譯器擋不住。**新欄一律加在最末端** |
> | b | `PayrollReadService` 的 `results.Add(...)` | 同上，順序必須與 DTO 一字不差 |
> | c | `MonthlyPayrollDto` 的 `Total*` ＋ `results.Sum(...)` | 畫面 summary 與匯出合計列少一欄 |
> | d | `payroll-list.ts` 的 `exportExcel()`：`headers` / `rows` / `totalRow` **三個並列陣列** | 三者長度不一致 → 欄位整排錯位 |
> | e | 同檔的 `rawNumberCols` **硬編欄索引** | **插欄會讓索引整體位移**，天數欄被套上千分位、金額欄失去千分位 |
> | f | `PayrollHandler.BuildPaySlipHtml` | 薪資明細信少一列；⚠️ 斑馬色靠 `rowIdx` 累加，**新增列一定要 `rowIdx++`**，否則其後每一列底色全反過來 |
> | g | `payroll-detail-card.ts` | 畫面明細少一列（員工自助的「過往薪資」也共用這個元件） |
> | h | 育嬰留停的 `hasOtherItems` 判定 | 整月留停但有該筆金額者**整列消失**，金額憑空不見 |

---

## 誰看得到薪資欄位（欄位級權限，2026-08）

「進得了員工管理」不等於「看得到薪資」。`users:read` 只決定能否開啟員工管理，**薪資與可反推薪資的欄位另需 `users:salary-read`**（2026-10 起獨立權限碼，Module「員工管理」；原借用「人事薪資」模組的 `payroll:read`，已脫鉤）。

| 範圍 | 需要 | 缺少時 |
|---|---|---|
| 員工管理 Tab1 的 8 個薪資 / 勞健保欄 | `users:salary-read` | API 回 `null`，前端整段不 render、控制項 `disable()` |
| 員工管理 Tab2「薪資調整歷史」 | `users:salary-read` | API 回 `[]`，前端整區不 render |
| Tab3「每月健保費試算」（＝健保覆寫 ×(1+眷屬數)，可反推投保金額） | `users:salary-read` | getter 早退回 `null`，區塊自動關閉。**眷屬名單本身不受限** |
| 列印人事資料卡 PDF 的薪資頁 | `users:salary-read` | 整個 PAGE 3 連同 `addPage()` 一起跳過，輸出 2 頁 |
| 勞健保級距 lookup（`insurance-brackets/lookup?salary=`） | `users:salary-read`（前端不訂閱） | 不發出請求 —— 該端點權限與 users 正交，留著等於開一條由底薪反推級距的側門 |
| **寫入**（`POST /users`、`PATCH /users/{id}`、`PUT /users/{id}/profile` 的薪資部分） | `users:salary-read` | 靜默忽略（不回 403，其他欄位照常存檔）。薪資調整歷史為**條件式**整批替換，無權者送空陣列不會刪光既有歷史 |
| 加班紀錄報表的「加班費」欄（`GET /reports/overtime`） | `reports-overtime:read` + `reports-overtime:amount` | API 回 `null`，前端整欄消失（含 Excel 匯出的條件式 spread）；時數與「補償方式」照看 |
| 簽核詳情頁的加班費（`GET /approval-tasks/{appType}/{id}`） | — | **一律不回金額**（`OvertimeTaskDetailDto` 已無 `OvertimePayAmount`），改回 `hourTiers` 級距；不另立權限碼 |

**不受影響**：`GET /me/user`、`GET /me/profile`、`GET /me/payroll`（員工看自己的薪資是既有需求）；銀行帳號 / 存摺封面 / 投保起日 / 扶養人數 / 健保眷屬名單 / 期初補休時數 / 寄送薪資表旗標。

實作單一真相：後端 [`Api/Common/PayrollFieldAccess.cs`](../../Api/Common/PayrollFieldAccess.cs)、前端 `user-form.ts` 的 `canSeeSalary` + `SALARY_CONTROLS`。規範見 [backend-design.md 欄位級權限](../backend-design.md) 與 [frontend-design.md 依權限隱藏表單區塊](../frontend-design.md)。

> ✅ **已脫鉤（2026-10）**：`payroll:read` 只控「人事薪資」選單與 `/admin/payroll` 月薪列表；員工管理薪資欄改看 `users:salary-read`。上線時 migration 已為持有 `payroll:read` 的角色回填新碼（行為不變），之後由 Superadmin 於角色管理頁視需要取消勾選。
> ⚠️ **JWT 快照**：`permissions` 是登入 / refresh 當下的快照，角色權限異動後需**重新登入**才生效。

## 員工自助查詢過往薪資（2026-08 新增）

員工從右上角頭像 →「個人資訊」→ **「過往薪資」Tab**（第 4 個，在「健保眷屬」右邊）可查自己**近 12 個月**的薪資明細，走 `GET /me/payroll?months=12`（登入即可，不需 `payroll:read`）。

- **同一份公式**：後端逐月呼叫 `CalculateMonthlyPayrollAsync(year, month, employeeId)` —— 就是人事薪資頁用的那支，只多帶員工過濾，**不另開一套計算**。因此員工看到的數字與 `/admin/payroll` 逐欄相同。
- **前端同一份版型**：清單列（年月 / 底薪 / 加班費 / 加班費(加班申請) / 假日津貼 / 勞健保 / 實領）點「明細」展開共用元件 [`<app-payroll-detail-card>`](../../Admin/src/app/shared/components/payroll-detail-card.ts)，與人事薪資調整頁 `payroll-form` 共用。
- **到職前的月份不列入**（Handler 依 `HireDate` 提早 break）；入職當月的勞保費仍按加保天數比例，與既有公式一致。
- **當月會標「本月尚未結算」badge** —— 當月請假 / 加班尚未結束，數字還會變動。

> ⚠️ **已知限制：回溯歷史月份用的是「現在的」底薪**。薪資為動態計算、**無月結快照表**，`PayrollReadService` 的員工查詢直接讀 `Users` 表當下的底薪 / 加給 / 勞健保覆寫，因此期間調過薪的員工，過往月份會以**現行**底薪重算，與當時實發不符（`PayrollAdjustments`、請假、假日活動則按年月正確歸屬）。
> 前端「過往薪資」Tab 頂端已明確加註「依目前薪資設定即時重算，實際發放金額以人事寄送的薪資明細為準」。
> 若日後要真正的歷史紀錄，正解是新增月結快照表（人事結算 / 寄送薪資單時寫入），而非在計算端回推。
> （加班費（加班申請）不受此限 —— 它在核准當下就存了金額快照，調薪不會回溯改動。）

### 其他已知限制（2026-08）

- **加班單延遲核准會靜默改動已寄出的月份**：8/31 的加班單若拖到 10 月才核准，9 月薪資單已寄出，重算 9 月才會突然多出這筆錢而無人察覺。
  受限於「薪資無月結快照表」，本期不修；建議後續加一支「核准日晚於歸屬月月底」的稽核清單。
- **假日津貼 × 假日加班費可能雙重給付**：同一個週六若同時有已核准的「假日執行活動」（領日薪 × 天數）與 `CompensationType='pay'` 的加班單，兩筆都會進次月薪資。
  系統目前**不硬擋**（屬業務決策）：試算端點回傳 `hasHolidayTravelConflict`，加班表單以紅色警示呈現，讓申請人與審核者看得到。若 HR 要求硬擋，再另案處理。
- **加班費（加班申請）不計入投保薪資 / 勞退提繳基準**：屬已知簡化（手填加班費(免稅)自 2026-12 起已計入全薪級距）。

---

## 跨業務關聯

- **健保眷屬資料 / 上限 3 口計算** → [hr-profile.md](hr-profile.md)
- **底薪 / 伙食費 / 2 種加給自動同步**（薪資調整紀錄 → User.BaseSalary / MealAllowance / OtherAllowance / AdjustmentDifference） → [hr-profile.md](hr-profile.md)
- **假日執行活動的歸月規則** → [application-forms.md](application-forms.md)
- **加班申請的補償方式（補休 / 加班費）與倍率規則** → [application-forms.md](application-forms.md)、[leave-rules.md](leave-rules.md)
- **事假 / 病假 / 家庭照顧假的扣薪天數來源、銷假規則** → [leave-rules.md](leave-rules.md)
- **勞健保級距 lookup（級距表 entity）** → [database-schema.md](../database-schema.md)（`InsuranceBracket`）
- **PayrollHandler 計算邏輯實作** → [Api/Handlers/PayrollHandler.cs](../../Api/Handlers/PayrollHandler.cs)
- **PayrollReadService SQL** → [Api/Services/Dapper/PayrollReadService.cs](../../Api/Services/Dapper/PayrollReadService.cs)

## 颱風假不給薪扣薪（2026-10-23）

- **公式**：颱風假扣薪 ＝ 日薪（折減前，底薪 ÷ 30 四捨五入）× 不給薪未出勤天數（全天 1、半天 0.5）；金額 `Math.Round(…, 0, AwayFromZero)`。計入實領扣項。
- **天數判定**（`DisasterPayDeduction`，純函式）：不給薪 ∧ 本人當日工作日 ∧ 停班時段無打卡重疊 ∧ 停班時段無核准請假。給薪者恆為 0。整月育嬰留停被剔除薪資單者不扣。
- **新欄位**（皆加在 DTO 最末端）：`EmployeePayrollDto.DisasterUnpaidDays` / `DisasterDeduction`、`MonthlyPayrollDto.TotalDisasterDeduction`；薪資明細信新增「颱風假不給薪扣薪」列並計入扣項合計。
- 給薪的颱風假不產生薪資項目，只退回請假時數（假單 Hours 改變會連帶影響事假／病假扣薪）。
- 薪資即時重算、無月結快照：修改已發薪月份的給薪設定會讓歷史薪資跟著變。
- 欄位連動 checklist：薪資列 DTO → `PayrollReadService` → 薪資明細信（`PayrollHandler.BuildPaySlipHtml`）→ 前端 `payroll.model` / `<app-payroll-detail-card>` / Excel 總表（插欄會使 `rawNumberCols` 索引位移）。
- 詳見 [disaster-day-off.md](disaster-day-off.md)。
