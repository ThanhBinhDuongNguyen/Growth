using Growth.Domain;
using Microsoft.EntityFrameworkCore;

namespace Growth.Infrastructure.Persistence;

public static class CompleteDemoSeed
{
    public static async Task InitializeAsync(GrowthDbContext db)
    {
        const string marker = "growth-complete-demo-v2", le = "LE-DEMO", shop = "SHOP-DEMO", channel = "TIKTOK";
        if (await db.AuditRecords.AnyAsync(x => x.ActorId == marker)) return;
        var at = new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 3; i++)
        {
            var order = $"DEMO-V2-ORDER-{i}"; var line = $"DEMO-V2-LINE-{i}"; var campaign = $"DEMO-V2-CAM-{i}";
            db.CampaignMappings.Add(new CampaignMapping { LegalEntityId=le, ShopId=shop, Channel=channel, Platform=channel, AccountId="DEMO-V2-ADS", ExternalId=campaign, Name=i==0 ? "[DEMO] Đủ nguồn contribution" : i==1 ? "[DEMO] Thiếu nguồn chi phí" : "[DEMO] Chưa có chứng cứ attribution" });
            db.OrderOutcomes.Add(new OrderOutcome { LegalEntityId=le, ShopId=shop, Channel=channel, OrderId=order, LineId=line, State="DELIVERED", NetMinor=1_000_000, Currency="VND", OccurredAt=at, SourceRef=marker+":"+order, PayloadHash=marker });
            foreach (var (type, amount) in new[] { ("ADS", 50000L), ("BOOKING", 10000L), ("LIVE", 5000L) })
                db.SpendObservations.Add(new SpendObservation { LegalEntityId=le, ShopId=shop, Channel=channel, Platform=channel, AccountId="DEMO-V2-ADS", CampaignId=campaign, CostType=type, PeriodStart=new DateOnly(2026,11,10), PeriodEnd=new DateOnly(2026,11,10), AmountMinor=amount, Currency="VND", SourceRowId=marker+":"+i+":"+type, PayloadHash=marker, RecordedAt=at });
            if (i<2)
            {
                db.ConversionEvents.Add(new ConversionEvent { LegalEntityId=le, ShopId=shop, Channel=channel, Platform=channel, MeasurementSource="DEMO_SOURCE", EventId=$"DEMO-V2-EVENT-{i}", CampaignId=campaign, OrderId=order, OccurredAt=at.AddHours(-2), OrderOccurredAt=at.AddHours(-1), SourceReference=marker+":source:"+order, Currency="VND", ValueMinor=1_000_000 });
                db.AttributionAssignments.Add(new AttributionAssignment { LegalEntityId=le, ShopId=shop, Channel=channel, OrderId=order, CampaignId=campaign, SignalType="EVENT", EvidenceRef=$"DEMO-V2-EVENT-{i}", Model="LAST_NON_DIRECT", PolicyVersion=1, WindowDays=30, ComputedAt=at });
            }
            if (i==0)
            {
                db.SettlementAllocations.Add(new SettlementAllocation { LegalEntityId=le, ShopId=shop, Channel=channel, SettlementId="DEMO-V2-SETTLEMENT", SettlementVersion=1, OrderLineId=line, FeeMinor=50000, CogsMinor=400000, NetMinor=850000, Currency="VND" });
                db.SettlementSnapshots.Add(new SettlementSnapshot { LegalEntityId=le, ShopId=shop, Channel=channel, SettlementId="DEMO-V2-SETTLEMENT", SettlementVersion=1, Status="MATCHED", BankTxnIdsJson="[\"DEMO-V2-BANK\"]" });
                db.RefundOutcomes.Add(new RefundOutcome { LegalEntityId=le, ShopId=shop, Channel=channel, RefundId="DEMO-V2-REFUND", SourceRefundId="DEMO-V2-REFUND", OrderId=order, OrderLineId=line, AmountMinor=100000, Currency="VND", Status="COMPLETED", Revision=1, OccurredAt=at });
                db.IncomeObservations.Add(new IncomeObservation { LegalEntityId=le, ShopId=shop, Channel=channel, SourceRowId="DEMO-V2-SHIPPING", OrderId=order, TransactionType="SHIPPING", AmountMinor=20000, Currency="VND", PayloadHash=marker });
            }
        }
        db.AuditRecords.Add(new AuditRecord { ActorId=marker, Action="DemoDataSeeded", Resource="demo", ResourceId=marker, Scope=le+"/"+shop+"/"+channel, At=DateTimeOffset.UtcNow, DetailsJson="{\"source\":\"fictional development dataset; fixed 2026-11 period\"}" });
        await db.SaveChangesAsync();
    }
}
