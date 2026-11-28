using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Growth.Api.Security;
using Growth.Domain;
using Growth.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Growth.Api.Controllers;

[ApiController, Authorize, Route("api/growth")]
public sealed class AttributionController(GrowthDbContext db, CurrentActor actor) : ControllerBase
{
    private (string Le, string Shop, string Channel) Scope => (actor.LegalEntities.First(), actor.Shops.First(), actor.Channels.First());

    [HttpGet("campaign-mappings")]
    public async Task<IActionResult> Campaigns(CancellationToken ct)
    {
        var (le, shop, channel) = Scope;
        var items = await db.CampaignMappings.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel).Select(x => new { platform = x.Platform, accountId = x.AccountId, externalId = x.ExternalId, name = x.Name, version = x.Version }).ToListAsync(ct);
        return Ok(new { items });
    }

    [HttpPost("campaign-mappings")]
    public async Task<IActionResult> MapCampaign([FromBody] CampaignMappingRequest request, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin");
        if (string.IsNullOrWhiteSpace(request.Platform) || string.IsNullOrWhiteSpace(request.AccountId) || string.IsNullOrWhiteSpace(request.ExternalId) || string.IsNullOrWhiteSpace(request.Name)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Platform, accountId, externalId và name là bắt buộc." });
        var (le, shop, channel) = Scope;
        var item = await db.CampaignMappings.SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.Platform == request.Platform && x.AccountId == request.AccountId && x.ExternalId == request.ExternalId, ct);
        if (item is null)
        {
            item = new CampaignMapping { LegalEntityId = le, ShopId = shop, Channel = channel, Platform = request.Platform, AccountId = request.AccountId, ExternalId = request.ExternalId, Name = request.Name.Trim() };
            db.CampaignMappings.Add(item);
        }
        else
        {
            if (request.ExpectedVersion != item.Version) return Conflict(new { code = "VERSION_CONFLICT", version = item.Version });
            item.Name = request.Name.Trim(); item.Version++;
        }
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "CAMPAIGN_MAPPING_UPSERT", Resource = "CampaignMapping", ResourceId = request.ExternalId, Scope = $"{le}/{shop}/{channel}", At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(request) });
        await db.SaveChangesAsync(ct);
        return Ok(new { platform = item.Platform, accountId = item.AccountId, externalId = item.ExternalId, name = item.Name, version = item.Version });
    }

    [HttpPost("conversions/ingest")]
    public async Task<IActionResult> IngestConversion([FromBody] ConversionRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin", "Integration");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || string.IsNullOrWhiteSpace(request.EventId) || string.IsNullOrWhiteSpace(request.Platform) || string.IsNullOrWhiteSpace(request.MeasurementSource) || string.IsNullOrWhiteSpace(request.Currency)) return BadRequest(new { code = "VALIDATION_ERROR", message = "EventId, platform, measurementSource, currency và Idempotency-Key là bắt buộc." });
        var (le, shop, channel) = Scope;
        var scopeKey = $"{le}/{shop}/{channel}"; var hash = Hash(JsonSerializer.Serialize(request));
        var existingKey = await db.IdempotencyRecords.SingleOrDefaultAsync(x => x.ScopeKey == scopeKey && x.Key == idempotencyKey, ct);
        if (existingKey is not null) return existingKey.PayloadHash == hash ? Content(existingKey.ResultJson, "application/json") : Conflict(new { code = "IDEMPOTENCY_CONFLICT" });
        var existing = await db.ConversionEvents.SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.Platform == request.Platform && x.MeasurementSource == request.MeasurementSource && x.EventId == request.EventId, ct);
        if (existing is not null)
        {
            var same = existing.CampaignId == request.CampaignId && existing.ValueMinor == request.ValueMinor && existing.ClickId == request.ClickId && existing.OccurredAt == request.OccurredAt;
            if (!same) return Conflict(new { code = "IDEMPOTENCY_CONFLICT", message = "Event ID tồn tại với payload khác." });
            return Ok(new { eventId = existing.EventId, status = "DUPLICATE" });
        }
        var item = new ConversionEvent { LegalEntityId = le, ShopId = shop, Channel = channel, Platform = request.Platform, MeasurementSource = request.MeasurementSource, EventId = request.EventId, CampaignId = request.CampaignId, ValueMinor = request.ValueMinor, Currency = request.Currency.ToUpperInvariant(), OccurredAt = request.OccurredAt, ClickId = request.ClickId };
        var response = new { eventId = item.EventId, status = "ACCEPTED" };
        db.ConversionEvents.Add(item); db.IdempotencyRecords.Add(new IdempotencyRecord { ScopeKey = scopeKey, Key = idempotencyKey, PayloadHash = hash, ResultJson = JsonSerializer.Serialize(response), CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        return Ok(response);
    }

    [HttpPost("attribution/assign")]
    public async Task<IActionResult> Assign([FromBody] AttributionRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || request.WeightBasisPoints is < 1 or > 10000 || request.WindowDays is < 1 or > 365 || string.IsNullOrWhiteSpace(request.EvidenceRef)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Cần evidence, cửa sổ hợp lệ, weight 1–10000 và Idempotency-Key." });
        var (le, shop, channel) = Scope; var scopeKey = $"{le}/{shop}/{channel}"; var hash = Hash(JsonSerializer.Serialize(request));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var oldKey = await db.IdempotencyRecords.SingleOrDefaultAsync(x => x.ScopeKey == scopeKey && x.Key == idempotencyKey, ct);
        if (oldKey is not null) { if (oldKey.PayloadHash != hash) return Conflict(new { code = "IDEMPOTENCY_CONFLICT" }); await tx.CommitAsync(ct); return Content(oldKey.ResultJson, "application/json"); }
        if (!await db.OrderOutcomes.AnyAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == request.OrderId && x.IsCurrent, ct)) return NotFound(new { code = "NOT_FOUND", message = "Order không nằm trong phạm vi." });
        if (!await db.CampaignMappings.AnyAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.ExternalId == request.CampaignId, ct)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Campaign chưa được mapping trong scope này." });
        if (request.SignalType == "EVENT" && !await db.ConversionEvents.AnyAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.EventId == request.EvidenceRef && x.CampaignId == request.CampaignId, ct)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Conversion event không khớp campaign/scope." });
        var total = await db.AttributionAssignments.Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == request.OrderId && x.Model == request.Model).SumAsync(x => x.WeightBasisPoints, ct);
        if (total + request.WeightBasisPoints > 10000) return Conflict(new { code = "VERSION_CONFLICT", message = "Tổng trọng số attribution trong model vượt 100%." });
        var item = new AttributionAssignment { LegalEntityId = le, ShopId = shop, Channel = channel, OrderId = request.OrderId, CampaignId = request.CampaignId, SignalType = request.SignalType, EvidenceRef = request.EvidenceRef, Model = request.Model, PolicyVersion = request.PolicyVersion, WeightBasisPoints = request.WeightBasisPoints, WindowDays = request.WindowDays, ComputedAt = DateTimeOffset.UtcNow };
        var response = new { orderId = item.OrderId, campaignId = item.CampaignId, weightBasisPoints = item.WeightBasisPoints, policyVersion = item.PolicyVersion, status = "ATTRIBUTED" };
        db.AttributionAssignments.Add(item); db.IdempotencyRecords.Add(new IdempotencyRecord { ScopeKey = scopeKey, Key = idempotencyKey, PayloadHash = hash, ResultJson = JsonSerializer.Serialize(response), CreatedAt = DateTimeOffset.UtcNow });
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "ATTRIBUTION_ASSIGN", Resource = "AttributionAssignment", ResourceId = request.OrderId, Scope = scopeKey, At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(request) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(response);
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}

public sealed record CampaignMappingRequest(string Platform, string AccountId, string ExternalId, string Name, int? ExpectedVersion);
public sealed record ConversionRequest(string Platform, string MeasurementSource, string EventId, string? CampaignId, long? ValueMinor, string Currency, DateTimeOffset OccurredAt, string? ClickId);
public sealed record AttributionRequest(string OrderId, string CampaignId, string SignalType, string EvidenceRef, string Model, int PolicyVersion, int WeightBasisPoints, int WindowDays);
