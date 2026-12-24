using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using Jabez.Api.Common;
using Jabez.Api.Data;
using Jabez.Api.Models.Dtos;
using Jabez.Api.Models.Entities;
using Jabez.Api.Services.Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jabez.Api.Handlers;

public sealed class CalendarDayHandler(AppDbContext db, ICalendarDayReadService reader)
{
    private static readonly HttpClient _http = new();
    private const string CalendarApiUrl = "https://cdn.jsdelivr.net/gh/ruyut/TaiwanCalendar/data/{0}.json";

    /// <summary>查詢指定年份所有日曆</summary>
    public async Task<IActionResult> GetByYearAsync(HttpRequest req)
    {
        if (!int.TryParse(req.Query["year"], out var year) || year < 2000 || year > 2100)
            return new BadRequestObjectResult(ApiResponse.Fail("請提供有效的年份參數（2000-2100）。"));

        var days = await reader.GetByYearAsync(year);
        return new OkObjectResult(ApiResponse.Ok(days));
    }

    /// <summary>從政府 API 匯入指定年份的行事曆資料</summary>
    public async Task<IActionResult> ImportYearAsync(HttpRequest req)
    {
        if (!int.TryParse(req.Query["year"], out var year) || year < 2000 || year > 2100)
            return new BadRequestObjectResult(ApiResponse.Fail("請提供有效的年份參數（2000-2100）。"));

        // 從外部 API 取得資料
        var url = string.Format(CalendarApiUrl, year);
        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(url);
        }
        catch (Exception ex)
        {
            return new ObjectResult(ApiResponse.Fail($"無法連線至行事曆 API：{ex.Message}"))
                { StatusCode = 502 };
        }

        if (!response.IsSuccessStatusCode)
            return new ObjectResult(ApiResponse.Fail($"行事曆 API 回傳錯誤：{(int)response.StatusCode}"))
                { StatusCode = 502 };

        var json = await response.Content.ReadAsStringAsync();
        var items = JsonSerializer.Deserialize<List<TaiwanCalendarEntry>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (items is null || items.Count == 0)
            return new BadRequestObjectResult(ApiResponse.Fail($"找不到 {year} 年的行事曆資料。"));

        // 刪除該年度舊資料
        var existing = await db.CalendarDays.Where(c => c.Year == year).ToListAsync();
        db.CalendarDays.RemoveRange(existing);

        // 寫入新資料
        var entities = items.Select(entry =>
        {
            var date = DateTime.ParseExact(entry.Date, "yyyyMMdd",
                System.Globalization.CultureInfo.InvariantCulture);
            return new CalendarDay
            {
                Date        = date,
                IsHoliday   = entry.IsHoliday,
                Description = MapDescription(entry.Description),
                Year        = year,
            };
        }).ToList();

        db.CalendarDays.AddRange(entities);
        await db.SaveChangesAsync();

        var holidayCount = entities.Count(e => e.IsHoliday);
        return new OkObjectResult(ApiResponse.Ok(new
        {
            Year = year,
            TotalDays = entities.Count,
            Holidays = holidayCount,
            Workdays = entities.Count - holidayCount,
        }, $"成功匯入 {year} 年行事曆，共 {entities.Count} 天（假日 {holidayCount} 天）。"));
    }

    /// <summary>手動新增單筆行事曆</summary>
    public async Task<IActionResult> CreateAsync(HttpRequest req)
    {
        var body = await req.ReadFromJsonAsync<CreateCalendarDayRequest>();
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        // 檢查是否重複
        var exists = await db.CalendarDays.AnyAsync(c => c.Date == body.Date.Date);
        if (exists)
            return new BadRequestObjectResult(ApiResponse.Fail($"日期 {body.Date:yyyy-MM-dd} 已存在。"));

        var entity = new CalendarDay
        {
            Date        = body.Date.Date,
            IsHoliday   = body.IsHoliday,
            Description = body.Description,
            Year        = body.Date.Year,
        };

        db.CalendarDays.Add(entity);
        await db.SaveChangesAsync();

        return new OkObjectResult(ApiResponse.Ok(new CalendarDayDto(
            entity.Id, entity.Date, entity.IsHoliday, entity.Description, entity.Year)));
    }

    /// <summary>手動更新單筆行事曆</summary>
    public async Task<IActionResult> UpdateAsync(HttpRequest req, string id)
    {
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid ID format."));

        var entity = await db.CalendarDays.FindAsync(intId);
        if (entity is null)
            return new NotFoundObjectResult(ApiResponse.Fail("找不到該行事曆資料。"));

        var body = await req.ReadFromJsonAsync<UpdateCalendarDayRequest>();
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid request body."));

        if (body.IsHoliday.HasValue) entity.IsHoliday = body.IsHoliday.Value;
        if (body.Description is not null) entity.Description = body.Description;

        await db.SaveChangesAsync();

        return new OkObjectResult(ApiResponse.Ok(new CalendarDayDto(
            entity.Id, entity.Date, entity.IsHoliday, entity.Description, entity.Year)));
    }

    /// <summary>刪除單筆行事曆</summary>
    public async Task<IActionResult> DeleteAsync(string id)
    {
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid ID format."));

        var entity = await db.CalendarDays.FindAsync(intId);
        if (entity is null)
            return new NotFoundObjectResult(ApiResponse.Fail("找不到該行事曆資料。"));

        db.CalendarDays.Remove(entity);
        await db.SaveChangesAsync();

        return new OkObjectResult(ApiResponse.Ok<object?>(null, "已刪除。"));
    }

    // ── 加倍工資日（選舉投票日等）─────────────────────────────────────────
    // 不改任何人的日別，只在薪資上對當天有上班打卡者加發 1 日日薪（PayrollReadService 併入國定假日出勤一行）。

    /// <summary>查詢指定年份的加倍工資日</summary>
    public async Task<IActionResult> GetDoublePayDaysAsync(HttpRequest req)
    {
        if (!int.TryParse(req.Query["year"], out var year) || year < 2000 || year > 2100)
            return new BadRequestObjectResult(ApiResponse.Fail("請提供有效的年份參數（2000-2100）。"));

        var days = await reader.GetDoublePayDaysByYearAsync(year);
        return new OkObjectResult(ApiResponse.Ok(days));
    }

    /// <summary>新增加倍工資日</summary>
    public async Task<IActionResult> CreateDoublePayDayAsync(HttpRequest req)
    {
        var body = await req.ReadFromJsonAsync<CreateDoublePayDayRequest>();
        if (body is null || body.Date == default)
            return new BadRequestObjectResult(ApiResponse.Fail("請選擇日期。"));

        var name = body.Name?.Trim() ?? "";
        var nameError = ValidateDoublePayName(name);
        if (nameError is not null)
            return new BadRequestObjectResult(ApiResponse.Fail(nameError));

        RequestDateGuard.Ensure(body.Date, "日期");
        var date = body.Date.Date;

        if (await db.DoublePayDays.AnyAsync(d => d.Date == date))
            return new BadRequestObjectResult(ApiResponse.Fail($"{date:yyyy-MM-dd} 已設為加倍工資日。"));

        // 國定假日本來就有「國定假日出勤加倍工資」，同一天再設會讓兩套規則打架（國定假日蓋過個人排班）
        var calendar = await db.CalendarDays.AsNoTracking().FirstOrDefaultAsync(c => c.Date == date);
        if (calendar is not null && PublicHolidayRule.IsPublicHoliday(calendar.IsHoliday, calendar.Description))
            return new BadRequestObjectResult(ApiResponse.Fail(
                $"{date:yyyy-MM-dd} 已是國定假日（{calendar.Description}），出勤本來就會加倍計薪，不需再設加倍工資日。"));

        // 未帶 electionType ＝ null（不檢查年齡，舊版前端相容）；有帶則須合法
        var electionType = string.IsNullOrWhiteSpace(body.ElectionType) ? null : body.ElectionType.Trim();
        if (electionType is not null && !VotingEligibility.IsValidType(electionType))
            return new BadRequestObjectResult(ApiResponse.Fail("投票類型不正確，請選擇「選舉」或「公民投票」。"));

        // 未帶 appliesToAll ＝ 全體（舊版前端相容）
        var appliesToAll = body.AppliesToAll ?? true;
        var (userIds, scopeError) = await NormalizeDoublePayUsersAsync(appliesToAll, body.UserIds, date, electionType);
        if (scopeError is not null)
            return new BadRequestObjectResult(ApiResponse.Fail(scopeError));

        var sub = req.HttpContext.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var entity = new DoublePayDay
        {
            Date         = date,
            Name         = name,
            AppliesToAll = appliesToAll,
            ElectionType = electionType,
            CreatedAt    = Clock.Now,
            CreatedById  = Guid.TryParse(sub, out var uid) ? uid : null,
            Users        = userIds.Select(id => new DoublePayDayUser { UserId = id }).ToList(),
        };
        db.DoublePayDays.Add(entity);
        await db.SaveChangesAsync();

        return new OkObjectResult(ApiResponse.Ok(await LoadDoublePayDayDtoAsync(entity.Id), "已新增加倍工資日。"));
    }

    /// <summary>
    /// 修改加倍工資日的名稱與適用對象（名單整批替換；日期不可改，要改請刪除重建）。
    /// 薪資即時重算、無月結快照，改了過去日期的適用對象，該月加倍工資會跟著變。
    /// </summary>
    public async Task<IActionResult> UpdateDoublePayDayAsync(string id, HttpRequest req)
    {
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid ID format."));

        var body = await req.ReadFromJsonAsync<UpdateDoublePayDayRequest>();
        if (body is null)
            return new BadRequestObjectResult(ApiResponse.Fail("請提供修改內容。"));

        var entity = await db.DoublePayDays.Include(d => d.Users).FirstOrDefaultAsync(d => d.Id == intId);
        if (entity is null)
            return new NotFoundObjectResult(ApiResponse.Fail("找不到該加倍工資日。"));

        var name = body.Name?.Trim() ?? "";
        var nameError = ValidateDoublePayName(name);
        if (nameError is not null)
            return new BadRequestObjectResult(ApiResponse.Fail(nameError));

        // 修改時投票類型必填 —— 舊資料（null）編輯時須補選，否則無從判斷年齡門檻
        var electionType = body.ElectionType?.Trim();
        if (!VotingEligibility.IsValidType(electionType))
            return new BadRequestObjectResult(ApiResponse.Fail("請選擇投票類型（選舉或公民投票）。"));

        var (userIds, scopeError) = await NormalizeDoublePayUsersAsync(body.AppliesToAll, body.UserIds, entity.Date, electionType);
        if (scopeError is not null)
            return new BadRequestObjectResult(ApiResponse.Fail(scopeError));

        entity.Name         = name;
        entity.AppliesToAll = body.AppliesToAll;
        entity.ElectionType = electionType;

        // 名單整批替換：保留仍在名單內的列，移除不在的、補上新的
        var keep = userIds.ToHashSet();
        db.DoublePayDayUsers.RemoveRange(entity.Users.Where(u => !keep.Contains(u.UserId)));
        var existing = entity.Users.Select(u => u.UserId).ToHashSet();
        foreach (var uid in userIds.Where(u => !existing.Contains(u)))
            entity.Users.Add(new DoublePayDayUser { UserId = uid });

        await db.SaveChangesAsync();

        var message = entity.Date < Clock.Today
            ? "已儲存。該日已過，次月薪資的加倍工資會跟著重算，若已發薪請另行處理。"
            : "已儲存。";
        return new OkObjectResult(ApiResponse.Ok(await LoadDoublePayDayDtoAsync(entity.Id), message));
    }

    private static string? ValidateDoublePayName(string name) =>
        name.Length == 0 ? "請填寫名稱。"
        : name.Length > 50 ? "名稱最多 50 字。"
        : null;

    /// <summary>
    /// 適用對象正規化：全體時名單一律清空（忽略傳入值）；指定時去重、至少 1 人、須為存在的非 Superadmin 使用者，
    /// 且須具投票權（<see cref="VotingEligibility"/>：無投票權 / 未達年齡者擋下並點名 —— 薪資本來就不會算他們，
    /// 留在名單上只會讓 HR 誤以為有加發）。刻意不限在職 —— 事後補設過去的選舉日時，當天有出勤的人可能已離職，仍應補發。
    /// </summary>
    private async Task<(List<Guid> UserIds, string? Error)> NormalizeDoublePayUsersAsync(
        bool appliesToAll, List<Guid>? userIds, DateTime voteDate, string? electionType)
    {
        if (appliesToAll) return ([], null);

        var ids = (userIds ?? []).Where(g => g != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            return ([], "選擇「指定員工」時，請至少勾選一位員工。");

        var users = await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id) && !u.IsSuperAdmin)
            .Select(u => new { u.Name, u.Birthday, u.HasNoVotingRight })
            .ToListAsync();
        if (users.Count != ids.Count)
            return ([], "名單中有不存在的員工，請重新整理後再試。");

        var ineligible = users
            .Select(u => (u.Name, Reason: VotingEligibility.IneligibleReason(u.HasNoVotingRight, u.Birthday, voteDate, electionType)))
            .Where(x => x.Reason is not null)
            .Select(x => $"{x.Name}（{x.Reason}）")
            .ToList();
        if (ineligible.Count > 0)
            return ([], $"下列員工不具投票權，請自名單移除：{string.Join("、", ineligible)}。");

        return (ids, null);
    }

    /// <summary>
    /// 挑選畫面用：指定投票日 + 類型下不具投票權的員工與原因（GET /calendar-days/double-pay/ineligible?date=&amp;electionType=）。
    /// 只回原因（「無投票權」/「未滿 N 歲」），不回生日。
    /// </summary>
    public async Task<IActionResult> GetDoublePayIneligibleAsync(HttpRequest req)
    {
        if (!DateTime.TryParse(req.Query["date"], out var date))
            return new BadRequestObjectResult(ApiResponse.Fail("請提供有效的日期。"));
        string? electionType = req.Query["electionType"].ToString();
        if (!VotingEligibility.IsValidType(electionType)) electionType = null;

        var users = await db.Users.AsNoTracking()
            .Where(u => !u.IsSuperAdmin)
            .Select(u => new { u.Id, u.Birthday, u.HasNoVotingRight })
            .ToListAsync();

        var result = users
            .Select(u => new DoublePayIneligibleUserDto(u.Id,
                VotingEligibility.IneligibleReason(u.HasNoVotingRight, u.Birthday, date.Date, electionType) ?? ""))
            .Where(x => x.Reason.Length > 0)
            .ToList();
        return new OkObjectResult(ApiResponse.Ok(result));
    }

    private async Task<DoublePayDayDto> LoadDoublePayDayDtoAsync(int id)
    {
        var d = await db.DoublePayDays.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.Date, x.Name, x.AppliesToAll, x.ElectionType,
                Users = x.Users.Select(u => new { u.UserId, u.User!.Name }).OrderBy(u => u.Name).ToList(),
            })
            .FirstAsync();
        return new DoublePayDayDto(d.Id, d.Date, d.Name, d.AppliesToAll,
            d.Users.Select(u => new DoublePayDayUserDto(u.UserId, u.Name)).ToList(), d.ElectionType);
    }

    /// <summary>刪除加倍工資日（薪資即時重算、無月結快照，刪除後該月加倍工資即消失）</summary>
    public async Task<IActionResult> DeleteDoublePayDayAsync(string id)
    {
        if (!int.TryParse(id, out var intId))
            return new BadRequestObjectResult(ApiResponse.Fail("Invalid ID format."));

        var entity = await db.DoublePayDays.FindAsync(intId);
        if (entity is null)
            return new NotFoundObjectResult(ApiResponse.Fail("找不到該加倍工資日。"));

        db.DoublePayDays.Remove(entity);
        await db.SaveChangesAsync();

        var message = entity.Date < Clock.Today
            ? "已刪除。該日已過，次月薪資的加倍工資會跟著移除，若已發薪請另行處理。"
            : "已刪除。";
        return new OkObjectResult(ApiResponse.Ok<object?>(null, message));
    }

    /// <summary>
    /// 外部行事曆的假日名稱 → 本公司用語。目前只有一條：「補假」→「彈性休假日」。
    ///
    /// ⚠ **改名必須落在這裡**，不能只改 DB 或畫面：ImportYearAsync 是「整年 RemoveRange 後重建」，
    /// 只要有人再按一次「匯入 {年} 年」，手改過的名稱就會整批被沖回「補假」。
    /// 既有年度的資料另以一次性腳本 Data/Scripts/15 回填。
    /// </summary>
    private static string MapDescription(string? source) =>
        source == CalendarDescriptions.SourceMakeupHoliday
            ? CalendarDescriptions.FlexibleHoliday
            : source ?? "";

    /// <summary>政府 API 回傳的行事曆項目</summary>
    private record TaiwanCalendarEntry(string Date, string Week, bool IsHoliday, string? Description);
}
