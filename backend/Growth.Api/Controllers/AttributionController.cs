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
        if (request.Currency.Trim().Length != 3 || !request.Currency.Trim().All(char.IsAsciiLetter) || request.OccurredAt == default)
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Currency cần mã 3 chữ cái và thời điểm event hợp lệ." });
        request = request with { Currency = request.Currency.Trim().ToUpperInvariant() };
        var (le, shop, channel) = Scope;
        if (request.OrderId is not null || request.OrderOccurredAt is not null || request.SourceReference is not null)
        {
            if (string.IsNullOrWhiteSpace(request.OrderId) || request.OrderId.Length > 200 || request.OrderOccurredAt is null || string.IsNullOrWhiteSpace(request.SourceReference) || request.SourceReference.Length > 1000)
                return BadRequest(new { code = "SOURCE_LINK_REQUIRED", message = "Cần mã đơn, thời điểm đặt đơn gốc và tham chiếu chứng từ nguồn để nối event." });
            var orderRows = await db.OrderOutcomes.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == request.OrderId && x.IsCurrent).ToListAsync(ct);
            if (orderRows.Count == 0) return NotFound(new { code = "ORDER_NOT_FOUND", message = "Không có đơn trong scope hiện tại." });
            if (orderRows.Any(x => x.Currency != request.Currency) || orderRows.Any(x => request.OrderOccurredAt > x.OccurredAt))
                return BadRequest(new { code = "INVALID_ORDER_SOURCE", message = "Tiền tệ hoặc thời điểm đặt đơn gốc không phù hợp với snapshot đơn hiện hành." });
        }
        var scopeKey = $"{le}/{shop}/{channel}"; var hash = Hash(request.OrderId is null && request.OrderOccurredAt is null && request.SourceReference is null ? JsonSerializer.Serialize(new { request.Platform, request.MeasurementSource, request.EventId, request.CampaignId, request.ValueMinor, request.Currency, request.OccurredAt, request.ClickId }) : JsonSerializer.Serialize(request));
        var existingKey = await db.IdempotencyRecords.SingleOrDefaultAsync(x => x.ScopeKey == scopeKey && x.Key == idempotencyKey, ct);
        if (existingKey is not null) return existingKey.PayloadHash == hash ? Content(existingKey.ResultJson, "application/json") : Conflict(new { code = "IDEMPOTENCY_CONFLICT" });
        var existing = await db.ConversionEvents.SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.Platform == request.Platform && x.MeasurementSource == request.MeasurementSource && x.EventId == request.EventId, ct);
        if (existing is not null)
        {
            var same = existing.CampaignId == request.CampaignId && existing.ValueMinor == request.ValueMinor && existing.ClickId == request.ClickId && existing.OccurredAt == request.OccurredAt && existing.Currency == request.Currency && existing.OrderId == request.OrderId && existing.OrderOccurredAt == request.OrderOccurredAt && existing.SourceReference == request.SourceReference;
            if (!same) return Conflict(new { code = "IDEMPOTENCY_CONFLICT", message = "Event ID tồn tại với payload khác." });
            var duplicate = new { eventId = existing.EventId, status = "DUPLICATE" };
            db.IdempotencyRecords.Add(new IdempotencyRecord { ScopeKey = scopeKey, Key = idempotencyKey, PayloadHash = hash, ResultJson = JsonSerializer.Serialize(duplicate), CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
            return Ok(duplicate);
        }
        var item = new ConversionEvent { LegalEntityId = le, ShopId = shop, Channel = channel, Platform = request.Platform, MeasurementSource = request.MeasurementSource, EventId = request.EventId, CampaignId = request.CampaignId, ValueMinor = request.ValueMinor, Currency = request.Currency.ToUpperInvariant(), OccurredAt = request.OccurredAt, ClickId = request.ClickId, OrderId = request.OrderId, OrderOccurredAt = request.OrderOccurredAt, SourceReference = request.SourceReference };
        var response = new { eventId = item.EventId, status = "ACCEPTED" };
        db.ConversionEvents.Add(item); db.IdempotencyRecords.Add(new IdempotencyRecord { ScopeKey = scopeKey, Key = idempotencyKey, PayloadHash = hash, ResultJson = JsonSerializer.Serialize(response), CreatedAt = DateTimeOffset.UtcNow });
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "CONVERSION_SOURCE_INGESTED", Resource = "ConversionEvent", ResourceId = item.EventId, Scope = scopeKey, At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(request) });
        await db.SaveChangesAsync(ct);
        return Ok(response);
    }

    [HttpGet("attribution/evidence")]
    public async Task<IActionResult> Evidence([FromQuery] string orderId, CancellationToken ct)
    {
        var (le, shop, channel) = Scope;
        var orders = await db.OrderOutcomes.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == orderId && x.IsCurrent).ToListAsync(ct);
        if (orders.Count == 0) return NotFound(new { code = "NOT_FOUND", message = "Order không nằm trong phạm vi." });
        var currencies = orders.Select(x => x.Currency).Distinct().ToArray();
        if (currencies.Length != 1) return Conflict(new { code = "CURRENCY_MISMATCH", message = "Order có nhiều tiền tệ; chưa có quy tắc FX để gán." });
        var mappings = await db.CampaignMappings.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel).ToListAsync(ct);
        var events = await db.ConversionEvents.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel).ToListAsync(ct);
        var policy = await db.GrowthPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        // Event references and campaign IDs do not store account/source keys in assignments: ambiguous identities must stay unassigned.
        var items = events.GroupBy(x => new { x.EventId, x.CampaignId }).Where(g => g.Count() == 1).Select(g => g.Single())
            .Where(x => policy?.AttributionWindowDays is int window && AttributionEvidenceRules.Matches(x, orderId, currencies[0], window) && x.OrderOccurredAt <= orders.Min(o => o.OccurredAt) && mappings.Count(m => m.ExternalId == x.CampaignId) == 1 && mappings.Any(m => m.ExternalId == x.CampaignId && m.Platform == x.Platform))
            .OrderByDescending(x => x.OccurredAt)
            .Select(x => new { x.EventId, x.CampaignId, x.Platform, x.MeasurementSource, x.OccurredAt, x.Currency, x.OrderId, x.OrderOccurredAt, x.SourceReference }).ToArray();
        var assignments = await db.AttributionAssignments.AsNoTracking().Where(x=>x.LegalEntityId==le && x.ShopId==shop && x.Channel==channel && x.OrderId==orderId && x.RevokedAt==null).Select(x=>new {x.Id,x.CampaignId,x.WeightBasisPoints,x.ComputedAt,x.EvidenceRef}).ToArrayAsync(ct);
        return Ok(new { items, assignments, policy = new { version = policy?.Version ?? 0, model = policy?.AttributionModel ?? "LAST_NON_DIRECT", windowDays = policy?.AttributionWindowDays, timeBasis = AttributionEvidenceRules.TimeBasis } });
    }

    [HttpPost("attribution/assign")]
    public async Task<IActionResult> Assign([FromBody] AttributionRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin");
        if (string.IsNullOrWhiteSpace(request.OrderId) || string.IsNullOrWhiteSpace(request.CampaignId) || string.IsNullOrWhiteSpace(request.Model) || string.IsNullOrWhiteSpace(request.SignalType) || request.PolicyVersion < 1 || string.IsNullOrWhiteSpace(idempotencyKey) || request.WeightBasisPoints is < 1 or > 10000 || request.WindowDays is < 1 or > 365 || string.IsNullOrWhiteSpace(request.EvidenceRef)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Cần evidence, cửa sổ hợp lệ, weight 1–10000 và Idempotency-Key." });
        var (le, shop, channel) = Scope; var scopeKey = $"{le}/{shop}/{channel}"; var hash = Hash(JsonSerializer.Serialize(request));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var oldKey = await db.IdempotencyRecords.SingleOrDefaultAsync(x => x.ScopeKey == scopeKey && x.Key == idempotencyKey, ct);
        if (oldKey is not null) { if (oldKey.PayloadHash != hash) return Conflict(new { code = "IDEMPOTENCY_CONFLICT" }); await tx.CommitAsync(ct); return Content(oldKey.ResultJson, "application/json"); }
        if (!await db.OrderOutcomes.AnyAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == request.OrderId && x.IsCurrent, ct)) return NotFound(new { code = "NOT_FOUND", message = "Order không nằm trong phạm vi." });
        var mappings = await db.CampaignMappings.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.ExternalId == request.CampaignId).ToListAsync(ct);
        if (mappings.Count != 1) return BadRequest(new { code = "AMBIGUOUS_CAMPAIGN", message = "Campaign chưa có mapping duy nhất trong scope này." });
        if (request.SignalType == "EVENT")
        {
            var evidence = await db.ConversionEvents.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.EventId == request.EvidenceRef && x.CampaignId == request.CampaignId).ToListAsync(ct);
            if (evidence.Count != 1 || evidence[0].Platform != mappings[0].Platform)
                return BadRequest(new { code = "INVALID_EVIDENCE", message = "Event phải xác định duy nhất và khớp nền tảng/campaign trong scope." });
            if (!AttributionEvidenceRules.Matches(evidence[0], request.OrderId, evidence[0].Currency, request.WindowDays))
                return BadRequest(new { code = "INVALID_EVIDENCE_WINDOW_OR_ORDER", message = "Event cần nối đúng đơn, có chứng từ nguồn và nằm trong cửa sổ UTC trước thời điểm đặt đơn gốc." });
            var orderRows = await db.OrderOutcomes.AsNoTracking().Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == request.OrderId && x.IsCurrent).ToListAsync(ct);
            if (orderRows.Any(x => evidence[0].OrderOccurredAt > x.OccurredAt))
                return BadRequest(new { code = "INVALID_ORDER_SOURCE", message = "Thời điểm đặt đơn gốc phải trước hoặc bằng snapshot OMS hiện hành." });
            var currencies = orderRows.Select(x => x.Currency).Distinct().ToList();
            if (currencies.Count != 1 || currencies[0] != evidence[0].Currency)
                return BadRequest(new { code = "CURRENCY_MISMATCH", message = "Event và order khác tiền tệ; chưa có quy tắc FX để gán." });
        }
        var policy = await db.GrowthPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (policy is null || (policy.AttributionWindowDays is null || request.PolicyVersion != policy.Version || request.WindowDays != policy.AttributionWindowDays || request.Model != policy.AttributionModel || request.SignalType != "EVENT"))
            return Conflict(new { code = "POLICY_MISMATCH", message = "Cần cấu hình attribution hiện hành và event evidence hợp lệ. Tải lại policy/version trước khi gán." });
        if (await db.AttributionAssignments.AnyAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == request.OrderId && x.Model == request.Model && x.CampaignId == request.CampaignId && x.RevokedAt == null, ct))
            return Conflict(new { code = "ALREADY_ATTRIBUTED", message = "Order đã có gán cho campaign/model này. Không ghi trùng hoặc thay lịch sử." });
        var total = await db.AttributionAssignments.Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.OrderId == request.OrderId && x.Model == request.Model && x.RevokedAt == null).SumAsync(x => x.WeightBasisPoints, ct);
        if (total + request.WeightBasisPoints > 10000) return Conflict(new { code = "VERSION_CONFLICT", message = "Tổng trọng số attribution trong model vượt 100%." });
        var item = new AttributionAssignment { LegalEntityId = le, ShopId = shop, Channel = channel, OrderId = request.OrderId, CampaignId = request.CampaignId, SignalType = request.SignalType, EvidenceRef = request.EvidenceRef, Model = request.Model, PolicyVersion = request.PolicyVersion, WeightBasisPoints = request.WeightBasisPoints, WindowDays = request.WindowDays, ComputedAt = DateTimeOffset.UtcNow };
        var response = new { orderId = item.OrderId, campaignId = item.CampaignId, weightBasisPoints = item.WeightBasisPoints, policyVersion = item.PolicyVersion, status = "ATTRIBUTED" };
        db.AttributionAssignments.Add(item); db.IdempotencyRecords.Add(new IdempotencyRecord { ScopeKey = scopeKey, Key = idempotencyKey, PayloadHash = hash, ResultJson = JsonSerializer.Serialize(response), CreatedAt = DateTimeOffset.UtcNow });
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "ATTRIBUTION_ASSIGN", Resource = "AttributionAssignment", ResourceId = request.OrderId, Scope = scopeKey, At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(request) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(response);
    }

    [HttpPost("attribution/{id:int}/revoke")]
    public async Task<IActionResult> Revoke(int id,RevokeAttributionRequest request,[FromHeader(Name="Idempotency-Key")]string? key,CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst","Admin");
        if(string.IsNullOrWhiteSpace(key)||string.IsNullOrWhiteSpace(request.Reason)||request.Reason.Length>1000) return BadRequest(new {code="VALIDATION_ERROR",message="Thu hồi cần lý do và Idempotency-Key."});
        var(le,shop,channel)=Scope;var scope=$"{le}/{shop}/{channel}";var hash=Hash(JsonSerializer.Serialize(new{id,request}));
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var replay=await db.IdempotencyRecords.SingleOrDefaultAsync(x=>x.ScopeKey==scope&&x.Key==key,ct);
        if(replay is not null)return replay.PayloadHash==hash?Content(replay.ResultJson,"application/json"):Conflict(new{code="IDEMPOTENCY_CONFLICT"});
        var item=await db.AttributionAssignments.SingleOrDefaultAsync(x=>x.Id==id&&x.LegalEntityId==le&&x.ShopId==shop&&x.Channel==channel,ct);
        if(item is null)return NotFound();
        if(item.RevokedAt is not null||item.ComputedAt!=request.ExpectedComputedAt)return Conflict(new{code="VERSION_CONFLICT",message="Attribution đã thay đổi hoặc đã thu hồi. Tải lại chứng cứ."});
        var before=JsonSerializer.Serialize(item);item.RevokedAt=DateTimeOffset.UtcNow;
        var response=new {id=item.Id,orderId=item.OrderId,status="REVOKED",revokedAt=item.RevokedAt};var json=JsonSerializer.Serialize(response);
        db.IdempotencyRecords.Add(new IdempotencyRecord{ScopeKey=scope,Key=key,PayloadHash=hash,ResultJson=json,CreatedAt=DateTimeOffset.UtcNow});
        db.AuditRecords.Add(new AuditRecord{ActorId=actor.UserId,Action="ATTRIBUTION_REVOKED",Resource="AttributionAssignment",ResourceId=item.OrderId,Scope=scope,At=DateTimeOffset.UtcNow,DetailsJson=JsonSerializer.Serialize(new{before,request.Reason,item.RevokedAt})});
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Ok(response);
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}

public sealed record CampaignMappingRequest(string Platform, string AccountId, string ExternalId, string Name, int? ExpectedVersion);
public sealed record ConversionRequest(string Platform, string MeasurementSource, string EventId, string? CampaignId, long? ValueMinor, string Currency, DateTimeOffset OccurredAt, string? ClickId, string? OrderId = null, DateTimeOffset? OrderOccurredAt = null, string? SourceReference = null);
public sealed record AttributionRequest(string OrderId, string CampaignId, string SignalType, string EvidenceRef, string Model, int PolicyVersion, int WeightBasisPoints, int WindowDays);

public sealed record RevokeAttributionRequest(DateTimeOffset ExpectedComputedAt,string Reason);
