namespace Jabez.Api.Models.Dtos;

public record CalendarDayDto(
    int Id,
    DateTime Date,
    bool IsHoliday,
    string Description,
    int Year);

public record CreateCalendarDayRequest(
    DateTime Date,
    bool IsHoliday,
    string Description = "");

public record UpdateCalendarDayRequest(
    bool? IsHoliday,
    string? Description);

/// <summary>加倍工資日（選舉投票日等），見 <see cref="Jabez.Api.Models.Entities.DoublePayDay"/>。</summary>
/// <param name="AppliesToAll">true＝全體員工；false＝僅 <paramref name="Users"/> 名單（地區性選舉 / 補選）。</param>
public record DoublePayDayDto(
    int Id,
    DateTime Date,
    string Name,
    bool AppliesToAll,
    IReadOnlyList<DoublePayDayUserDto> Users,
    string? ElectionType = null);

public record DoublePayDayUserDto(
    Guid UserId,
    string Name);

/// <param name="AppliesToAll">未帶＝true（全體），與舊版前端相容。</param>
/// <param name="UserIds">AppliesToAll = false 時必填至少 1 人；true 時忽略。</param>
/// <param name="ElectionType">election / referendum（見 VotingEligibility）；未帶＝null（不檢查年齡，舊版前端相容）。</param>
public record CreateDoublePayDayRequest(
    DateTime Date,
    string Name,
    bool? AppliesToAll = null,
    List<Guid>? UserIds = null,
    string? ElectionType = null);

/// <summary>挑選畫面用：該投票日不具投票權的員工與原因（無投票權 / 未滿 N 歲）。</summary>
public record DoublePayIneligibleUserDto(
    Guid UserId,
    string Reason);

/// <summary>修改名稱與適用對象（日期不可改，要改請刪除重建）；名單整批替換。</summary>
/// <param name="ElectionType">election / referendum，修改時必填（舊資料編輯時須補選）。</param>
public record UpdateDoublePayDayRequest(
    string Name,
    bool AppliesToAll,
    List<Guid>? UserIds = null,
    string? ElectionType = null);
