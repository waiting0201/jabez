namespace Jabez.Api.Common;

/// <summary>
/// 發票「買方統編」正規化的**單一真相**（2026-12）。
///
/// 【規則（2026-12-08 改為警示不擋件）】明細發票號碼抽得出標準統一發票號碼（<c>[A-Z]{2}\d{8}</c>，判定同 <see cref="InvoiceNoHelper"/>）時，
/// 買方統編應為公司 6 組統編之一（<see cref="CompanyTaxIds"/>）；空白或不在白名單者**前端即時反紅警示、財務於詳情 / 簽核頁看得到紅字，但不擋儲存 / 送出**。
/// 起因：水電 / 電信帳單有統一發票號碼，房東或個人名義申辦時不會有公司統編，擋件會讓這類明細送不出去。
/// 原「無統編＋原因」例外同時移除：新寫入一律存 null，DB 欄位保留供舊單唯讀顯示。
///
/// 本類別只做正規化（全形轉半形、只留數字、最多 8 碼），不丟例外。
/// 發票號碼空白、或為「收據」「領據」等手打文字（抽不出發票號碼）、交通票根 → 只保留公司統編。
///
/// 【範圍】請款 / 預支沖銷 / 出差請款 / 出差沖銷四張明細表的 Create / Update 共用。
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

    /// <summary>檢查通過後要寫入 DB 的值。</summary>
    public sealed record Resolved(string? BuyerTaxId, string? NoBuyerTaxIdReason);

    /// <summary>
    /// 逐列正規化（順序與輸入相同），不丟例外。<paramref name="noTaxIdReason"/> 已停用（2026-12-08 移除「無統編」），保留參數免改四個呼叫點。
    /// </summary>
    public static List<Resolved> EnsureEach<T>(
        IReadOnlyList<T> items,
        Func<T, string?> invoiceNo,
        Func<T, string?> buyerTaxId,
        Func<T, string?> noTaxIdReason)
    {
        var result = new List<Resolved>(items.Count);
        for (var i = 0; i < items.Count; i++)
            result.Add(Resolve(invoiceNo(items[i]), buyerTaxId(items[i])));
        return result;
    }

    private static Resolved Resolve(string? invoiceNo, string? rawTaxId)
    {
        var taxId = NormalizeTaxId(rawTaxId);

        if (InvoiceNoHelper.ExtractUniformInvoiceNo(invoiceNo) is null)
        {
            // 非統一發票（收據 / 票根 / 空白）：有填且為公司統編才保留
            return new Resolved(taxId is not null && CompanyTaxIds.ContainsKey(taxId) ? taxId : null, null);
        }

        // 統一發票：照填寫的值存（空白 / 非公司統編僅由前端警示，不擋件）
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
        if (digits.Length == 0) return null;
        return digits.Length > 8 ? digits[..8] : digits;
    }
}
