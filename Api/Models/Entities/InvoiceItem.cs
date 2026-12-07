namespace Jabez.Api.Models.Entities;

public class InvoiceItem
{
    public int     Id               { get; set; }
    public int     PaymentRequestId { get; set; }
    public string  FileName         { get; set; } = string.Empty;
    public string  InvoiceNo        { get; set; } = string.Empty;
    public decimal Amount           { get; set; }
    public string? ItemName         { get; set; }
    public string? Note             { get; set; }
    public string? FileUrl          { get; set; }
    public DateTime? InvoiceDate    { get; set; }

    // 買方統編（2026-12）：統一發票必填且須為公司統編；發票未打統編者改填 NoBuyerTaxIdReason（兩者擇一）。
    // 規則單一真相 Common/InvoiceBuyerTaxIdGuard；舊資料兩欄皆 null（不追溯）
    public string?   BuyerTaxId         { get; set; }
    public string?   NoBuyerTaxIdReason { get; set; }

    // Navigation
    public PaymentRequest PaymentRequest { get; set; } = null!;
}
