namespace Jabez.Api.Common;

/// <summary>
/// 加倍工資日（選舉 / 公投投票日）的**投票資格**單一真相（純函式，2026-12）。
///
/// 投票日只有具投票權者出勤才須加倍工資，系統依下列三項判定「不具投票權」：
/// <list type="number">
///   <item><c>User.HasNoVotingRight</c>（外籍等，HR 勾選）—— 任何加倍工資日一律不加發。</item>
///   <item>年齡：選舉年滿 20 歲（公職人員選舉罷免法 / 總統副總統選舉罷免法）、公民投票年滿 18 歲（公民投票法）。
///         年齡**算至投票日前一日**（選罷法 §4），即「投票日前一日已滿 N 歲」⇔ <c>Birthday &lt; 投票日 − N 年</c>。
///         選舉與公投同日時選 <see cref="Referendum"/>（18–19 歲當天可投公投，仍具投票權）。</item>
///   <item>地區性選舉的戶籍 —— 系統無法判定，由 HR 以「指定員工」名單表達（見 DoublePayDay.AppliesToAll）。</item>
/// </list>
///
/// ⚠ 薪資 SQL（<c>PayrollReadService.publicHolidayWorkSql</c>）以參數帶入本類別的年齡常數，條件寫法須與 <see cref="MeetsAge"/> 一致。
/// <c>ElectionType</c> 為 null（2026-12 前建立的舊資料）＝不檢查年齡，歷史薪資不變；生日未填＝視為符合（不因缺資料少發）。
/// </summary>
public static class VotingEligibility
{
    public const string Election   = "election";
    public const string Referendum = "referendum";

    public const int ElectionMinAge   = 20;
    public const int ReferendumMinAge = 18;

    public static bool IsValidType(string? type) => type is Election or Referendum;

    /// <summary>該類型的最低年齡；null（舊資料 / 未設定）＝不檢查年齡。</summary>
    public static int? MinAgeFor(string? type) => type switch
    {
        Election   => ElectionMinAge,
        Referendum => ReferendumMinAge,
        _          => null,
    };

    /// <summary>投票日前一日是否已達最低年齡。生日未填或不檢查年齡時回 true。</summary>
    public static bool MeetsAge(DateTime? birthday, DateTime voteDate, string? type)
    {
        var minAge = MinAgeFor(type);
        if (minAge is null || birthday is null) return true;
        return birthday.Value.Date < voteDate.Date.AddYears(-minAge.Value);
    }

    /// <summary>不具投票權的原因（供挑選畫面標示）；具投票權回 null。</summary>
    public static string? IneligibleReason(bool hasNoVotingRight, DateTime? birthday, DateTime voteDate, string? type)
    {
        if (hasNoVotingRight) return "無投票權";
        if (!MeetsAge(birthday, voteDate, type)) return $"未滿 {MinAgeFor(type)} 歲";
        return null;
    }
}
