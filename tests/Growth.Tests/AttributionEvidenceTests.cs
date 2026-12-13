using System.Text.Json;
using Growth.Domain;
using Growth.Infrastructure.Persistence;
using Growth.Infrastructure.Reporting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace Growth.Tests;

public sealed class AttributionEvidenceTests
{
    [Theory]
    [InlineData(-30, "ORDER", "VND", "source", true)]
    [InlineData(-31, "ORDER", "VND", "source", false)]
    [InlineData(0, "ORDER", "VND", "source", true)]
    [InlineData(1, "ORDER", "VND", "source", false)]
    [InlineData(-1, "OTHER", "VND", "source", false)]
    [InlineData(-1, "ORDER", "USD", "source", false)]
    [InlineData(-1, "ORDER", "VND", "", false)]
    public void SourceMustIdentifyOrderCurrencyAndInclusiveUtcWindow(int days, string order, string currency, string source, bool expected)
    {
        var orderAt = new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.FromHours(7));
        var item = new ConversionEvent { OrderId=order, Currency=currency, SourceReference=source, OrderOccurredAt=orderAt, OccurredAt=orderAt.ToUniversalTime().AddDays(days) };
        Assert.Equal(expected, AttributionEvidenceRules.Matches(item, "ORDER", "VND", 30));
        item.OrderOccurredAt=null;
        Assert.False(AttributionEvidenceRules.Matches(item, "ORDER", "VND", 30));
    }

    [Theory]
    [InlineData(1L,1L,0L)]
    [InlineData(-1L,-1L,0L)]
    [InlineData(3L,2L,1L)]
    public void MinorUnitSharesConserveTotal(long amount,long first,long second)
    {
        var assignments=new[]{new AttributionAssignment{CampaignId="A",WeightBasisPoints=5000},new AttributionAssignment{CampaignId="B",WeightBasisPoints=5000}};
        Assert.Equal(first,AttributionMoney.Allocate(amount,assignments,"A"));
        Assert.Equal(second,AttributionMoney.Allocate(amount,assignments,"B"));
        Assert.Equal(amount,AttributionMoney.Allocate(amount,assignments,"A")+AttributionMoney.Allocate(amount,assignments,"B"));
    }

    [Fact]
    public async Task ContributionMergesCostTypesKeepsMissingUnknownAndRejectsUnlinkedAssignments()
    {
        using var factory = new GrowthApiFactory();
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
        await CompleteDemoSeed.InitializeAsync(db);
        await CompleteDemoSeed.InitializeAsync(db);
        Assert.Equal(3, await db.CampaignMappings.CountAsync(x=>x.AccountId=="DEMO-V2-ADS"));
        var reports = new GrowthReportingService(db);
        async Task<JsonElement> Report() => JsonSerializer.SerializeToElement(await reports.PerformanceAsync("LE-DEMO", "SHOP-DEMO", "TIKTOK", new DateOnly(2026,11,1), new DateOnly(2026,11,30), "VND", default));
        var result=await Report();
        JsonElement Row(JsonElement report, string campaign) => report.GetProperty("rows").EnumerateArray().Single(x=>x.GetProperty("campaignId").GetString()==campaign);
        var full=Row(result,"DEMO-V2-CAM-0");
        Assert.Equal(65000,full.GetProperty("spendMinor").GetInt64());
        Assert.Equal(1000000,full.GetProperty("omsOrderValueMinor").GetInt64());
        Assert.Equal(365000,full.GetProperty("contributionMinor").GetInt64());
        Assert.Equal("COMPLETE_INPUTS",full.GetProperty("qualityStatus").GetString());
        var missing=Row(result,"DEMO-V2-CAM-1");
        Assert.Equal(JsonValueKind.Null,missing.GetProperty("contributionMinor").ValueKind);
        Assert.Equal(JsonValueKind.Null,missing.GetProperty("refundMinor").ValueKind);
        var missingSpend=await db.SpendObservations.Where(x=>x.CampaignId=="DEMO-V2-CAM-1").ToListAsync();
        db.RemoveRange(missingSpend);await db.SaveChangesAsync();
        var noSpend=Row(await Report(),"DEMO-V2-CAM-1");
        Assert.Equal(1000000,noSpend.GetProperty("omsOrderValueMinor").GetInt64());
        Assert.Equal(JsonValueKind.Null,noSpend.GetProperty("spendMinor").ValueKind);
        Assert.Equal("UNAVAILABLE_MISSING_SPEND",noSpend.GetProperty("internalRoasStatus").GetString());
        var assignment=await db.AttributionAssignments.SingleAsync(x=>x.OrderId=="DEMO-V2-ORDER-0");
        assignment.WeightBasisPoints=5000;
        await db.SaveChangesAsync();
        var half=Row(await Report(),"DEMO-V2-CAM-0");
        Assert.Equal(150000,half.GetProperty("contributionMinor").GetInt64());
        Assert.Equal(50000,half.GetProperty("refundMinor").GetInt64());
        var evidence=await db.ConversionEvents.SingleAsync(x=>x.EventId=="DEMO-V2-EVENT-0");
        evidence.SourceReference=null;
        await db.SaveChangesAsync();
        var legacy=Row(await Report(),"DEMO-V2-CAM-0");
        Assert.Equal(0,legacy.GetProperty("omsOrderValueMinor").GetInt64());
        Assert.Equal("NO_MATCH",legacy.GetProperty("attributionStatus").GetString());
    }
}
