using Growth.Domain;
using Microsoft.EntityFrameworkCore;

namespace Growth.Infrastructure.Persistence;

public static class UiDemoSeed
{
    public static async Task InitializeAsync(GrowthDbContext db)
    {
        await CompleteDemoSeed.InitializeAsync(db);
        const string marker = "ui-demo-v1";
        const string legal = "LE-DEMO", shop = "SHOP-DEMO", channel = "TIKTOK";
        if (await db.AuditRecords.AnyAsync(x => x.ActorId == marker)) return;
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        for (var i = 0; i < 6; i++)
            db.CampaignMappings.Add(new CampaignMapping { LegalEntityId = legal, ShopId = shop, Channel = channel, Platform = "TIKTOK", AccountId = "DEMO-ADS", ExternalId = "DEMO-CAM-" + i, Name = new[] { "Audio Launch", "Home Essentials", "Accessories", "Retargeting", "Weekend Sale", "Brand Awareness" }[i] + " - UI demo" });
        for (var day = 0; day < 30; day++)
            for (var source = 0; source < 3; source++)
            {
                var date = today.AddDays(-29 + day);
                db.SpendObservations.Add(new SpendObservation { LegalEntityId = legal, ShopId = shop, Channel = channel, Platform = "TIKTOK", AccountId = "DEMO-ADS",
                    CampaignId = day % 10 == 0 && source == 2 ? null : "DEMO-CAM-" + ((day + source) % 6),
                    CostType = new[] { "ADS", "BOOKING", "LIVE" }[source], PeriodStart = date, PeriodEnd = date, AmountMinor = day % 7 == 0 && source == 0 ? 0 : 50000 + day * 1000 + source * 15000,
                    SourceRowId = $"UI-DEMO-SPEND-{day:00}-{source}", PayloadHash = marker, RecordedAt = now });
            }
        for (var i = 0; i < 30; i++)
        {
            var order = $"DEMO-SO-{i + 1:000}";
            var at = now.AddDays(-29 + i).AddMinutes(-10);
            var campaign = "DEMO-CAM-" + (i % 6);
            db.OrderOutcomes.Add(new OrderOutcome { LegalEntityId = legal, ShopId = shop, Channel = channel, OrderId = order, LineId = $"DEMO-LINE-{i + 1:000}-1",
                State = i % 8 == 0 ? "CANCELLED" : "DELIVERED", NetMinor = 349000 + i * 10000, OccurredAt = at, SourceRef = "UI DEMO OMS snapshot " + order, PayloadHash = marker });
            if (i % 5 != 0)
            {
                db.ConversionEvents.Add(new ConversionEvent { LegalEntityId = legal, ShopId = shop, Channel = channel, Platform = "TIKTOK", MeasurementSource = "DEMO", EventId = "UI-DEMO-EVENT-" + i, CampaignId = campaign, ValueMinor = 349000 + i * 10000, OccurredAt = at, OrderId = order, OrderOccurredAt = at, SourceReference = "DEMO source " + order });
                db.AttributionAssignments.Add(new AttributionAssignment { LegalEntityId = legal, ShopId = shop, Channel = channel, OrderId = order, CampaignId = campaign, SignalType = "EVENT", EvidenceRef = "UI-DEMO-EVENT-" + i, ComputedAt = now });
            }
            db.IncomeObservations.Add(new IncomeObservation { LegalEntityId = legal, ShopId = shop, Channel = channel, SourceRowId = "UI-DEMO-INCOME-" + i, OrderId = order, TransactionType = "SETTLEMENT", AmountMinor = 320000 + i * 9000, PayloadHash = marker });
        }
        db.ImportBatches.Add(new ImportBatch { BatchId = "UI-DEMO-BATCH-V1", LegalEntityId = legal, ShopId = shop, Channel = channel, Source = "ADS_IMPORT", FileName = "ui-demo-v1.csv", Checksum = marker, RawCsv = "", Status = "COMMITTED", RowsTotal = 90, Accepted = 90, CreatedAt = now, CommittedAt = now });
        foreach (var i in Enumerable.Range(0, 4))
            db.ExceptionCases.Add(new ExceptionCase { CaseId = "UI-DEMO-EX-" + i, LegalEntityId = legal, ShopId = shop, Channel = channel, Type = "UNATTRIBUTED_ORDER",
                Title = "UI DEMO: attribution evidence missing", Reason = "Fictional case for UI testing; missing campaign mapping retained", OwnerUserId = "demo-analyst",
                Status = new[] { "NEW", "ASSIGNED", "INVESTIGATING", "PROPOSED" }[i], DueAt = today.AddDays(i - 1), EvidenceJson = "[\"DEMO-SO-001\"]", CreatedAt = now });
        db.AuditRecords.Add(new AuditRecord { ActorId = marker, Action = "DemoDataSeeded", Resource = "demo", ResourceId = marker, Scope = legal + "/" + shop + "/" + channel, At = now, DetailsJson = "{\"source\":\"fictional local UI demo\"}" });
        await db.SaveChangesAsync();
    }
}
