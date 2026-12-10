using Growth.Domain;
using Growth.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Growth.Infrastructure.Reporting;

public sealed class GrowthReportingService(GrowthDbContext db)
{
    public async Task<(decimal SpendMinor, int SampleSize)> ProposalSampleAsync(
        string legalEntity, string shop, string channel, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var spend = await db.SpendObservations.AsNoTracking().Where(row =>
            row.LegalEntityId == legalEntity && row.ShopId == shop && row.Channel == channel &&
            row.IsCurrent && row.Currency == "VND" && row.CostType == "ADS" &&
            row.PeriodStart >= from && row.PeriodEnd <= to).ToListAsync(ct);
        var orders = await db.OrderOutcomes.AsNoTracking().Where(row =>
            row.LegalEntityId == legalEntity && row.ShopId == shop && row.Channel == channel &&
            row.IsCurrent && row.Currency == "VND" &&
            (row.State == "PAID" || row.State == "FULFILLED" || row.State == "COMPLETED")).ToListAsync(ct);
        var sampleSize = orders.Where(row =>
        {
            var date = DateOnly.FromDateTime(row.OccurredAt.UtcDateTime);
            return date >= from && date <= to;
        }).Select(row => row.OrderId).Distinct(StringComparer.Ordinal).Count();
        return (ExcludeParentSpend(spend).Sum(row => (decimal)row.AmountMinor), sampleSize);
    }

    private static IEnumerable<SpendObservation> ExcludeParentSpend(List<SpendObservation> rows) =>
        rows.Where(parent => parent.Grain != "CAMPAIGN" || !rows.Any(child =>
            child.Grain is "ADSET" or "AD" && child.Platform == parent.Platform &&
            child.AccountId == parent.AccountId && child.CampaignId == parent.CampaignId &&
            child.PeriodStart == parent.PeriodStart && child.PeriodEnd == parent.PeriodEnd &&
            child.ParentSourceRowId == parent.SourceRowId));

    public async Task<object> PerformanceAsync(string legalEntity, string shop, string channel, DateOnly from, DateOnly to, string currency, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366) throw new ArgumentException("Khoảng ngày không hợp lệ hoặc vượt quá 367 ngày.");
        currency = currency.Trim().ToUpperInvariant();
        var scopeSpends = await db.SpendObservations.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.IsCurrent && x.PeriodStart <= to && x.PeriodEnd >= from).ToListAsync(ct);
        var scopeOrders = await db.OrderOutcomes.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.IsCurrent).ToListAsync(ct);
        var startAt = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var endAt = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        scopeOrders = scopeOrders.Where(x => x.OccurredAt >= startAt && x.OccurredAt < endAt).ToList();
        var periodSpends = scopeSpends.Where(x => x.Currency == currency && x.PeriodStart >= from && x.PeriodEnd <= to).ToList();
        // Campaign-total rows are retained as evidence, but excluded when lower-grain rows cover the same account, campaign and period.
        var spends = ExcludeParentSpend(periodSpends).ToList();
        var orders = scopeOrders.Where(x => x.Currency == currency).ToList();
        var income = await db.IncomeObservations.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.IsCurrent && x.Currency == currency).ToListAsync(ct);
        var refunds = await db.RefundOutcomes.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.IsCurrent && x.Status == "COMPLETED" && x.Currency == currency).ToListAsync(ct);
        refunds = refunds.Where(x => x.OccurredAt >= startAt && x.OccurredAt < endAt).ToList();
        var settlements = await db.SettlementAllocations.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.IsCurrent && x.Currency == currency).ToListAsync(ct);
        var conversions = await db.ConversionEvents.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel).ToListAsync(ct);
        conversions = conversions.Where(x => x.OccurredAt >= startAt && x.OccurredAt < endAt).ToList();
        var assignments = await db.AttributionAssignments.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.Model == "LAST_NON_DIRECT").ToListAsync(ct);
        var mappings = await db.CampaignMappings.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel).ToListAsync(ct);

        var rowList = new List<object>();
        var campaignGroups = spends.GroupBy(x => new { x.Platform, x.AccountId, x.CampaignId, x.CostType, x.Currency });
        foreach (var group in campaignGroups)
        {
            var rows = group.ToList();
            var campaignId = group.Key.CampaignId;
            var campaign = campaignId is null ? null : mappings.FirstOrDefault(x => x.Platform == group.Key.Platform && x.AccountId == group.Key.AccountId && x.ExternalId == campaignId);
            var spend = rows.Sum(x => x.AmountMinor);
            var mappedAssignments = campaignId is null ? [] : assignments.Where(x => x.CampaignId == campaignId).ToList();
            var orderIds = mappedAssignments.Select(x => x.OrderId).ToHashSet(StringComparer.Ordinal);
            var attributedOrders = orders.Where(x => orderIds.Contains(x.OrderId)).ToList();
            var allocatedRevenue = attributedOrders.Sum(order =>
            {
                var weight = mappedAssignments.Where(x => x.OrderId == order.OrderId).Sum(x => x.WeightBasisPoints);
                return (long)Math.Round((decimal)order.NetMinor * weight / 10_000m, MidpointRounding.AwayFromZero);
            });
            var refunded = refunds.Where(x => attributedOrders.Any(o => o.OrderId == x.OrderId && o.LineId == x.OrderLineId)).Sum(x => x.AmountMinor);
            var campaignConversions = conversions.Where(x => x.Platform == group.Key.Platform && x.CampaignId == campaignId).ToList();
            var platformValueRows = campaignConversions.Where(x => x.Currency == currency && x.ValueMinor is not null).ToList();
            var settlementLines = settlements.Where(s => attributedOrders.Any(o => o.LineId == s.OrderLineId)).ToList();
            var cogsComplete = attributedOrders.Count > 0 && settlementLines.Select(x => x.OrderLineId).Distinct().Count() >= attributedOrders.Select(x => x.LineId).Distinct().Count() && settlementLines.All(x => x.CogsMinor is not null);
            // H13 supplies cost components, but refund-feed completeness is not represented in this schema;
            // therefore contribution remains provisional and is never reported as a final profit number.
            var refundCoverageKnown = refunds.Count > 0 && attributedOrders.All(o => refunds.Any(r => r.OrderId == o.OrderId && r.OrderLineId == o.LineId) || o.State is "PAID" or "FULFILLED" or "COMPLETED");
            var importedFees = income.Where(x => x.TransactionType.Equals("FEES", StringComparison.OrdinalIgnoreCase) && orderIds.Contains(x.OrderId)).Sum(x => x.AmountMinor);
            var contribution = cogsComplete && refundCoverageKnown
                ? (long?)(attributedOrders.Sum(x => x.NetMinor) - refunded - settlementLines.Sum(x => Math.Abs(x.FeeMinor)) - settlementLines.Sum(x => x.CogsMinor!.Value) - spend)
                : null;
            var internalNet = allocatedRevenue - refunded;
            rowList.Add(new
            {
                rowId = string.Join("/", rows.Select(x => x.SourceRowId).Order(StringComparer.Ordinal)),
                channel,
                channelName = channel,
                adAccountId = group.Key.AccountId,
                campaignId,
                campaignName = campaign?.Name ?? (campaignId is null ? "Unattributed · thiếu campaign ID" : campaignId),
                costType = group.Key.CostType,
                periodStart = rows.Min(x => x.PeriodStart),
                periodEnd = rows.Max(x => x.PeriodEnd),
                spendMinor = (long?)spend,
                currency,
                platformConversions = (int?)campaignConversions.Count,
                platformConversionValueMinor = platformValueRows.Count == 0 ? (long?)null : platformValueRows.Sum(x => x.ValueMinor!.Value),
                omsOrders = attributedOrders.Select(x => x.OrderId).Distinct().Count(),
                omsOrderValueMinor = (long?)allocatedRevenue,
                sourceOrderId = attributedOrders.FirstOrDefault()?.OrderId,
                sourceOrderState = attributedOrders.FirstOrDefault()?.State ?? "UNATTRIBUTED",
                refundMinor = attributedOrders.Count == 0 ? (long?)null : refunded,
                feesMinor = settlementLines.Count > 0 ? (long?)-settlementLines.Sum(x => Math.Abs(x.FeeMinor)) : orderIds.Count > 0 && income.Any(x => x.TransactionType.Equals("FEES", StringComparison.OrdinalIgnoreCase) && orderIds.Contains(x.OrderId)) ? importedFees : (long?)null,
                cogsMinor = cogsComplete ? (long?)-settlementLines.Sum(x => x.CogsMinor!.Value) : null,
                contributionMinor = contribution,
                platformRoas = spend > 0 && platformValueRows.Count > 0 ? (decimal?)Math.Round((decimal)platformValueRows.Sum(x => x.ValueMinor!.Value) / spend, 4) : null,
                internalRoas = spend > 0 && attributedOrders.Count > 0 ? (decimal?)Math.Round((decimal)internalNet / spend, 4) : null,
                platformRoasStatus = spend == 0 ? "UNAVAILABLE_ZERO_SPEND" : platformValueRows.Count == 0 ? "UNAVAILABLE_MISSING_PLATFORM_VALUE" : "AVAILABLE",
                internalRoasStatus = spend == 0 ? "UNAVAILABLE_ZERO_SPEND" : attributedOrders.Count == 0 ? "UNAVAILABLE_NO_ATTRIBUTED_ORDERS" : "PROVISIONAL",
                attributionStatus = campaignId is null ? "UNATTRIBUTED" : attributedOrders.Count > 0 ? "ATTRIBUTED" : "NO_MATCH",
                qualityStatus = contribution is not null ? "PROVISIONAL" : "PARTIAL",
                evidence = rows.Select(x => x.SourceRowId).Concat(attributedOrders.Select(x => x.SourceRef)).ToArray()
            });
        }

        var attributedOrderIds = assignments.Select(x => x.OrderId).ToHashSet(StringComparer.Ordinal);
        var unattributedOrders = orders.Where(o => !attributedOrderIds.Contains(o.OrderId)).ToList();
        if (unattributedOrders.Count > 0)
            rowList.Add(new { rowId = "UNATTRIBUTED-ORDERS", channel, channelName = channel, adAccountId = "—", campaignId = (string?)null, campaignName = "Unattributed · chưa có bằng chứng", costType = "OMS", periodStart = from, periodEnd = to, spendMinor = (long?)null, currency, platformConversions = (int?)null, platformConversionValueMinor = (long?)null, omsOrders = unattributedOrders.Select(x => x.OrderId).Distinct().Count(), omsOrderValueMinor = (long?)unattributedOrders.Sum(x => x.NetMinor), sourceOrderId = unattributedOrders.FirstOrDefault()?.OrderId, sourceOrderState = unattributedOrders.FirstOrDefault()?.State ?? "UNKNOWN", refundMinor = (long?)null, feesMinor = (long?)null, cogsMinor = (long?)null, contributionMinor = (long?)null, platformRoas = (decimal?)null, internalRoas = (decimal?)null, platformRoasStatus = "UNAVAILABLE_UNATTRIBUTED", internalRoasStatus = "UNAVAILABLE_UNATTRIBUTED", attributionStatus = "UNATTRIBUTED", qualityStatus = "PARTIAL", evidence = unattributedOrders.Select(x => x.SourceRef).ToArray() });

        var days = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(offset => from.AddDays(offset)).ToArray();
        var daily = days.Select(day =>
        {
            var dayRows = spends.Where(x => x.PeriodStart == day && x.PeriodEnd == day).ToArray();
            var aggregate = spends.Any(x => x.PeriodStart < x.PeriodEnd && x.PeriodStart <= day && x.PeriodEnd >= day);
            return new { date = day.ToString("yyyy-MM-dd"), spendMinor = dayRows.Length > 0 ? (long?)dayRows.Sum(x => x.AmountMinor) : null, omsSalesMinor = (long?)orders.Where(x => DateOnly.FromDateTime(x.OccurredAt.UtcDateTime) == day).Sum(x => x.NetMinor), coverage = dayRows.Length > 0 ? "COMPLETE" : aggregate ? "AGGREGATED_RANGE" : "MISSING" };
        }).ToArray();
        var knownDays = spends.Where(x => x.PeriodStart == x.PeriodEnd).Select(x => x.PeriodStart).Distinct().Count();
        var partialWindowRows = scopeSpends.Count(x => x.Currency == currency && (x.PeriodStart < from || x.PeriodEnd > to));
        var foreignCurrencyRows = scopeSpends.Count(x => x.Currency != currency) + scopeOrders.Count(x => x.Currency != currency);
        var spendTotal = spends.Sum(x => x.AmountMinor);
        var orderTotal = orders.Sum(x => x.NetMinor);
        var assignedOrdersTotal = orders.Where(x => attributedOrderIds.Contains(x.OrderId)).Sum(x => x.NetMinor);
        return new
        {
            scope = new { legalEntityId = legalEntity, shopId = shop, channel, from, to, currency, attributionModel = "LAST_NON_DIRECT", timezone = "UTC" },
            definitionVersion = "growth-metrics-v2",
            coverage = new { knownDays, totalDays = days.Length, knownSpendDays = knownDays, status = knownDays == days.Length && partialWindowRows == 0 ? "COMPLETE" : "PARTIAL", sourceAge = spends.Count == 0 ? "Chưa có nguồn" : $"{Math.Max(0, (int)(DateTimeOffset.UtcNow - spends.Max(x => x.RecordedAt)).TotalDays)} ngày", partialWindowRows },
            kpis = new object[]
            {
                new { id = "spend", label = "Chi phí ghi nhận", amountMinor = (long?)spendTotal, currency, status = spends.Count == 0 ? "MISSING" : partialWindowRows > 0 ? "PARTIAL_WINDOW_UNAVAILABLE" : "AVAILABLE", source = "Ads/booking import" },
                new { id = "revenue", label = "Doanh thu OMS", amountMinor = (long?)orderTotal, currency, status = orders.Count == 0 ? "MISSING" : "AVAILABLE", source = "Order outcome projection" },
                new { id = "attributed", label = "Doanh thu đã gán", amountMinor = (long?)assignedOrdersTotal, currency, status = orders.Any(x => attributedOrderIds.Contains(x.OrderId)) ? orders.Any(x => !attributedOrderIds.Contains(x.OrderId)) ? "PARTIAL" : "PROVISIONAL" : "UNATTRIBUTED", source = "Attribution evidence · LAST_NON_DIRECT" },
                new { id = "orders", label = "Đơn OMS", value = orders.Select(x => x.OrderId).Distinct().Count(), status = orders.Count == 0 ? "MISSING" : "AVAILABLE", source = "OMS" },
                new { id = "profit", label = "Contribution cuối cùng", amountMinor = (long?)null, currency, status = "INSUFFICIENT", reason = "Chưa chứng minh độ đầy đủ của COGS, refund và allocation settlement.", source = "Settlement / refund" }
            },
            rows = rowList,
            dailySeries = daily,
            qualityNotes = new object[]
            {
                new { status = "warning", title = "Campaign chưa được định danh", detail = "Chi phí thiếu campaign ID hoặc attribution evidence được giữ ở Unattributed; không suy gán theo shop." },
                new { status = "warning", title = "ROAS có trạng thái riêng", detail = "Spend và doanh thu platform/OMS được giữ riêng. Thiếu spend, conversion value hoặc đơn đã gán thì ROAS là null với reason." },
                new { status = "warning", title = "Contribution chưa chốt", detail = "Không kết luận lợi nhuận khi thiếu COGS, phí, refund hoặc settlement đầy đủ." },
                new { status = "info", title = "Ngày và tiền tệ", detail = $"Không phân bổ spend tổng hợp kỳ xuống từng ngày; {partialWindowRows} dòng vượt ngoài kỳ bị loại khỏi tổng, {foreignCurrencyRows} dòng khác tiền tệ bị loại do chưa có FX policy." }
            }
        };
    }

    public async Task<object> AttributionAsync(string legalEntity, string shop, string channel, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var orders = await db.OrderOutcomes.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.IsCurrent).ToListAsync(ct);
        var startAt = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var endAt = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        orders = orders.Where(x => x.OccurredAt >= startAt && x.OccurredAt < endAt).ToList();
        var assigns = await db.AttributionAssignments.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel && x.Model == "LAST_NON_DIRECT").ToListAsync(ct);
        var campaigns = await db.CampaignMappings.AsNoTracking().Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel).ToListAsync(ct);
        var rows = orders.Select(order =>
        {
            var orderAssignments = assigns.Where(a => a.OrderId == order.OrderId).ToList();
            var lead = orderAssignments.FirstOrDefault();
            var campaign = lead is null ? null : campaigns.FirstOrDefault(c => c.ExternalId == lead.CampaignId);
            return new { orderId = order.OrderId, shopId = order.ShopId, channel = order.Channel, campaignId = lead?.CampaignId, campaignName = campaign?.Name, clickId = (string?)null, eventId = lead?.SignalType == "EVENT" ? lead.EvidenceRef : null, eventSource = lead?.SignalType, platformReportedValueMinor = (long?)null, omsOrderValueMinor = order.NetMinor, currency = order.Currency, orderState = order.State, attributionStatus = orderAssignments.Count == 0 ? "UNATTRIBUTED" : "ATTRIBUTED", reason = orderAssignments.Count == 0 ? "Thiếu campaign mapping và click/event evidence" : string.Join("; ", orderAssignments.Select(x => $"{x.Model} v{x.PolicyVersion} ({x.WeightBasisPoints} bp)")), evidence = orderAssignments.Count == 0 ? new[] { order.SourceRef } : new[] { order.SourceRef }.Concat(orderAssignments.Select(x => x.EvidenceRef)).ToArray(), weightBasisPoints = orderAssignments.Sum(x => x.WeightBasisPoints) };
        }).ToArray();
        return new { policy = new { status = "NOT_CONFIGURED", name = "Evidence-based attribution", windowDays = (int?)null, version = 1 }, rows, checks = new object[] { new { id = "dedup", label = "Browser / server event dedup", status = "SERVER_ENFORCED" }, new { id = "evidence", label = "Campaign evidence", status = rows.Any(x => x.attributionStatus == "ATTRIBUTED") ? "PARTIAL" : "NOT_CONFIGURED" }, new { id = "weights", label = "Model weight cap", status = "SERVER_ENFORCED" } } };
    }
}
