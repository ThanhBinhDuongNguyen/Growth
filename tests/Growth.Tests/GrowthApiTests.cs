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
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/growth/report")).StatusCode);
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

        var reportResponse = await integration.GetAsync("/api/growth/report");
        Assert.True(reportResponse.StatusCode == HttpStatusCode.OK, await reportResponse.Content.ReadAsStringAsync());
        using var report = JsonDocument.Parse(await reportResponse.Content.ReadAsStringAsync());
        Assert.Equal(2, report.RootElement.GetProperty("kpis")[3].GetProperty("value").GetInt32());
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
