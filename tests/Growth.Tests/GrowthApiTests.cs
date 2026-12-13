using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Growth.Domain;
using Growth.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Growth.Tests;

public sealed class GrowthApiTests
{
    [Fact]
    public async Task ApiRequiresSessionAndScopesTheReport()
    {
        using var factory = new GrowthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/growth/report?from=2026-11-01&to=2026-11-16")).StatusCode);
        await LoginAsync(client, "analyst");

        var reportResponse = await client.GetAsync("/api/growth/report?shopId=SHOP-DEMO&channel=TIKTOK&from=2026-11-01&to=2026-11-16");
        Assert.True(reportResponse.StatusCode == HttpStatusCode.OK, await reportResponse.Content.ReadAsStringAsync());
        using var report = JsonDocument.Parse(await reportResponse.Content.ReadAsStringAsync());
        Assert.Equal(1_401_000, report.RootElement.GetProperty("kpis")[0].GetProperty("amountMinor").GetInt64());
        var daily = report.RootElement.GetProperty("dailySeries").EnumerateArray().ToArray();
        Assert.Equal(42_000, daily[0].GetProperty("spendMinor").GetInt64());
        Assert.Equal("COMPLETE", daily[0].GetProperty("coverage").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/growth/report?shopId=SHOP-OTHER&channel=TIKTOK")).StatusCode);
    }

    [Fact]
    public async Task ExportsUseSelectedPeriodAndIncludeUnattributedOrdersAndMetadata()
    {
        using var factory = new GrowthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(client, "analyst");
        var csv = await client.GetStringAsync("/api/growth/exports/report?shopId=SHOP-DEMO&channel=TIKTOK&from=2026-11-01&to=2026-11-16");
        Assert.Contains("definitionVersion,growth-metrics-v3", csv);
        Assert.Contains("2026-11-01..2026-11-16", csv);
        Assert.Contains("unknownCount,", csv);
        Assert.Contains("campaignName,channel,spendMinor", csv);
        var empty = await client.GetStringAsync("/api/growth/exports/report?from=2000-01-01&to=2000-01-02");
        Assert.DoesNotContain("1401000", empty);
        var attribution = await client.GetStringAsync("/api/growth/exports/attribution?from=2026-11-01&to=2026-11-16");
        Assert.Contains("UNATTRIBUTED", attribution);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/growth/exports/report?shopId=SHOP-OTHER")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/growth/exports/report?from=2026-11-16&to=2026-11-01")).StatusCode);
    }

    [Fact]
    public async Task ImportPreviewIsReadOnlyAndCommitCanBeReplayedWithSameKey()
    {
        using var factory = new GrowthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(client, "analyst");

        const string csv = "channel,shopId,accountId,campaignId,costType,periodStart,periodEnd,amountMinor,currency,sourceRowId,sourceRevision,grain\nTIKTOK,SHOP-DEMO,ADS-1,C-1,ADS,2026-11-10,2026-11-10,25000,VND,ROW-1,1,CAMPAIGN\n";
        using var upload = new MultipartFormDataContent();
        upload.Add(new StringContent("TIKTOK_ADS"), "source");
        upload.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "spend.csv");
        var previewRequest = new HttpRequestMessage(HttpMethod.Post, "/api/growth/imports/preview") { Content = upload };
        previewRequest.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        var previewResponse = await client.SendAsync(previewRequest);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        using var preview = JsonDocument.Parse(await previewResponse.Content.ReadAsStringAsync());
        var batchId = preview.RootElement.GetProperty("batchId").GetString()!;
        var checksum = preview.RootElement.GetProperty("checksum").GetString()!;
        Assert.Equal(1, preview.RootElement.GetProperty("accepted").GetInt32());
        Assert.Equal(2, preview.RootElement.GetProperty("rowResults")[0].GetProperty("line").GetInt32());
        using var persistedRows = JsonDocument.Parse(await client.GetStringAsync($"/api/growth/imports/{batchId}/rows"));
        Assert.Equal("ACCEPTED", persistedRows.RootElement[0].GetProperty("status").GetString());

        var beforeResponse = await client.GetAsync("/api/growth/report?from=2026-11-01&to=2026-11-16");
        Assert.True(beforeResponse.StatusCode == HttpStatusCode.OK, await beforeResponse.Content.ReadAsStringAsync());
        using var before = JsonDocument.Parse(await beforeResponse.Content.ReadAsStringAsync());
        Assert.Equal(1_401_000, before.RootElement.GetProperty("kpis")[0].GetProperty("amountMinor").GetInt64());

        const string key = "growth-import-test-key-1";
        var commit = new HttpRequestMessage(HttpMethod.Post, $"/api/growth/imports/{batchId}/commit") { Content = JsonContent.Create(new { expectedChecksum = checksum }) };
        commit.Headers.Add("Idempotency-Key", key);
        commit.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        var committed = await client.SendAsync(commit);
        Assert.Equal(HttpStatusCode.OK, committed.StatusCode);
        var firstResponse = await committed.Content.ReadAsStringAsync();

        var retry = new HttpRequestMessage(HttpMethod.Post, $"/api/growth/imports/{batchId}/commit") { Content = JsonContent.Create(new { expectedChecksum = checksum }) };
        retry.Headers.Add("Idempotency-Key", key);
        retry.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        var replay = await client.SendAsync(retry);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(firstResponse, await replay.Content.ReadAsStringAsync());
        var conflict = new HttpRequestMessage(HttpMethod.Post, $"/api/growth/imports/{batchId}/commit") { Content = JsonContent.Create(new { expectedChecksum = "different-checksum" }) };
        conflict.Headers.Add("Idempotency-Key", key);
        conflict.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(conflict)).StatusCode);

        using var after = JsonDocument.Parse(await (await client.GetAsync("/api/growth/report?from=2026-11-01&to=2026-11-16")).Content.ReadAsStringAsync());
        Assert.Equal(1_426_000, after.RootElement.GetProperty("kpis")[0].GetProperty("amountMinor").GetInt64());

        var stalePreview = await PreviewSpendAsync(client, "ROW-1", 30_000, 1);
        Assert.Equal(0, stalePreview.GetProperty("accepted").GetInt32());
        Assert.Equal(1, stalePreview.GetProperty("rejected").GetInt32());
        var correction = await PreviewSpendAsync(client, "ROW-1", 30_000, 2);
        Assert.Equal(1, correction.GetProperty("accepted").GetInt32());
        var correctionId = correction.GetProperty("batchId").GetString()!;
        var correctionHash = correction.GetProperty("checksum").GetString()!;
        using var correctionRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/growth/imports/{correctionId}/commit") { Content = JsonContent.Create(new { expectedChecksum = correctionHash }) };
        correctionRequest.Headers.Add("Idempotency-Key", "growth-import-correction-2");
        correctionRequest.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(correctionRequest)).StatusCode);
        using var corrected = JsonDocument.Parse(await (await client.GetAsync("/api/growth/report?from=2026-11-01&to=2026-11-16")).Content.ReadAsStringAsync());
        Assert.Equal(1_431_000, corrected.RootElement.GetProperty("kpis")[0].GetProperty("amountMinor").GetInt64());
    }

    [Fact]
    public async Task ConnectedContractsRequireIntegrationPrincipalAndReplayDoesNotDuplicateProjection()
    {
        using var factory = new GrowthApiFactory();
        using var analyst = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(analyst, "analyst");
        var forbidden = await analyst.PostAsJsonAsync("/internal/contracts/H07/events", new { });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var integration = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(integration, "oms-integration");
        var message = new
        {
            messageId = "MSG-H07-REPLAY-1", contractId = "H07", schemaVersion = 2, kind = "EVENT", source = "OMS", target = "GROWTH",
            legalEntityId = "LE-DEMO", correlationId = "CORR-H07-1", occurredAt = "2026-11-16T08:00:00Z", recordedAt = "2026-11-16T08:00:00Z", idempotencyKey = "IDEM-H07-1",
            data = new { legalEntityId = "LE-DEMO", shopId = "SHOP-DEMO", orderId = "ORDER-H07-1", orderVersion = 1, currency = "VND", channel = "TIKTOK", lines = new[] { new { orderLineId = "LINE-H07-1", skuId = "SKU-1", status = "DELIVERED", qty = "1.25", netMinor = 120_000 } } }
        };
        using var first = await integration.PostAsJsonAsync("/internal/contracts/H07/events", message);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstJson = await first.Content.ReadAsStringAsync();
        using var replay = await integration.PostAsJsonAsync("/internal/contracts/H07/events", message);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(firstJson, await replay.Content.ReadAsStringAsync());

        var reportResponse = await integration.GetAsync("/api/growth/report?from=2026-11-01&to=2026-11-16");
        Assert.True(reportResponse.StatusCode == HttpStatusCode.OK, await reportResponse.Content.ReadAsStringAsync());
        using var report = JsonDocument.Parse(await reportResponse.Content.ReadAsStringAsync());
        Assert.Equal(2, report.RootElement.GetProperty("kpis")[3].GetProperty("value").GetInt32());
    }

    [Fact]
    public async Task FrozenCutoverSurvivesAccountSwitchAndRequiresIndependentApproval()
    {
        using var factory = new GrowthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(client, "admin");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
            await db.ExceptionCases.ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, "CLOSED"));
        }
        var precheck = await PostJsonAsync(client, "/api/growth/sources/TIKTOK_ADS/cutover/precheck", new { targetAuthority = "CONNECTED_ADS", expectedVersion = 1 });
        Assert.True(precheck.IsSuccessStatusCode, await precheck.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/sources/TIKTOK_ADS/cutover/freeze", new { expectedVersion = 2 })).StatusCode);
        using var frozen = JsonDocument.Parse(await client.GetStringAsync("/api/growth/sources"));
        Assert.Equal("FROZEN", frozen.RootElement.GetProperty("mode").GetString());
        Assert.Equal("TIKTOK_ADS", frozen.RootElement.GetProperty("cutover").GetProperty("source").GetString());
        Assert.Equal(3, frozen.RootElement.GetProperty("cutover").GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/sources/TIKTOK_ADS/cutover/reconcile", new { checkpoint = "verified-checkpoint", mappingVersion = 2, expectedVersion = 3 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync(client, "/api/growth/sources/TIKTOK_ADS/cutover/approve", new { expectedVersion = 4 })).StatusCode);
        await LoginAsync(client, "owner");
        using var reloaded = JsonDocument.Parse(await client.GetStringAsync("/api/growth/sources"));
        Assert.Equal("RECONCILED", reloaded.RootElement.GetProperty("cutover").GetProperty("phase").GetString());
        Assert.Equal(2, reloaded.RootElement.GetProperty("mappingVersion").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/sources/TIKTOK_ADS/cutover/approve", new { expectedVersion = 4 })).StatusCode);
        await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/sources/TIKTOK_ADS/cutover/activate", new { expectedVersion = 5 })).StatusCode);
        using var active = JsonDocument.Parse(await client.GetStringAsync("/api/growth/sources"));
        Assert.True(active.RootElement.GetProperty("singleWriter").GetBoolean());
        Assert.Equal("CONNECTED_ADS", active.RootElement.GetProperty("activeWriter").GetString());
    }

    [Fact]
    public async Task ExceptionWorkflowUsesServerRoleAndRejectsStaleVersion()
    {
        using var factory = new GrowthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(client, "analyst");
        var assigned = await TransitionAsync(client, "ASSIGNED", 1);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await TransitionAsync(client, "INVESTIGATING", 1)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await TransitionAsync(client, "INVESTIGATING", 2)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TransitionAsync(client, "PROPOSED", 3)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await TransitionAsync(client, "APPROVED", 4)).StatusCode);

        await LoginAsync(client, "admin");
        var approve = await TransitionAsync(client, "APPROVED", 4);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        using var json = JsonDocument.Parse(await approve.Content.ReadAsStringAsync());
        Assert.Equal("APPROVED", json.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task OfferScenariosPersistAndOnlyCalculateWhenEveryCostIsKnown()
    {
        using var factory = new GrowthApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(client, "analyst");

        var complete = await PostJsonAsync(client, "/api/growth/offer-scenarios", new
        {
            name = "Live campaign test", revenueMinor = 1_000, adsMinor = 100, bookingMinor = 50,
            voucherMinor = 20, commissionMinor = 10, cogsMinor = 300, shippingMinor = 40, feesMinor = 30, currency = "VND"
        });
        Assert.True(complete.StatusCode == HttpStatusCode.Created, await complete.Content.ReadAsStringAsync());
        using var completeJson = JsonDocument.Parse(await complete.Content.ReadAsStringAsync());
        Assert.Equal(450, completeJson.RootElement.GetProperty("contributionMinor").GetInt64());
        var scenarioId = completeJson.RootElement.GetProperty("scenarioId").GetString();

        var partial = await PostJsonAsync(client, "/api/growth/offer-scenarios", new { name = "Missing COGS", revenueMinor = 9_000, currency = "VND" });
        Assert.Equal(HttpStatusCode.Created, partial.StatusCode);
        using var partialJson = JsonDocument.Parse(await partial.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, partialJson.RootElement.GetProperty("contributionMinor").ValueKind);

        var invalid = await PostJsonAsync(client, "/api/growth/offer-scenarios", new { name = "Negative", revenueMinor = 100, adsMinor = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var listResponse = await client.GetAsync("/api/growth/offer-scenarios");
        Assert.True(listResponse.StatusCode == HttpStatusCode.OK, await listResponse.Content.ReadAsStringAsync());
        using var list = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        Assert.Contains(list.RootElement.GetProperty("scenarios").EnumerateArray(), x => x.GetProperty("scenarioId").GetString() == scenarioId);
    }

    [Fact]
    public async Task OptimizationProposalRequiresEvidenceAndIndependentVersionedReview()
    {
        using var factory = new GrowthApiFactory();
        using var author = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(author, "admin");

        var missingEvidence = await PostJsonAsync(author, "/api/growth/optimization-proposals", new { reason = "Tăng ngân sách" });
        Assert.Equal(HttpStatusCode.BadRequest, missingEvidence.StatusCode);

        var created = await PostJsonAsync(author, "/api/growth/optimization-proposals", new { reason = "Thử nghiệm tăng ngân sách", evidence = new[] { "REPORT-2026-11", "BATCH-01" } });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var proposalId = createdJson.RootElement.GetProperty("proposalId").GetString()!;
        Assert.Equal("INSUFFICIENT", createdJson.RootElement.GetProperty("sampleStatus").GetString());

        var selfApproval = await PostJsonAsync(author, $"/api/growth/optimization-proposals/{proposalId}/transition", new { status = "APPROVED", expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, selfApproval.StatusCode);

        using var reviewer = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(reviewer, "finance");
        var approved = await PostJsonAsync(reviewer, $"/api/growth/optimization-proposals/{proposalId}/transition", new { status = "APPROVED", expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        using var approvedJson = JsonDocument.Parse(await approved.Content.ReadAsStringAsync());
        Assert.Equal("APPROVED", approvedJson.RootElement.GetProperty("status").GetString());
        Assert.Equal(2, approvedJson.RootElement.GetProperty("version").GetInt32());

        var stale = await PostJsonAsync(reviewer, $"/api/growth/optimization-proposals/{proposalId}/transition", new { status = "REJECTED", expectedVersion = 1, reason = "Too late" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task ProposalSampleUsesCurrentScopedSpendAndDistinctCompletedOrders()
    {
        using var factory = new GrowthApiFactory();
        using var configured = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ProposalRules:MinimumSpendMinor"] = "500",
                ["ProposalRules:MinimumSampleSize"] = "2",
            })));
        using var client = configured.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await LoginAsync(client, "analyst");
        await using var scope = configured.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
        db.OrderOutcomes.RemoveRange(db.OrderOutcomes);
        db.SpendObservations.RemoveRange(db.SpendObservations);
        var current = DateTimeOffset.UtcNow;
        var date = DateOnly.FromDateTime(current.UtcDateTime);
        db.SpendObservations.Add(new SpendObservation
        {
            LegalEntityId = "LE-DEMO", ShopId = "SHOP-DEMO", Channel = "TIKTOK", Platform = "TIKTOK",
            AccountId = "SAMPLE-ADS", CostType = "ADS", AmountMinor = 500, Currency = "VND",
            PeriodStart = date, PeriodEnd = date, SourceRowId = "SAMPLE-ADS-1", RecordedAt = current, IsCurrent = true
        });
        OrderOutcome Order(string id, string line, string status = "COMPLETED") => new()
        {
            LegalEntityId = "LE-DEMO", ShopId = "SHOP-DEMO", Channel = "TIKTOK",
            OrderId = id, LineId = line, OccurredAt = current, State = status, Currency = "VND",
            SourceRef = "SAMPLE", NetMinor = 100, Revision = 1, IsCurrent = true
        };
        db.OrderOutcomes.AddRange(Order("SAMPLE-1", "L1"), Order("SAMPLE-1", "L2"), Order("SAMPLE-CANCELLED", "L1", "CANCELLED"));
        await db.SaveChangesAsync();
        var body = new { reason = "Verify configured proposal threshold", evidence = new[] { "SAMPLE-ADS-1" } };
        using var insufficient = await PostJsonAsync(client, "/api/growth/optimization-proposals", body);
        Assert.Equal(HttpStatusCode.Created, insufficient.StatusCode);
        using var insufficientJson = JsonDocument.Parse(await insufficient.Content.ReadAsStringAsync());
        Assert.Equal("INSUFFICIENT", insufficientJson.RootElement.GetProperty("sampleStatus").GetString());

        db.OrderOutcomes.Add(Order("SAMPLE-2", "L1", "PAID"));
        await db.SaveChangesAsync();
        using var sufficient = await PostJsonAsync(client, "/api/growth/optimization-proposals", body);
        Assert.Equal(HttpStatusCode.Created, sufficient.StatusCode);
        using var sufficientJson = JsonDocument.Parse(await sufficient.Content.ReadAsStringAsync());
        Assert.Equal("SUFFICIENT", sufficientJson.RootElement.GetProperty("sampleStatus").GetString());
    }

    [Fact]
    public async Task Policy_is_admin_only_versioned_and_invalidates_stale_proposal_approval()
    {
        using var factory = new GrowthApiFactory(); using var client = factory.CreateClient();
        await LoginAsync(client, "analyst");
        object Policy(int version, long? spend = 500, int? sample = 2, int? window = 7) => new { minimumSpendMinor = spend, minimumSampleSize = sample, attributionWindowDays = window, expectedVersion = version, reason = "Approved local test configuration" };
        var denied = await PostJsonAsync(client, "/api/growth/policy", Policy(0));
        Assert.True(denied.StatusCode == HttpStatusCode.Forbidden, await denied.Content.ReadAsStringAsync());
        await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/growth/policy", Policy(0, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/growth/policy", new { expectedVersion = 0, reason = "Spoof test", updatedBy = "spoofed", shopId = "SHOP-OTHER" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/policy", Policy(0))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, "/api/growth/policy", Policy(0))).StatusCode);
        using var configured = JsonDocument.Parse(await client.GetStringAsync("/api/growth/policy"));
        Assert.Equal(1, configured.RootElement.GetProperty("version").GetInt32());
        Assert.Equal("demo-admin", configured.RootElement.GetProperty("updatedBy").GetString());
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
        Assert.Equal("SHOP-DEMO", (await db.GrowthPolicies.AsNoTracking().SingleAsync()).ShopId);
        Assert.Equal(1, await db.AuditRecords.CountAsync(x => x.Action == "POLICY_UPDATED"));
        await LoginAsync(client, "analyst");
        var created = await PostJsonAsync(client, "/api/growth/optimization-proposals", new { reason = "Check policy guard", evidence = new[] { "SOURCE-POLICY" } });
        using var proposal = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = proposal.RootElement.GetProperty("proposalId").GetString();
        Assert.Contains("policy-1", proposal.RootElement.GetProperty("ruleVersion").GetString());
        await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/policy", Policy(1, 1000))).StatusCode);
        await LoginAsync(client, "owner");
        var stale = await PostJsonAsync(client, $"/api/growth/optimization-proposals/{id}/transition", new { status = "APPROVED", expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("RULES_CHANGED", await stale.Content.ReadAsStringAsync());
        await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/policy", Policy(2, null, null, null))).StatusCode);
        await LoginAsync(client, "analyst");
        using var cleared = await PostJsonAsync(client, "/api/growth/optimization-proposals", new { reason = "Unknown thresholds stay insufficient", evidence = new[] { "SOURCE-UNKNOWN" } });
        using var clearedJson = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync());
        Assert.Equal("INSUFFICIENT", clearedJson.RootElement.GetProperty("sampleStatus").GetString());
    }

    [Fact]
    public async Task Attribution_uses_configured_policy_version_window_and_event_evidence()
    {
        using var factory = new GrowthApiFactory(); using var client = factory.CreateClient(); await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/policy", new { minimumSpendMinor = 500, minimumSampleSize = 2, attributionWindowDays = 7, expectedVersion = 0, reason = "Test evidence policy" })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
            db.CampaignMappings.Add(new CampaignMapping { LegalEntityId = "LE-DEMO", ShopId = "SHOP-DEMO", Channel = "TIKTOK", Platform = "TIKTOK", AccountId = "ADS-POLICY", ExternalId = "C-POLICY", Name = "Policy campaign" });
            db.OrderOutcomes.Add(new OrderOutcome { LegalEntityId = "LE-DEMO", ShopId = "SHOP-DEMO", Channel = "TIKTOK", OrderId = "POLICY-ORDER", LineId = "POLICY-LINE", State = "PAID", NetMinor = 100, Currency = "VND", OccurredAt = DateTimeOffset.UtcNow, SourceRef = "SOURCE-POLICY" });
            db.ConversionEvents.Add(new ConversionEvent { LegalEntityId = "LE-DEMO", ShopId = "SHOP-DEMO", Channel = "TIKTOK", Platform = "TIKTOK", MeasurementSource = "SERVER", EventId = "EVENT-POLICY", CampaignId = "C-POLICY", Currency = "VND", OccurredAt = DateTimeOffset.UtcNow.AddMinutes(-2), OrderId = "POLICY-ORDER", OrderOccurredAt = DateTimeOffset.UtcNow.AddMinutes(-1), SourceReference = "POLICY source" });
            await db.SaveChangesAsync();
        }
        async Task<HttpResponseMessage> Assign(int window, int version)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/growth/attribution/assign") { Content = JsonContent.Create(new { orderId = "POLICY-ORDER", campaignId = "C-POLICY", signalType = "EVENT", evidenceRef = "EVENT-POLICY", model = "LAST_NON_DIRECT", policyVersion = version, weightBasisPoints = 10000, windowDays = window }) };
            request.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client)); request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString()); return await client.SendAsync(request);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await Assign(30, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Assign(7, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Assign(7, 1)).StatusCode);
        using var report = JsonDocument.Parse(await client.GetStringAsync("/api/growth/attribution"));
        Assert.Equal("CONFIGURED_MANUAL", report.RootElement.GetProperty("policy").GetProperty("status").GetString());
        Assert.Equal(7, report.RootElement.GetProperty("policy").GetProperty("windowDays").GetInt32());
    }

    [Fact]
    public async Task Conversion_replay_checks_currency_and_reserves_duplicate_keys_without_extra_events()
    {
        using var factory = new GrowthApiFactory(); using var client = factory.CreateClient(); await LoginAsync(client, "analyst");
        var at = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        object Body(string currency = "VND") => new { platform = "TIKTOK", measurementSource = "SERVER", eventId = "REPLAY-CURRENCY", campaignId = "C-REPLAY", valueMinor = 100, currency, occurredAt = at, clickId = "CLICK-1" };
        async Task<HttpResponseMessage> Send(object body, string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/growth/conversions/ingest") { Content = JsonContent.Create(body) };
            request.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client)); request.Headers.Add("Idempotency-Key", key); return await client.SendAsync(request);
        }
        using var first = await Send(Body(" vnd "), "CONV-1"); Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstJson = await first.Content.ReadAsStringAsync();
        using var replay = await Send(Body(), "CONV-1"); Assert.Equal(firstJson, await replay.Content.ReadAsStringAsync());
        using var changed = await Send(Body("USD"), "CONV-2"); Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        using var duplicate = await Send(Body(), "CONV-2"); Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode); Assert.Contains("DUPLICATE", await duplicate.Content.ReadAsStringAsync());
        using var reused = await Send(Body("USD"), "CONV-2"); Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
        using var invalid = await Send(Body("V1D"), "CONV-3"); Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
        var stored = await db.ConversionEvents.SingleAsync(x => x.EventId == "REPLAY-CURRENCY"); Assert.Equal("VND", stored.Currency);
        Assert.Equal(2, await db.IdempotencyRecords.CountAsync(x => x.Key.StartsWith("CONV-")));
    }

    [Fact]
    public async Task Conversion_dedup_uses_platform_measurement_source_and_event_id_together()
    {
        using var factory=new GrowthApiFactory();using var client=factory.CreateClient();await LoginAsync(client,"analyst");var at=DateTimeOffset.UtcNow.AddMinutes(-5);
        async Task<string> Send(string platform,string source,string key){using var request=new HttpRequestMessage(HttpMethod.Post,"/api/growth/conversions/ingest"){Content=JsonContent.Create(new{platform,measurementSource=source,eventId="SHARED-EXTERNAL-ID",campaignId="C-SCOPE",valueMinor=100,currency="VND",occurredAt=at})};request.Headers.Add("X-CSRF-TOKEN",await CsrfAsync(client));request.Headers.Add("Idempotency-Key",key);var response=await client.SendAsync(request);Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());return await response.Content.ReadAsStringAsync();}
        Assert.Contains("ACCEPTED",await Send("TIKTOK","SERVER","KEY-A"));Assert.Contains("DUPLICATE",await Send("TIKTOK","SERVER","KEY-B"));Assert.Contains("ACCEPTED",await Send("TIKTOK","BROWSER","KEY-C"));Assert.Contains("ACCEPTED",await Send("META","SERVER","KEY-D"));
        using var scope=factory.Services.CreateScope();var db=scope.ServiceProvider.GetRequiredService<GrowthDbContext>();Assert.Equal(3,await db.ConversionEvents.CountAsync(x=>x.EventId=="SHARED-EXTERNAL-ID"));
    }

    [Fact]
    public async Task Manual_attribution_rejects_ambiguous_or_foreign_evidence_and_preserves_replay_and_weight_cap()
    {
        using var factory = new GrowthApiFactory(); using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/growth/attribution/evidence?orderId=MANUAL-ORDER")).StatusCode);
        await LoginAsync(client, "admin");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/growth/policy", new { minimumSpendMinor = 500, minimumSampleSize = 2, attributionWindowDays = 7, expectedVersion = 0, reason = "Manual evidence tests" })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
            foreach (var campaign in new[] { "C-MANUAL", "C-MANUAL-2" })
                db.CampaignMappings.Add(new CampaignMapping { LegalEntityId = "LE-DEMO", ShopId = "SHOP-DEMO", Channel = "TIKTOK", Platform = "TIKTOK", AccountId = "ADS-MANUAL", ExternalId = campaign, Name = campaign });
            db.OrderOutcomes.Add(new OrderOutcome { LegalEntityId = "LE-DEMO", ShopId = "SHOP-DEMO", Channel = "TIKTOK", OrderId = "MANUAL-ORDER", LineId = "MANUAL-LINE", State = "PAID", NetMinor = 100, Currency = "VND", OccurredAt = DateTimeOffset.UtcNow, SourceRef = "MANUAL-SOURCE" });
            ConversionEvent Event(string id, string campaign = "C-MANUAL", string currency = "VND", string platform = "TIKTOK", string source = "SERVER", string shop = "SHOP-DEMO") => new() { LegalEntityId = "LE-DEMO", ShopId = shop, Channel = "TIKTOK", Platform = platform, MeasurementSource = source, EventId = id, CampaignId = campaign, Currency = currency, OccurredAt = DateTimeOffset.UtcNow.AddMinutes(-2), OrderId = "MANUAL-ORDER", OrderOccurredAt = DateTimeOffset.UtcNow.AddMinutes(-1), SourceReference = "MANUAL source" };
            db.ConversionEvents.AddRange(Event("MANUAL-VALID"), Event("MANUAL-USD", currency: "USD"), Event("MANUAL-WRONG", platform: "META"), Event("MANUAL-AMBIGUOUS"), Event("MANUAL-AMBIGUOUS", source: "BROWSER"), Event("MANUAL-FOREIGN", shop: "SHOP-OTHER"), Event("MANUAL-VALID-2", "C-MANUAL-2"));
            await db.SaveChangesAsync();
        }
        await LoginAsync(client, "analyst");
        using var candidates = JsonDocument.Parse(await client.GetStringAsync("/api/growth/attribution/evidence?orderId=MANUAL-ORDER"));
        var ids = candidates.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("eventId").GetString()).ToArray();
        Assert.Equal(2, ids.Length); Assert.Contains("MANUAL-VALID", ids); Assert.Contains("MANUAL-VALID-2", ids);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/growth/attribution/evidence?orderId=OTHER-ORDER")).StatusCode);
        async Task<HttpResponseMessage> Assign(string evidence, string key, int weight = 2500, string campaign = "C-MANUAL")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/growth/attribution/assign") { Content = JsonContent.Create(new { orderId = "MANUAL-ORDER", campaignId = campaign, signalType = "EVENT", evidenceRef = evidence, model = "LAST_NON_DIRECT", policyVersion = 1, weightBasisPoints = weight, windowDays = 7 }) };
            request.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client)); request.Headers.Add("Idempotency-Key", key); return await client.SendAsync(request);
        }
        foreach (var id in new[] { "MANUAL-USD", "MANUAL-WRONG", "MANUAL-AMBIGUOUS", "MANUAL-FOREIGN", "MISSING-EVENT" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Assign(id, id)).StatusCode);
        using var first = await Assign("MANUAL-VALID", "MANUAL-KEY"); Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstJson = await first.Content.ReadAsStringAsync();
        using var replay = await Assign("MANUAL-VALID", "MANUAL-KEY"); Assert.Equal(firstJson, await replay.Content.ReadAsStringAsync());
        using var changedKey = await Assign("MANUAL-VALID", "MANUAL-NEW-KEY"); Assert.Equal(HttpStatusCode.Conflict, changedKey.StatusCode); Assert.Contains("ALREADY_ATTRIBUTED", await changedKey.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await Assign("MANUAL-VALID-2", "MANUAL-OVER", 8000, "C-MANUAL-2")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Assign("MANUAL-VALID-2", "MANUAL-REST", 7500, "C-MANUAL-2")).StatusCode);
        await LoginAsync(client, "finance");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/growth/attribution/evidence?orderId=MANUAL-ORDER")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Assign("MANUAL-VALID", "MANUAL-DENIED")).StatusCode);
        using var finalScope = factory.Services.CreateScope(); var finalDb = finalScope.ServiceProvider.GetRequiredService<GrowthDbContext>();
        Assert.Equal(2, await finalDb.AttributionAssignments.CountAsync(x => x.OrderId == "MANUAL-ORDER"));
        Assert.Equal(10000, await finalDb.AttributionAssignments.Where(x => x.OrderId == "MANUAL-ORDER").SumAsync(x => x.WeightBasisPoints));
        Assert.Equal(2, await finalDb.AuditRecords.CountAsync(x => x.Action == "ATTRIBUTION_ASSIGN" && x.ResourceId == "MANUAL-ORDER"));
        Assert.Equal(2, await finalDb.IdempotencyRecords.CountAsync(x => x.Key.StartsWith("MANUAL-")));
    }

    [Fact]
    public async Task AttributionCanBeRevokedWithAuditAndReassignedWithoutDeletingHistory()
    {
        using var factory=new GrowthApiFactory();using var client=factory.CreateClient();await LoginAsync(client,"admin");
        int id;DateTimeOffset computed;
        using(var scope=factory.Services.CreateScope()) {
            var db=scope.ServiceProvider.GetRequiredService<GrowthDbContext>();await CompleteDemoSeed.InitializeAsync(db);
            var item=await db.AttributionAssignments.SingleAsync(x=>x.OrderId=="DEMO-V2-ORDER-0");id=item.Id;computed=item.ComputedAt;
        }
        var policy=await client.GetFromJsonAsync<JsonElement>("/api/growth/policy");
        var saved=await PostJsonAsync(client,"/api/growth/policy",new{minimumSpendMinor=500,minimumSampleSize=2,attributionWindowDays=7,expectedVersion=policy.GetProperty("version").GetInt32(),reason="Confirmed local rule"});saved.EnsureSuccessStatusCode();
        var version=(await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32();
        async Task<HttpResponseMessage> Revoke(string key,string reason,DateTimeOffset at){using var request=new HttpRequestMessage(HttpMethod.Post,$"/api/growth/attribution/{id}/revoke"){Content=JsonContent.Create(new{expectedComputedAt=at,reason})};request.Headers.Add("Idempotency-Key",key);request.Headers.Add("X-CSRF-TOKEN",await CsrfAsync(client));return await client.SendAsync(request);}
        Assert.Equal(HttpStatusCode.Conflict,(await Revoke("stale-revoke","Check",computed.AddSeconds(1))).StatusCode);
        var first=await Revoke("revoke-test","Incorrect source; verify again",computed);Assert.Equal(HttpStatusCode.OK,first.StatusCode);
        var replay=await Revoke("revoke-test","Incorrect source; verify again",computed);Assert.Equal(await first.Content.ReadAsStringAsync(),await replay.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict,(await Revoke("revoke-test","Changed reason",computed)).StatusCode);
        using var assign=new HttpRequestMessage(HttpMethod.Post,"/api/growth/attribution/assign"){Content=JsonContent.Create(new{orderId="DEMO-V2-ORDER-0",campaignId="DEMO-V2-CAM-0",signalType="EVENT",evidenceRef="DEMO-V2-EVENT-0",model="LAST_NON_DIRECT",policyVersion=version,weightBasisPoints=10000,windowDays=7})};assign.Headers.Add("X-CSRF-TOKEN",await CsrfAsync(client));assign.Headers.Add("Idempotency-Key","reassign-test");
        var reassigned=await client.SendAsync(assign);Assert.True(reassigned.IsSuccessStatusCode,await reassigned.Content.ReadAsStringAsync());
        using(var scope=factory.Services.CreateScope()) {
            var db=scope.ServiceProvider.GetRequiredService<GrowthDbContext>();var history=await db.AttributionAssignments.Where(x=>x.OrderId=="DEMO-V2-ORDER-0").ToListAsync();Assert.Equal(2,history.Count);Assert.Single(history.Where(x=>x.RevokedAt is not null));Assert.Single(history.Where(x=>x.RevokedAt is null));Assert.Equal(1,await db.AuditRecords.CountAsync(x=>x.Action=="ATTRIBUTION_REVOKED"&&x.ResourceId=="DEMO-V2-ORDER-0"));
        }
        await LoginAsync(client,"finance");Assert.Equal(HttpStatusCode.Forbidden,(await Revoke("forbidden-revoke","Check",computed)).StatusCode);
    }

    private static async Task<HttpResponseMessage> TransitionAsync(HttpClient client, string status, int expectedVersion)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/growth/exceptions/GRO-EX-DEMO-001/transition")
        {
            Content = JsonContent.Create(new { status, expectedVersion, verifiedOutcome = (string?)null, evidence = Array.Empty<string>(), note = "integration test" })
        };
        request.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task LoginAsync(HttpClient client, string account)
    {
        var token = await CsrfAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/demo-login") { Content = JsonContent.Create(new { account }) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<string> CsrfAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("requestToken").GetString()!;
    }

    private static async Task<JsonElement> PreviewSpendAsync(HttpClient client, string sourceRowId, long amount, int revision)
    {
        var csv = $"channel,shopId,accountId,campaignId,costType,periodStart,periodEnd,amountMinor,currency,sourceRowId,sourceRevision,grain\nTIKTOK,SHOP-DEMO,ADS-1,C-1,ADS,2026-11-10,2026-11-10,{amount},VND,{sourceRowId},{revision},CAMPAIGN\n";
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent("TIKTOK_ADS"), "source");
        content.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "spend.csv");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/growth/imports/preview") { Content = content };
        request.Headers.Add("X-CSRF-TOKEN", await CsrfAsync(client));
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

}

internal sealed class GrowthApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"growth-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:GrowthDb"] = $"Data Source={_databasePath};Pooling=False"
        }));
        builder.ConfigureServices(services => services.AddDataProtection().UseEphemeralDataProtectionProvider());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath)) File.Delete(_databasePath);
    }

}
