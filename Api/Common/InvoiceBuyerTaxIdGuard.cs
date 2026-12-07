namespace Jabez.Api.Common;

/// <summary>
/// 發票「買方統編」必填與白名單檢查的**單一真相**（2026-12）。
///
/// 【規則】明細的發票號碼抽得出標準統一發票號碼（<c>[A-Z]{2}\d{8}</c>，判定同 <see cref="InvoiceNoHelper"/>）時：
///   · 買方統編必填，且必須是公司 6 組統編之一（<see cref="CompanyTaxIds"/>）；
///   · 例外：發票確實未打統編（員工消費時未報統編、無從補開）→ 勾「無統編」並填原因（<see cref="NoTaxIdReasonMaxLength"/> 字內），
///     財務於簽核頁看得到原因。
///   發票號碼空白、或為「收據」「領據」等手打文字（抽不出發票號碼）、交通票根 → 不檢查。
///
/// 【範圍】請款 / 預支沖銷 / 出差請款 / 出差沖銷四張明細表的 Create / Update 共用（與 <see cref="InvoiceUniquenessChecker"/> 同一組入口）。
/// 舊單不追溯：已送出的歷史單不重驗；舊草稿 / 退回單重新編輯儲存時才會被要求補填。
///
/// 只比對統編、不比對抬頭：抬頭交給前端 OCR 提醒（形近字 / 缺字誤判太多，不適合擋件）。
/// ⚠ 白名單與前端 <c>Admin/src/app/shared/utils/invoice-buyer-validator.ts</c> 的 <c>VALID_INVOICE_BUYERS</c> 必須同步。
/// </summary>
public static class InvoiceBuyerTaxIdGuard
{
    /// <summary>公司合法的買方統編（抬頭僅供錯誤訊息顯示）。</summary>
    public static readonly IReadOnlyDictionary<string, string> CompanyTaxIds = new Dictionary<string, string>
    {
        ["28830371"] = "雅比斯國際創意策略股份有限公司",
        ["92663912"] = "雅比斯國際創意策略股份有限公司壯圍營業所",
        ["42837895"] = "疆界地域美學有限公司",
        ["60277862"] = "疆界地域美學有限公司豐濱營業所",
        ["61629470"] = "疆界地域美學有限公司成功營業所",
        ["54968007"] = "樂樂院子創新有限公司",
    };

    /// <summary>「無統編」原因長度上限（與 DB 欄位長度一致）。</summary>
    public const int NoTaxIdReasonMaxLength = 200;

    /// <summary>檢查通過後要寫入 DB 的值。</summary>
    public sealed record Resolved(string? BuyerTaxId, string? NoBuyerTaxIdReason);

    /// <summary>
    /// 逐列檢查並回傳正規化後的值（順序與輸入相同）；不合規丟 400（訊息點名第幾列與發票號碼）。
    /// </summary>
    public static List<Resolved> EnsureEach<T>(
        IReadOnlyList<T> items,
        Func<T, string?> invoiceNo,
        Func<T, string?> buyerTaxId,
        Func<T, string?> noTaxIdReason)
    {
        var result = new List<Resolved>(items.Count);
        for (var i = 0; i < items.Count; i++)
            result.Add(Resolve(i + 1, invoiceNo(items[i]), buyerTaxId(items[i]), noTaxIdReason(items[i])));
        return result;
    }

    private static Resolved Resolve(int rowNo, string? invoiceNo, string? rawTaxId, string? rawReason)
    {
        var taxId  = NormalizeTaxId(rawTaxId);
        var reason = string.IsNullOrWhiteSpace(rawReason) ? null : rawReason.Trim();

        var invoiceKey = InvoiceNoHelper.ExtractUniformInvoiceNo(invoiceNo);
        if (invoiceKey is null)
        {
            // 非統一發票（收據 / 票根 / 空白）：不要求；有填且為公司統編才保留，原因一律不存
            return new Resolved(taxId is not null && CompanyTaxIds.ContainsKey(taxId) ? taxId : null, null);
        }

        var label = $"第 {rowNo} 列（發票 {invoiceKey}）";

        if (reason is not null)
        {
            if (reason.Length > NoTaxIdReasonMaxLength)
                throw AppException.BadRequest($"{label}：「無統編」原因請在 {NoTaxIdReasonMaxLength} 字以內。");
            return new Resolved(null, reason);
        }

        if (taxId is null)
            throw AppException.BadRequest(
                $"{label}：請填寫買方統編；若發票未打統編，請勾選「無統編」並填寫原因。");

        if (!CompanyTaxIds.ContainsKey(taxId))
            throw AppException.BadRequest(
                $"{label}：買方統編「{taxId}」不是公司統編，請確認發票抬頭（公司統編：{string.Join("、", CompanyTaxIds.Keys)}）。");

        return new Resolved(taxId, null);
    }

    /// <summary>全形數字轉半形、只留數字；空字串回 null。</summary>
    private static string? NormalizeTaxId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var digits = new string(value
            .Select(c => c is >= '０' and <= '９' ? (char)(c - '０' + '0') : c)
            .Where(char.IsAsciiDigit)
            .ToArray());
        return digits.Length == 0 ? null : digits;
    }
}
