namespace Jabez.Api.Models.Entities;

/// <summary>
/// 加倍工資日的「指定適用員工」（<see cref="DoublePayDay.AppliesToAll"/> = false 時才有意義）。
/// 地區性選舉 / 補選只有設籍於該選區者有投票權，由 HR 逐一勾選。
/// </summary>
public class DoublePayDayUser
{
    public int  Id             { get; set; }
    public int  DoublePayDayId { get; set; }
    public Guid UserId         { get; set; }

    // Navigation
    public DoublePayDay? DoublePayDay { get; set; }
    public User?         User         { get; set; }
}
