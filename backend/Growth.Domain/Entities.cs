namespace Growth.Domain;

public sealed class SpendObservation
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Platform { get; set; } = "";
    public string AccountId { get; set; } = "";
    public string? CampaignId { get; set; }
    public string CostType { get; set; } = "ADS";
    public string Grain { get; set; } = "CAMPAIGN";
    public string? ParentSourceRowId { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public long AmountMinor { get; set; }
    public string Currency { get; set; } = "VND";
    public string SourceRowId { get; set; } = "";
    public string PayloadHash { get; set; } = "";
    public int Revision { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public DateTimeOffset RecordedAt { get; set; }
}

public sealed class OrderOutcome
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string LineId { get; set; } = "";
    public int Revision { get; set; } = 1;
    public string State { get; set; } = "UNKNOWN";
    public long NetMinor { get; set; }
    public string Currency { get; set; } = "VND";
    public DateTimeOffset OccurredAt { get; set; }
    public bool IsCurrent { get; set; } = true;
    public string SourceRef { get; set; } = "";
    public string PayloadHash { get; set; } = "";
}

public sealed class ConversionEvent
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Platform { get; set; } = "";
    public string MeasurementSource { get; set; } = "";
    public string EventId { get; set; } = "";
    public string? CampaignId { get; set; }
    public long? ValueMinor { get; set; }
    public string Currency { get; set; } = "VND";
    public DateTimeOffset OccurredAt { get; set; }
    public string? ClickId { get; set; }
    public string? OrderId { get; set; }
    public DateTimeOffset? OrderOccurredAt { get; set; }
    public string? SourceReference { get; set; }
}

public sealed class CampaignMapping
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Platform { get; set; } = "";
    public string AccountId { get; set; } = "";
    public string ExternalId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Version { get; set; } = 1;
}

public sealed class AttributionAssignment
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string CampaignId { get; set; } = "";
    public string SignalType { get; set; } = "";
    public string EvidenceRef { get; set; } = "";
    public string Model { get; set; } = "LAST_NON_DIRECT";
    public int PolicyVersion { get; set; } = 1;
    public int WeightBasisPoints { get; set; } = 10000;
    public int WindowDays { get; set; } = 30;
    public DateTimeOffset ComputedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class ImportBatch
{
    public int Id { get; set; }
    public string BatchId { get; set; } = "";
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Source { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Checksum { get; set; } = "";
    public string RawCsv { get; set; } = "";
    public string Status { get; set; } = "PREVIEW";
    public int RowsTotal { get; set; }
    public int Accepted { get; set; }
    public int Duplicate { get; set; }
    public int Rejected { get; set; }
    public string RowResultsJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CommittedAt { get; set; }
}

public sealed class IncomeObservation
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string SourceRowId { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string TransactionType { get; set; } = "";
    public long AmountMinor { get; set; }
    public string Currency { get; set; } = "VND";
    public int Revision { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public string PayloadHash { get; set; } = "";
}

public sealed class ExceptionCase
{
    public int Id { get; set; }
    public string CaseId { get; set; } = "";
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Reason { get; set; } = "";
    public string OwnerUserId { get; set; } = "";
    public string Status { get; set; } = "NEW";
    public DateOnly? DueAt { get; set; }
    public string EvidenceJson { get; set; } = "[]";
    public string HistoryJson { get; set; } = "[]";
    public string? VerifiedOutcome { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SourceAuthority
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Source { get; set; } = "";
    public string Authority { get; set; } = "LOCAL_IMPORT";
    public string Status { get; set; } = "ACTIVE";
    public string? LastCheckpoint { get; set; }
    public int MappingVersion { get; set; } = 1;
    public bool IsWriter { get; set; } = true;
    public int Version { get; set; } = 1;
    public string CutoverPhase { get; set; } = "IDLE";
    public string? PendingAuthority { get; set; }
    public string? CutoverRequestedBy { get; set; }
    public string? CutoverApprovedBy { get; set; }
}

public sealed class AuditRecord
{
    public long Id { get; set; }
    public string ActorId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Resource { get; set; } = "";
    public string ResourceId { get; set; } = "";
    public string Scope { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string DetailsJson { get; set; } = "{}";
}

public sealed class InboundMessage
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Source { get; set; } = "";
    public string MessageId { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string ContractId { get; set; } = "";
    public int SchemaVersion { get; set; }
    public string PayloadHash { get; set; } = "";
    public string Status { get; set; } = "APPLIED";
    public string ResponseJson { get; set; } = "{}";
    public DateTimeOffset RecordedAt { get; set; }
}

public sealed class RefundOutcome
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string RefundId { get; set; } = "";
    public string SourceRefundId { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string OrderLineId { get; set; } = "";
    public long AmountMinor { get; set; }
    public string Currency { get; set; } = "";
    public string Status { get; set; } = "";
    public long Revision { get; set; }
    public bool IsCurrent { get; set; } = true;
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class SettlementAllocation
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string SettlementId { get; set; } = "";
    public int SettlementVersion { get; set; }
    public string OrderLineId { get; set; } = "";
    public long FeeMinor { get; set; }
    public long NetMinor { get; set; }
    public long? CogsMinor { get; set; }
    public string Currency { get; set; } = "";
    public bool IsCurrent { get; set; } = true;
}

public sealed class SettlementSnapshot
{
    public int Id { get; set; }
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string SettlementId { get; set; } = "";
    public int SettlementVersion { get; set; }
    public string Status { get; set; } = "PENDING_BANK";
    public string BankTxnIdsJson { get; set; } = "[]";
    public long VarianceMinor { get; set; }
    public bool IsCurrent { get; set; } = true;
}

public sealed class IdempotencyRecord
{
    public int Id { get; set; }
    public string ScopeKey { get; set; } = "";
    public string Key { get; set; } = "";
    public string PayloadHash { get; set; } = "";
    public string ResultJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class OfferScenario
{
    public int Id { get; set; }
    public string ScenarioId { get; set; } = "";
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Name { get; set; } = "";
    public long? RevenueMinor { get; set; }
    public long? AdsMinor { get; set; }
    public long? BookingMinor { get; set; }
    public long? VoucherMinor { get; set; }
    public long? CommissionMinor { get; set; }
    public long? CogsMinor { get; set; }
    public long? ShippingMinor { get; set; }
    public long? FeesMinor { get; set; }
    public long? ContributionMinor { get; set; }
    public string Currency { get; set; } = "VND";
    public string Status { get; set; } = "DRAFT";
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class OptimizationProposal
{
    public int Id { get; set; }
    public string ProposalId { get; set; } = "";
    public string LegalEntityId { get; set; } = "";
    public string ShopId { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Reason { get; set; } = "";
    public string EvidenceJson { get; set; } = "[]";
    public string RuleVersion { get; set; } = "growth-proposal-v1";
    public string Status { get; set; } = "PROPOSED";
    public string SampleStatus { get; set; } = "INSUFFICIENT";
    public string CreatedByUserId { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? RejectionReason { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class GrowthPolicy
{
    public required string LegalEntityId { get; set; }
    public required string ShopId { get; set; }
    public required string Channel { get; set; }
    public long? MinimumSpendMinor { get; set; }
    public int? MinimumSampleSize { get; set; }
    public int? AttributionWindowDays { get; set; }
    public string AttributionModel { get; set; } = "LAST_NON_DIRECT";
    public int Version { get; set; }
    public required string UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
