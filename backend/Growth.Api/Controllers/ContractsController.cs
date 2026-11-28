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

[ApiController, Authorize(Policy = "Integration"), Route("internal/contracts")]
public sealed class ContractsController(GrowthDbContext db, CurrentActor actor) : ControllerBase
{
    [HttpPost("H07/events")]
    public Task<IActionResult> H07([FromBody] H07Envelope envelope, CancellationToken ct) => Apply(envelope, "H07", "OMS", async data =>
    {
        if (data.LegalEntityId != envelope.LegalEntityId || data.OrderVersion < 1 || data.Lines.Count == 0 || data.Lines.Select(x => x.OrderLineId).Distinct(StringComparer.Ordinal).Count() != data.Lines.Count || data.Lines.Any(x => string.IsNullOrWhiteSpace(x.OrderLineId) || string.IsNullOrWhiteSpace(x.SkuId) || !new[] { "PENDING", "PROCESSING", "CANCELLED", "HANDED_OVER", "DELIVERED", "DELIVERY_FAILED", "RETURNED", "UNKNOWN" }.Contains(x.Status) || x.NetMinor < 0 || !decimal.TryParse(x.Qty, System.Globalization.CultureInfo.InvariantCulture, out var quantity) || quantity <= 0)) throw new ArgumentException("Payload H07 có order version, line, status, qty hoặc netMinor không hợp lệ.");
        actor.RequireScope(envelope.LegalEntityId, data.ShopId, data.Channel);
        var at = ParseUtc(envelope.OccurredAt);
        var current = await db.OrderOutcomes.Where(x => x.LegalEntityId == envelope.LegalEntityId && x.ShopId == data.ShopId && x.Channel == data.Channel && x.OrderId == data.OrderId && x.IsCurrent).ToListAsync(ct);
        if (current.Any(x => x.Revision > data.OrderVersion)) return current.Max(x => x.Revision);
        if (current.Any(x => x.Revision == data.OrderVersion))
        {
            var same = current.Count == data.Lines.Count && data.Lines.All(line => current.Any(x => x.LineId == line.OrderLineId && x.State == line.Status && x.NetMinor == line.NetMinor && x.Currency == data.Currency));
            if (same) return data.OrderVersion;
            throw new InvalidOperationException("Cùng order version đã tồn tại với payload khác.");
        }
        foreach (var previous in current) previous.IsCurrent = false;
        foreach (var line in data.Lines) db.OrderOutcomes.Add(new OrderOutcome { LegalEntityId = envelope.LegalEntityId, ShopId = data.ShopId, Channel = data.Channel, OrderId = data.OrderId, LineId = line.OrderLineId, Revision = data.OrderVersion, State = line.Status, NetMinor = line.NetMinor, Currency = data.Currency, OccurredAt = at, SourceRef = $"H07:{envelope.MessageId}:{line.OrderLineId}" });
        await db.SaveChangesAsync(ct);
        return data.OrderVersion;
    }, version => new { projectionVersion = version }, ct);

    [HttpPost("H12/events")]
    public Task<IActionResult> H12([FromBody] H12Envelope envelope, CancellationToken ct) => Apply(envelope, "H12", "FINANCE", async data =>
    {
        actor.RequireScope(envelope.LegalEntityId, data.ShopId, data.Channel);
        if (data.AmountMinor < 0 || string.IsNullOrWhiteSpace(data.RefundId) || string.IsNullOrWhiteSpace(data.OrderId) || string.IsNullOrWhiteSpace(data.OrderLineId) || string.IsNullOrWhiteSpace(data.Currency) || !new[] { "PENDING", "COMPLETED", "FAILED", "REVERSED" }.Contains(data.Status) || !new[] { "CHANNEL", "INTERNAL" }.Contains(data.Authority) || (data.Authority == "CHANNEL" && string.IsNullOrWhiteSpace(data.SourceRefundId))) throw new ArgumentException("H12 thiếu field bắt buộc hoặc amount/status/authority không hợp lệ.");
        var orderLine = await db.OrderOutcomes.Where(x => x.LegalEntityId == envelope.LegalEntityId && x.ShopId == data.ShopId && x.Channel == data.Channel && x.OrderId == data.OrderId && x.LineId == data.OrderLineId && x.IsCurrent).FirstOrDefaultAsync(ct);
        if (orderLine is null) throw new KeyNotFoundException("Không tìm thấy order line hiện hành trong scope.");
        if (orderLine.Currency != data.Currency) throw new ArgumentException("Refund currency khác order currency; không có FX policy để quy đổi.");
        var key = string.IsNullOrWhiteSpace(data.SourceRefundId) ? data.RefundId : data.SourceRefundId;
        var at = ParseUtc(envelope.OccurredAt);
        var priorRefunds = await db.RefundOutcomes.Where(x => x.LegalEntityId == envelope.LegalEntityId && x.ShopId == data.ShopId && x.Channel == data.Channel && x.SourceRefundId == key && x.IsCurrent).ToListAsync(ct);
        var refundRevision = ParseUtc(envelope.RecordedAt).UtcTicks;
        if (priorRefunds.Any(x => x.Revision >= refundRevision))
        {
            if (priorRefunds.Any(x => x.Revision == refundRevision && x.AmountMinor == data.AmountMinor && x.Status == data.Status && x.OrderId == data.OrderId && x.OrderLineId == data.OrderLineId && x.Currency == data.Currency)) return 1;
            if (priorRefunds.All(x => x.Revision > refundRevision)) return 1;
            throw new InvalidOperationException("Cùng refund timestamp có payload khác.");
        }
        foreach (var prior in priorRefunds) prior.IsCurrent = false;
        db.RefundOutcomes.Add(new RefundOutcome { LegalEntityId = envelope.LegalEntityId, ShopId = data.ShopId, Channel = data.Channel, RefundId = data.RefundId, SourceRefundId = key, OrderId = data.OrderId, OrderLineId = data.OrderLineId, AmountMinor = data.AmountMinor, Currency = data.Currency, Status = data.Status, Revision = refundRevision, IsCurrent = true, OccurredAt = at });
        await db.SaveChangesAsync(ct);
        return 1;
    }, _ => new { postingRef = $"growth-refund:{envelope.Data.RefundId}" }, ct);

    [HttpPost("H13/events")]
    public Task<IActionResult> H13([FromBody] H13Envelope envelope, CancellationToken ct) => Apply(envelope, "H13", "FINANCE", async data =>
    {
        actor.RequireScope(envelope.LegalEntityId, data.ShopId, data.Channel);
        if (data.SettlementVersion < 1 || string.IsNullOrWhiteSpace(data.SettlementId) || string.IsNullOrWhiteSpace(data.PayoutId) || string.IsNullOrWhiteSpace(data.Currency) || !new[] { "PENDING_BANK", "PARTIAL", "DISPUTED", "FULLY_MATCHED" }.Contains(data.Status) || data.Status == "FULLY_MATCHED" && (data.BankTxnIds.Count == 0 || data.VarianceMinor != 0)) throw new ArgumentException("H13 thiếu field hoặc FULLY_MATCHED cần bankTxnIds và varianceMinor=0.");
        if (data.Allocations.Count == 0 || data.Allocations.Select(x => x.OrderLineId).Distinct(StringComparer.Ordinal).Count() != data.Allocations.Count || data.Allocations.Any(x => string.IsNullOrWhiteSpace(x.OrderLineId) || x.FeeMinor < 0 || x.NetMinor < 0 || x.CogsMinor < 0)) throw new ArgumentException("H13 allocation không hợp lệ.");
        var lineIds = data.Allocations.Select(x => x.OrderLineId).ToArray();
        var knownLines = await db.OrderOutcomes.Where(x => x.LegalEntityId == envelope.LegalEntityId && x.ShopId == data.ShopId && x.Channel == data.Channel && x.IsCurrent && lineIds.Contains(x.LineId)).Select(x => new { x.LineId, x.Currency }).ToListAsync(ct);
        if (knownLines.Count != lineIds.Length || knownLines.Any(x => x.Currency != data.Currency)) throw new ArgumentException("H13 allocations phải refer đúng order line trong scope và cùng currency.");
        var current = await db.SettlementAllocations.Where(x => x.LegalEntityId == envelope.LegalEntityId && x.ShopId == data.ShopId && x.Channel == data.Channel && x.SettlementId == data.SettlementId && x.IsCurrent).ToListAsync(ct);
        if (current.Any(x => x.SettlementVersion > data.SettlementVersion)) return current.Max(x => x.SettlementVersion);
        if (current.Any(x => x.SettlementVersion == data.SettlementVersion))
        {
            var same = current.Count == data.Allocations.Count && data.Allocations.All(line => current.Any(x => x.OrderLineId == line.OrderLineId && x.FeeMinor == line.FeeMinor && x.NetMinor == line.NetMinor && x.CogsMinor == line.CogsMinor));
            var snapshot = await db.SettlementSnapshots.SingleOrDefaultAsync(x => x.LegalEntityId == envelope.LegalEntityId && x.ShopId == data.ShopId && x.Channel == data.Channel && x.SettlementId == data.SettlementId && x.SettlementVersion == data.SettlementVersion, ct);
            same = same && snapshot is not null && snapshot.Status == data.Status && snapshot.VarianceMinor == data.VarianceMinor && JsonSerializer.Deserialize<string[]>(snapshot.BankTxnIdsJson)!.SequenceEqual(data.BankTxnIds);
            if (same) return data.SettlementVersion;
            throw new InvalidOperationException("Cùng settlement version đã tồn tại với payload khác.");
        }
        foreach (var prior in current) prior.IsCurrent = false;
        var oldSnapshots = await db.SettlementSnapshots.Where(x => x.LegalEntityId == envelope.LegalEntityId && x.ShopId == data.ShopId && x.Channel == data.Channel && x.SettlementId == data.SettlementId && x.IsCurrent).ToListAsync(ct);
        foreach (var prior in oldSnapshots) prior.IsCurrent = false;
        db.SettlementSnapshots.Add(new SettlementSnapshot { LegalEntityId = envelope.LegalEntityId, ShopId = data.ShopId, Channel = data.Channel, SettlementId = data.SettlementId, SettlementVersion = data.SettlementVersion, Status = data.Status, BankTxnIdsJson = JsonSerializer.Serialize(data.BankTxnIds), VarianceMinor = data.VarianceMinor });
        foreach (var line in data.Allocations)
        {
            db.SettlementAllocations.Add(new SettlementAllocation { LegalEntityId = envelope.LegalEntityId, ShopId = data.ShopId, Channel = data.Channel, SettlementId = data.SettlementId, SettlementVersion = data.SettlementVersion, OrderLineId = line.OrderLineId, FeeMinor = line.FeeMinor, NetMinor = line.NetMinor, CogsMinor = line.CogsMinor, Currency = data.Currency });
        }
        await db.SaveChangesAsync(ct);
        return data.SettlementVersion;
    }, version => new { projectionVersion = version }, ct);

    private async Task<IActionResult> Apply<TData>(ContractEnvelope<TData> envelope, string contract, string source, Func<TData, Task<int>> apply, Func<int, object> responseData, CancellationToken ct)
    {
        if (envelope.ContractId != contract || envelope.SchemaVersion != 2 || envelope.Kind != "EVENT" || string.IsNullOrWhiteSpace(envelope.MessageId) || string.IsNullOrWhiteSpace(envelope.IdempotencyKey) || string.IsNullOrWhiteSpace(envelope.CorrelationId) || string.IsNullOrWhiteSpace(envelope.Source) || string.IsNullOrWhiteSpace(envelope.Target) || envelope.Target != "GROWTH" || envelope.Source != source || !IsUtc(envelope.OccurredAt) || !IsUtc(envelope.RecordedAt)) return BadRequest(new { errorCode = "VALIDATION_ERROR", reasonCode = "VALIDATION_ERROR" });
        actor.RequireIntegrationSource(source);
        var (le, shop, channel) = ContractScope(envelope);
        actor.RequireScope(le, shop, channel);
        var scope = $"{le}/{shop}/{channel}";
        var json = JsonSerializer.Serialize(envelope);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
        var old = await db.InboundMessages.SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.Source == source && (x.MessageId == envelope.MessageId || x.IdempotencyKey == envelope.IdempotencyKey), ct);
        if (old is not null)
        {
            if (old.PayloadHash != hash) return Conflict(new { errorCode = "IDEMPOTENCY_CONFLICT", reasonCode = "IDEMPOTENCY_CONFLICT" });
            return Content(old.ResponseJson, "application/json");
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var version = await apply(envelope.Data);
        var result = BuildResponse(envelope, contract, JsonSerializer.SerializeToElement(responseData(version)));
        db.InboundMessages.Add(new InboundMessage { LegalEntityId = le, ShopId = shop, Channel = channel, Source = source, MessageId = envelope.MessageId, IdempotencyKey = envelope.IdempotencyKey, ContractId = contract, SchemaVersion = 2, PayloadHash = hash, Status = "ACCEPTED", ResponseJson = JsonSerializer.Serialize(result), RecordedAt = DateTimeOffset.Parse(envelope.RecordedAt) });
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = $"{contract}_EVENT_ACCEPTED", Resource = "InboundMessage", ResourceId = envelope.MessageId, Scope = scope, At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(new { envelope.CorrelationId, envelope.IdempotencyKey }) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Ok(result);
    }

    private object BuildResponse<T>(ContractEnvelope<T> envelope, string contract, JsonElement data) => new { messageId = envelope.MessageId, contractId = contract, schemaVersion = 2, correlationId = envelope.CorrelationId, processedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), outcome = "ACCEPTED", data };
    private static bool IsUtc(string value) => value.EndsWith('Z') && DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out _);
    private static DateTimeOffset ParseUtc(string value) => IsUtc(value) ? DateTimeOffset.Parse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal) : throw new ArgumentException("Timestamp phải ở định dạng UTC ISO-8601 với hậu tố Z.");
    private static (string LegalEntityId, string ShopId, string Channel) ContractScope<T>(ContractEnvelope<T> envelope) => envelope.Data switch { H07Data x => (envelope.LegalEntityId, x.ShopId, x.Channel), H12Data x => (envelope.LegalEntityId, x.ShopId, x.Channel), H13Data x => (envelope.LegalEntityId, x.ShopId, x.Channel), _ => throw new ArgumentException("Contract data không hỗ trợ.") };
}

public abstract record ContractEnvelope<T>(string MessageId, string ContractId, int SchemaVersion, string Kind, string Source, string Target, string LegalEntityId, string CorrelationId, string OccurredAt, string RecordedAt, string IdempotencyKey, T Data);
public sealed record H07Envelope(string MessageId, string ContractId, int SchemaVersion, string Kind, string Source, string Target, string LegalEntityId, string CorrelationId, string OccurredAt, string RecordedAt, string IdempotencyKey, H07Data Data) : ContractEnvelope<H07Data>(MessageId, ContractId, SchemaVersion, Kind, Source, Target, LegalEntityId, CorrelationId, OccurredAt, RecordedAt, IdempotencyKey, Data);
public sealed record H12Envelope(string MessageId, string ContractId, int SchemaVersion, string Kind, string Source, string Target, string LegalEntityId, string CorrelationId, string OccurredAt, string RecordedAt, string IdempotencyKey, H12Data Data) : ContractEnvelope<H12Data>(MessageId, ContractId, SchemaVersion, Kind, Source, Target, LegalEntityId, CorrelationId, OccurredAt, RecordedAt, IdempotencyKey, Data);
public sealed record H13Envelope(string MessageId, string ContractId, int SchemaVersion, string Kind, string Source, string Target, string LegalEntityId, string CorrelationId, string OccurredAt, string RecordedAt, string IdempotencyKey, H13Data Data) : ContractEnvelope<H13Data>(MessageId, ContractId, SchemaVersion, Kind, Source, Target, LegalEntityId, CorrelationId, OccurredAt, RecordedAt, IdempotencyKey, Data);
public sealed record H07Data(string LegalEntityId, string ShopId, string OrderId, int OrderVersion, string Currency, List<H07Line> Lines, string Channel);
public sealed record H07Line(string OrderLineId, string SkuId, string Status, string Qty, long NetMinor, string? PackageId = null);
public sealed record H12Data(string RefundId, string OrderId, string OrderLineId, string ShopId, long AmountMinor, string Currency, string Status, string Authority, string Channel, string? SourceRefundId = null, string? RmaId = null);
public sealed record H13Data(string SettlementId, int SettlementVersion, string ShopId, string PayoutId, string Currency, List<string> BankTxnIds, string Status, List<H13Line> Allocations, long VarianceMinor, string Channel);
public sealed record H13Line(string OrderLineId, long FeeMinor, long NetMinor, long? CogsMinor = null);
