using Growth.Domain;
using Microsoft.EntityFrameworkCore;

namespace Growth.Infrastructure.Persistence;

public sealed class GrowthDbContext(DbContextOptions<GrowthDbContext> options) : DbContext(options)
{
    public DbSet<AdvertisingGovernance> AdvertisingGovernance => Set<AdvertisingGovernance>();
    public DbSet<GrowthPolicy> GrowthPolicies => Set<GrowthPolicy>();
    public DbSet<SpendObservation> SpendObservations => Set<SpendObservation>();
    public DbSet<OrderOutcome> OrderOutcomes => Set<OrderOutcome>();
    public DbSet<ConversionEvent> ConversionEvents => Set<ConversionEvent>();
    public DbSet<CampaignMapping> CampaignMappings => Set<CampaignMapping>();
    public DbSet<AttributionAssignment> AttributionAssignments => Set<AttributionAssignment>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<IncomeObservation> IncomeObservations => Set<IncomeObservation>();
    public DbSet<ExceptionCase> ExceptionCases => Set<ExceptionCase>();
    public DbSet<SourceAuthority> SourceAuthorities => Set<SourceAuthority>();
    public DbSet<AuditRecord> AuditRecords => Set<AuditRecord>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<InboundMessage> InboundMessages => Set<InboundMessage>();
    public DbSet<RefundOutcome> RefundOutcomes => Set<RefundOutcome>();
    public DbSet<SettlementAllocation> SettlementAllocations => Set<SettlementAllocation>();
    public DbSet<SettlementSnapshot> SettlementSnapshots => Set<SettlementSnapshot>();
    public DbSet<OfferScenario> OfferScenarios => Set<OfferScenario>();
    public DbSet<OptimizationProposal> OptimizationProposals => Set<OptimizationProposal>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<AdvertisingGovernance>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Kind, x.Reference, x.Version }).IsUnique();
        model.Entity<GrowthPolicy>().HasKey(x => new { x.LegalEntityId, x.ShopId, x.Channel });
        model.Entity<GrowthPolicy>().Property(x => x.Version).IsConcurrencyToken();
        model.Entity<SpendObservation>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Platform, x.AccountId, x.SourceRowId, x.Revision }).IsUnique();
        model.Entity<SpendObservation>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.IsCurrent, x.PeriodStart });
        model.Entity<OrderOutcome>().HasIndex(x => new { x.LegalEntityId, x.Channel, x.ShopId, x.OrderId, x.LineId, x.Revision }).IsUnique();
        model.Entity<OrderOutcome>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.IsCurrent, x.OccurredAt });
        model.Entity<ConversionEvent>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Platform, x.MeasurementSource, x.EventId }).IsUnique();
        model.Entity<CampaignMapping>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Platform, x.AccountId, x.ExternalId }).IsUnique();
        model.Entity<AttributionAssignment>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.OrderId, x.Model, x.CampaignId }).HasFilter("\"RevokedAt\" IS NULL").IsUnique();
        model.Entity<ImportBatch>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Checksum }).IsUnique();
        model.Entity<ImportBatch>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.BatchId }).IsUnique();
        model.Entity<IncomeObservation>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.SourceRowId, x.Revision }).IsUnique();
        model.Entity<ExceptionCase>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.CaseId }).IsUnique();
        model.Entity<SourceAuthority>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Source }).IsUnique();
        model.Entity<SourceAuthority>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel }).HasFilter("\"IsWriter\" = 1").IsUnique();
        model.Entity<IdempotencyRecord>().HasIndex(x => new { x.ScopeKey, x.Key }).IsUnique();
        model.Entity<InboundMessage>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Source, x.MessageId }).IsUnique();
        model.Entity<InboundMessage>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.Source, x.IdempotencyKey }).IsUnique();
        model.Entity<RefundOutcome>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.SourceRefundId, x.Revision }).IsUnique();
        model.Entity<SettlementAllocation>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.SettlementId, x.SettlementVersion, x.OrderLineId }).IsUnique();
        model.Entity<SettlementSnapshot>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.SettlementId, x.SettlementVersion }).IsUnique();
        model.Entity<OfferScenario>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.ScenarioId }).IsUnique();
        model.Entity<OfferScenario>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.CreatedAt });
        model.Entity<OptimizationProposal>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.ProposalId }).IsUnique();
        model.Entity<OptimizationProposal>().HasIndex(x => new { x.LegalEntityId, x.ShopId, x.Channel, x.CreatedAt });
        model.Entity<OptimizationProposal>().Property(x => x.Version).IsConcurrencyToken();
    }
}
