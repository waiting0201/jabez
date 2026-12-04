namespace Jabez.Api.Models.Entities;

/// <summary>
/// 申請單作廢紀錄（2026-12）：一張單作廢一次留一列，只增不改。申請單本身的 ApprovalStatus 同時改為 <c>voided</c>。
///
/// 為何另開一張表而不在 10 張申請父表各加三欄：作廢只是少數例外，多型一張表（同 <see cref="ApprovalReturnLog"/>）
/// 一個 migration 就涵蓋全部類型，日後新增申請類型也不必再改 schema。
///
/// 關聯：多型（ApplicationType + ApplicationId）無 FK。作廢的單無法刪除（各 Handler 的刪除只開放 draft / returned），
/// 故不需加進刪單清洗。<see cref="VoidedById"/> 刻意**不設 FK**、另存姓名快照（同 ApprovalReturnLog），
/// 作廢人離職或被刪後紀錄仍看得懂，也不必加進 UserHandler 的硬刪除清洗清單。
/// </summary>
public class ApprovalVoidLog
{
    public long      Id              { get; set; }
    public string    ApplicationType { get; set; } = string.Empty;
    public int       ApplicationId   { get; set; }
    /// <summary>作廢前的狀態（pending / returned / approved），供查詢時說明「核准後作廢」或「逾時未簽作廢」</summary>
    public string    PreviousStatus  { get; set; } = string.Empty;
    public Guid?     VoidedById      { get; set; }
    public string    VoidedByName    { get; set; } = string.Empty;
    public DateTime  VoidedAt        { get; set; }
    public string    Reason          { get; set; } = string.Empty;
}
