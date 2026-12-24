namespace Jabez.Api.Models.Entities;

/// <summary>
/// 加倍工資日（例：選舉投票日，2026-11 新增）。
///
/// 與國定假日的差別：**不改變任何人的日別** —— 當天照個人排班走（上班日照常打卡、休假日需加班單、
/// 例假日全鎖），只在薪資上對「當天有上班打卡」者加發 1 日日薪，併入「國定假日出勤加倍工資」一行。
/// 休假日加班者的加班單**不計入**（照一般休假日計酬）。
///
/// ⚠ 刻意獨立於 <see cref="CalendarDay"/>：行事曆有名稱就會被 <c>PublicHolidayRule</c> 判成國定假日、
/// 蓋過個人排班；且 <c>ImportYearAsync</c> 是整年 RemoveRange 重建，寫在行事曆上會被匯入洗掉。
///
/// **適用對象（2026-12）**：<see cref="AppliesToAll"/> = true 為全體員工（全國性選舉）；false 只限
/// <see cref="Users"/> 名單（地區性選舉 / 補選：僅設籍於該選區、有投票權者）。刻意用明確旗標、
/// 不以「名單為空＝全體」表達 —— 名單被誤清空時會靜默變成全公司加發。
/// </summary>
public class DoublePayDay
{
    public int Id { get; set; }
    public DateTime Date { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    /// <summary>建立者（不建 FK，免除刪使用者時的清洗）。</summary>
    public Guid? CreatedById { get; set; }
    /// <summary>true＝全體員工；false＝僅 <see cref="Users"/> 名單內的人。既有資料回填 true。</summary>
    public bool AppliesToAll { get; set; } = true;
    /// <summary>
    /// 投票類型（2026-12）：<c>election</c> 選舉（年滿 20 歲）/ <c>referendum</c> 公民投票（年滿 18 歲，選舉與公投同日亦選此項）。
    /// null ＝ 2026-12 前建立的舊資料，不檢查年齡。判定見 <see cref="Jabez.Api.Common.VotingEligibility"/>。
    /// </summary>
    public string? ElectionType { get; set; }

    public ICollection<DoublePayDayUser> Users { get; set; } = new List<DoublePayDayUser>();
}
