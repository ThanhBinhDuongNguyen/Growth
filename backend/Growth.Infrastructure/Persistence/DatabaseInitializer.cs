using System.Reflection;
using System.Text.Json;
using Growth.Domain;
using Microsoft.EntityFrameworkCore;

namespace Growth.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(GrowthDbContext db, bool seedDemo, CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);
        if (!seedDemo) return;

        await using var seedStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Growth.Infrastructure.Seeds.growth-demo.json")!;
        using var json = await JsonDocument.ParseAsync(seedStream, cancellationToken: ct);
        var root = json.RootElement;
        var legalEntity = root.GetProperty("legalEntityId").GetString()!;
        var shop = root.GetProperty("shopId").GetString()!;
        var channel = root.GetProperty("channel").GetString()!;
        var currency = root.GetProperty("currency").GetString()!;
        var start = DateOnly.Parse(root.GetProperty("periodStart").GetString()!);
        var end = DateOnly.Parse(root.GetProperty("periodEnd").GetString()!);
        var recordedAt = DateTimeOffset.Parse(root.GetProperty("createdAt").GetString()!);
        var hasDemoBaseline = await db.SpendObservations.AnyAsync(x => x.SourceRowId == "SPEND-DEMO", ct);
        if (!hasDemoBaseline && await db.SpendObservations.AnyAsync(ct)) return;

        if (!hasDemoBaseline)
        {
            foreach (var row in root.GetProperty("spend").EnumerateArray())
                db.SpendObservations.Add(new SpendObservation { LegalEntityId = legalEntity, ShopId = shop, Channel = channel, Platform = row.GetProperty("platform").GetString()!, AccountId = row.GetProperty("accountId").GetString()!, CampaignId = row.GetProperty("campaignId").ValueKind == JsonValueKind.Null ? null : row.GetProperty("campaignId").GetString(), CostType = row.GetProperty("costType").GetString()!, PeriodStart = start, PeriodEnd = end, AmountMinor = row.GetProperty("amountMinor").GetInt64(), Currency = currency, SourceRowId = row.GetProperty("sourceRowId").GetString()!, RecordedAt = recordedAt });
            foreach (var row in root.GetProperty("orders").EnumerateArray())
                db.OrderOutcomes.Add(new OrderOutcome { LegalEntityId = legalEntity, ShopId = shop, Channel = channel, OrderId = row.GetProperty("orderId").GetString()!, LineId = row.GetProperty("lineId").GetString()!, Revision = row.GetProperty("revision").GetInt32(), State = row.GetProperty("state").GetString()!, NetMinor = row.GetProperty("netMinor").GetInt64(), Currency = currency, OccurredAt = DateTimeOffset.Parse(row.GetProperty("occurredAt").GetString()!), SourceRef = row.GetProperty("sourceRef").GetString()! });
            foreach (var row in root.GetProperty("income").EnumerateArray())
                db.IncomeObservations.Add(new IncomeObservation { LegalEntityId = legalEntity, ShopId = shop, Channel = channel, SourceRowId = row.GetProperty("sourceRowId").GetString()!, OrderId = "ORDER-DEMO", TransactionType = row.GetProperty("transactionType").GetString()!, AmountMinor = row.GetProperty("amountMinor").GetInt64(), Currency = currency });

            var source = root.GetProperty("source").GetString()!;
            db.ImportBatches.Add(new ImportBatch { BatchId = "BATCH-DEMO-001", LegalEntityId = legalEntity, ShopId = shop, Channel = channel, Source = source, FileName = "spend.csv", Checksum = "fixture-spend-demo-v1", RawCsv = "", Status = "COMMITTED", RowsTotal = 1, Accepted = 1, CreatedAt = recordedAt, CommittedAt = recordedAt });
            db.ExceptionCases.Add(new ExceptionCase { CaseId = "GRO-EX-DEMO-001", LegalEntityId = legalEntity, ShopId = shop, Channel = channel, Type = "UNATTRIBUTED_ORDER", Title = "Đơn chưa có campaign mapping", Reason = "Không có campaignId hoặc click/event evidence để đối chiếu.", OwnerUserId = "demo-analyst", Status = "NEW", DueAt = new DateOnly(2026, 11, 20), EvidenceJson = "[\"ORDER-DEMO\",\"SPEND-DEMO\",\"LINE-DEMO\"]", HistoryJson = "[{\"state\":\"NEW\",\"actor\":\"System\",\"at\":\"2026-11-16T09:10:00Z\",\"note\":\"Tạo từ dòng import thiếu mapping.\"}]", CreatedAt = recordedAt });
            foreach (var item in new[] { (source, "TikTok Ads"), ("OMS", "OMS order outcomes"), ("FINANCE", "Finance outcomes") })
                db.SourceAuthorities.Add(new SourceAuthority { LegalEntityId = legalEntity, ShopId = shop, Channel = channel, Source = item.Item1, Authority = item.Item1 == source ? "LOCAL_IMPORT" : "READ_ONLY", Status = item.Item1 == source ? "ACTIVE" : "CONNECTED", LastCheckpoint = recordedAt.ToString("O"), IsWriter = item.Item1 == source });
        }

        var daily = root.GetProperty("dailySpend").EnumerateArray().ToArray();
        var dailyIds = daily.Select(row => $"DEMO-SPEND-{row[1].GetString()!.Replace("-", "", StringComparison.Ordinal)}").ToArray();
        var existingDailyIds = (await db.SpendObservations.AsNoTracking().Where(x => dailyIds.Contains(x.SourceRowId)).Select(x => x.SourceRowId).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        foreach (var row in daily)
        {
            var sourceRowId = $"DEMO-SPEND-{row[1].GetString()!.Replace("-", "", StringComparison.Ordinal)}";
            if (!existingDailyIds.Contains(sourceRowId))
                db.SpendObservations.Add(new SpendObservation { LegalEntityId = legalEntity, ShopId = shop, Channel = channel, Platform = "TIKTOK", AccountId = "ADS-DEMO", CampaignId = row[0].GetString(), CostType = "ADS", PeriodStart = DateOnly.Parse(row[1].GetString()!), PeriodEnd = DateOnly.Parse(row[1].GetString()!), AmountMinor = row[2].GetInt64(), Currency = currency, SourceRowId = $"DEMO-SPEND-{row[1].GetString()!.Replace("-", "", StringComparison.Ordinal)}", PayloadHash = "SEED-DEMO-V1", RecordedAt = recordedAt });
        }

        foreach (var row in root.GetProperty("campaigns").EnumerateArray())
        {
            var externalId = row[0].GetString()!;
            if (!await db.CampaignMappings.AnyAsync(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.Platform == "TIKTOK" && x.AccountId == "ADS-DEMO" && x.ExternalId == externalId, ct))
                db.CampaignMappings.Add(new CampaignMapping { LegalEntityId = legalEntity, ShopId = shop, Channel = channel, Platform = "TIKTOK", AccountId = "ADS-DEMO", ExternalId = externalId, Name = row[1].GetString()! });
        }
        await db.SaveChangesAsync(ct);
    }
}
