namespace Jabez.Api.Models.Entities;

public class TravelWriteOffItem
{
    public int      Id                     { get; set; }
    public int      TravelWriteOffRecordId { get; set; }
    public string   Category               { get; set; } = string.Empty;
    public int      SeqNo                  { get; set; }
    public string   ItemName               { get; set; } = string.Empty;
    public decimal  UnitPrice              { get; set; }
    public string   Quantity               { get; set; } = string.Empty;
    public decimal  TotalPrice             { get; set; }
    public string?  Note                   { get; set; }
    public string?  InvoiceNo              { get; set; }
    public string?  FileName               { get; set; }
    public string?  FileUrl                { get; set; }
    public DateTime? InvoiceDate           { get; set; }

    // 買方統編（2026-12）：統一發票必填且須為公司統編；發票未打統編者改填 NoBuyerTaxIdReason（兩者擇一）。
    // 規則單一真相 Common/InvoiceBuyerTaxIdGuard；舊資料兩欄皆 null（不追溯）
    public string?   BuyerTaxId         { get; set; }
    public string?   NoBuyerTaxIdReason { get; set; }
    public int      SortOrder              { get; set; }

    // Navigation
    public TravelWriteOffRecord TravelWriteOffRecord { get; set; } = null!;
}
