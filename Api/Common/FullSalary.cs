namespace Jabez.Api.Common;

/// <summary>
/// 「全薪」單一真相（2026-12，純函式）：底薪 + 伙食費 + 加班費(免稅)（<c>User.BaseSalary + MealAllowance + OvertimePay</c>）。
///
/// 用途：
/// <list type="bullet">
///   <item>勞保 / 健保級距 lookup 與勞退自提提繳級距（<c>PayrollReadService</c>）</item>
///   <item>加班費 / 補休未休完津貼 / 補休總表金額的時薪 ＝ <see cref="OvertimePayCalculator.HourlyRate"/>(全薪)</item>
/// </list>
/// ⚠ **日薪（底薪 ÷ 30）不用全薪**：請假 / 颱風假扣薪、假日津貼、國定假日加發一日薪仍以底薪計（2026-12 業務決議）。
/// 不入庫（純衍生值）；前端 user-form 的「全薪」顯示用同一公式，兩處須同步。
/// </summary>
public static class FullSalary
{
    public static decimal Of(decimal? baseSalary, decimal? mealAllowance, decimal? overtimePay)
        => (baseSalary ?? 0m) + (mealAllowance ?? 0m) + (overtimePay ?? 0m);
}
