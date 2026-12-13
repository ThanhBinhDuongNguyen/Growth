using System.Globalization;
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

[ApiController, Authorize, Route("api/growth/imports")]
public sealed class ImportsController(GrowthDbContext db, CurrentActor actor) : ControllerBase
{
    [HttpPost("preview"), RequestSizeLimit(10_000_000)]
    public async Task<IActionResult> Preview([FromForm] IFormFile file, [FromForm] string source, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin");
        if (file.Length == 0 || !file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Chọn file CSV không rỗng." });
        if (file.Length > 5_000_000) return BadRequest(new { code = "VALIDATION_ERROR", message = "File vượt quá 5 MB." });
        var scope = GetScope();
        using var stream = new StreamReader(file.OpenReadStream(), Encoding.UTF8, true);
        var raw = await stream.ReadToEndAsync(ct);
        var checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
        var existing = await db.ImportBatches.FirstOrDefaultAsync(x => x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel && x.Checksum == checksum, ct);
        if (existing is not null) return Ok(ToResult(existing, existing.Status is "COMMITTED" or "PARTIAL" or "REJECTED"));

        var normalizedSource = source.Trim().ToUpperInvariant();
        var required = RequiredHeaders(normalizedSource);
        var csv = Csv.Parse(raw);
        var headerIndexes = csv.Headers.Select((h, i) => (h, i)).ToDictionary(x => x.h, x => x.i, StringComparer.OrdinalIgnoreCase);
        var results = new List<ImportRowResult>();
        var seenRows = new Dictionary<string, (int Revision, string Hash)>(StringComparer.Ordinal);
        for (var i = 0; i < csv.Rows.Count; i++)
        {
            var row = required.ToDictionary(key => key, key => headerIndexes.TryGetValue(key, out var index) && index < csv.Rows[i].Count ? csv.Rows[i][index].Trim() : "", StringComparer.OrdinalIgnoreCase);
            if (headerIndexes.TryGetValue("sourceRevision", out var revisionIndex) && revisionIndex < csv.Rows[i].Count) row["sourceRevision"] = csv.Rows[i][revisionIndex].Trim();
            foreach (var optional in new[] { "grain", "parentSourceRowId" })
                if (headerIndexes.TryGetValue(optional, out var optionalIndex) && optionalIndex < csv.Rows[i].Count) row[optional] = csv.Rows[i][optionalIndex].Trim();
            var errors = required.Where(key => string.IsNullOrWhiteSpace(row.GetValueOrDefault(key)) && !(normalizedSource.EndsWith("ADS") && key == "campaignId")).Select(key => $"Thiếu giá trị: {key}").ToList();
            if (errors.Count == 0) errors.AddRange(Validate(normalizedSource, row));
            if (row.TryGetValue("shopId", out var rowShop) && rowShop.Length > 0 && rowShop != scope.Shop || row.TryGetValue("channel", out var rowChannel) && rowChannel.Length > 0 && !string.Equals(rowChannel, scope.Channel, StringComparison.OrdinalIgnoreCase) || row.TryGetValue("legalEntityId", out var rowLe) && rowLe.Length > 0 && rowLe != scope.Le)
                return StatusCode(403, new { code = "SCOPE_DENIED", message = "File có dòng nằm ngoài phạm vi được cấp." });
            var rowStatus = errors.Count > 0 ? "REJECTED" : await ClassifyAsync(normalizedSource, scope, row, seenRows, ct);
            var reason = rowStatus switch { "DUPLICATE" => "Dòng đã tồn tại với cùng payload.", "REJECTED" when errors.Count == 0 => "Revision cũ hoặc payload khác cần sourceRevision mới hơn.", _ => string.Join("; ", errors) };
            results.Add(new ImportRowResult(i + 2, rowStatus, reason, row));
        }
        var preview = new ImportBatch { BatchId = $"BATCH-{Guid.NewGuid():N}"[..18], LegalEntityId = scope.Le, ShopId = scope.Shop, Channel = scope.Channel, Source = normalizedSource, FileName = Path.GetFileName(file.FileName), Checksum = checksum, RawCsv = raw, Status = "PREVIEW", RowsTotal = results.Count, Accepted = results.Count(x => x.Status == "ACCEPTED"), Duplicate = results.Count(x => x.Status == "DUPLICATE"), Rejected = results.Count(x => x.Status == "REJECTED"), RowResultsJson = JsonSerializer.Serialize(results), CreatedAt = DateTimeOffset.UtcNow };
        db.ImportBatches.Add(preview);
        await db.SaveChangesAsync(ct);
        return Ok(ToResult(preview, false));
    }

    [HttpPost("{batchId}/commit")]
    public async Task<IActionResult> Commit(string batchId, [FromBody] CommitRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin");
        if (string.IsNullOrWhiteSpace(request.ExpectedChecksum) || string.IsNullOrWhiteSpace(idempotencyKey)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Cần expectedChecksum và Idempotency-Key." });
        var scope = GetScope();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.ImportBatches.SingleOrDefaultAsync(x => x.BatchId == batchId && x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel, ct);
        if (batch is null) return NotFound();
        var bodyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{batchId}|{request.ExpectedChecksum}"))).ToLowerInvariant();
        var idemScope = $"{scope.Le}/{scope.Shop}/{scope.Channel}";
        var prior = await db.IdempotencyRecords.SingleOrDefaultAsync(x => x.ScopeKey == idemScope && x.Key == idempotencyKey, ct);
        if (prior is not null)
        {
            if (prior.PayloadHash != bodyHash) return Conflict(new { code = "IDEMPOTENCY_CONFLICT", message = "Idempotency-Key đã dùng với payload khác." });
            await transaction.CommitAsync(ct);
            return Content(prior.ResultJson, "application/json");
        }
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(batch.Checksum), Encoding.UTF8.GetBytes(request.ExpectedChecksum))) return Conflict(new { code = "VERSION_CONFLICT", message = "Checksum preview đã thay đổi." });
        if (batch.Status == "COMMITTED") return Conflict(new { code = "VERSION_CONFLICT", message = "Batch đã commit." });
        if (batch.Status != "PREVIEW") return Conflict(new { code = "VERSION_CONFLICT", message = "Batch không còn ở trạng thái preview." });
        var rows = JsonSerializer.Deserialize<List<ImportRowResult>>(batch.RowResultsJson) ?? [];
        foreach (var item in rows.Where(x => x.Status == "ACCEPTED"))
        {
            var row = item.Values;
            switch (batch.Source)
            {
                case "TIKTOK_ADS": case "META_ADS": case "SHOPEE_ADS":
                    var periodStart = DateOnly.ParseExact(row["periodStart"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var periodEnd = DateOnly.ParseExact(row["periodEnd"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var revision = ParseRevision(row.GetValueOrDefault("sourceRevision"));
                    await db.SpendObservations.Where(x => x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel && x.SourceRowId == row["sourceRowId"] && x.IsCurrent).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsCurrent, false), ct);
                    db.SpendObservations.Add(new SpendObservation { LegalEntityId = scope.Le, ShopId = scope.Shop, Channel = scope.Channel, Platform = batch.Source.Replace("_ADS", ""), AccountId = row["accountId"], CampaignId = NullIfEmpty(row.GetValueOrDefault("campaignId")), CostType = row["costType"], Grain = row.GetValueOrDefault("grain")?.ToUpperInvariant() is "CAMPAIGN" or "ADSET" or "AD" ? row["grain"].ToUpperInvariant() : "CAMPAIGN", ParentSourceRowId = NullIfEmpty(row.GetValueOrDefault("parentSourceRowId")), PeriodStart = periodStart, PeriodEnd = periodEnd, AmountMinor = long.Parse(row["amountMinor"], CultureInfo.InvariantCulture), Currency = row["currency"].ToUpperInvariant(), SourceRowId = row["sourceRowId"], Revision = revision, PayloadHash = PayloadHash(row), RecordedAt = DateTimeOffset.UtcNow });
                    break;
                case "OMS_ORDERS":
                    var orderRevision = ParseRevision(row.GetValueOrDefault("sourceRevision"));
                    await db.OrderOutcomes.Where(x => x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel && x.OrderId == row["sourceOrderId"] && x.LineId == row["sourceLineId"] && x.IsCurrent).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsCurrent, false), ct);
                    db.OrderOutcomes.Add(new OrderOutcome { LegalEntityId = scope.Le, ShopId = scope.Shop, Channel = scope.Channel, OrderId = row["sourceOrderId"], LineId = row["sourceLineId"], Revision = orderRevision, State = row["sourceState"], NetMinor = long.Parse(row["netMinor"], CultureInfo.InvariantCulture), Currency = row["currency"].ToUpperInvariant(), OccurredAt = DateTimeOffset.Parse(row["orderAt"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal), SourceRef = $"{batch.BatchId} · line {item.Line}", PayloadHash = PayloadHash(row) });
                    break;
                case "FINANCE_INCOME":
                    var incomeRevision = ParseRevision(row.GetValueOrDefault("sourceRevision"));
                    await db.IncomeObservations.Where(x => x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel && x.SourceRowId == row["sourceRowId"] && x.IsCurrent).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsCurrent, false), ct);
                    db.IncomeObservations.Add(new IncomeObservation { LegalEntityId = scope.Le, ShopId = scope.Shop, Channel = scope.Channel, SourceRowId = row["sourceRowId"], OrderId = row.GetValueOrDefault("sourceOrderId") ?? "", TransactionType = row["transactionType"], AmountMinor = long.Parse(row["amountMinor"], CultureInfo.InvariantCulture), Currency = row["currency"].ToUpperInvariant(), Revision = incomeRevision, PayloadHash = PayloadHash(row) });
                    break;
            }
            await db.SaveChangesAsync(ct);
        }
        batch.Accepted = rows.Count(x => x.Status == "ACCEPTED"); batch.Duplicate = rows.Count(x => x.Status == "DUPLICATE"); batch.Rejected = rows.Count(x => x.Status == "REJECTED");
        batch.Status = batch.Accepted == 0 ? "REJECTED" : batch.Rejected > 0 ? "PARTIAL" : "COMMITTED";
        batch.CommittedAt = DateTimeOffset.UtcNow;
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "IMPORT_COMMIT", Resource = "ImportBatch", ResourceId = batch.BatchId, Scope = idemScope, At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(new { batch.Source, batch.Checksum, batch.Accepted, batch.Duplicate, batch.Rejected }) });
        await db.SaveChangesAsync(ct);
        var result = ToResult(batch, false);
        db.IdempotencyRecords.Add(new IdempotencyRecord { ScopeKey = idemScope, Key = idempotencyKey, PayloadHash = bodyHash, ResultJson = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web)), CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(result);
    }

    [HttpGet("{batchId}/rows")]
    public async Task<IActionResult> Rows(string batchId, CancellationToken ct)
    {
        var scope = GetScope();
        var batch = await db.ImportBatches.AsNoTracking().SingleOrDefaultAsync(x => x.BatchId == batchId && x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel, ct);
        return batch is null ? NotFound() : Ok(JsonSerializer.Deserialize<List<ImportRowResult>>(batch.RowResultsJson) ?? []);
    }

    private async Task<string> ClassifyAsync(string source, (string Le, string Shop, string Channel) scope, Dictionary<string,string> row, Dictionary<string,(int Revision,string Hash)> seen, CancellationToken ct)
    {
        var revision = ParseRevision(row.GetValueOrDefault("sourceRevision"));
        var identity = source == "OMS_ORDERS" ? $"{source}/{row.GetValueOrDefault("sourceOrderId")}/{row.GetValueOrDefault("sourceLineId")}" : $"{source}/{row.GetValueOrDefault("sourceRowId")}";
        var hash = PayloadHash(row);
        var current = seen.GetValueOrDefault(identity);
        if (current.Revision == 0)
        {
            if (source == "OMS_ORDERS")
            {
                var item = await db.OrderOutcomes.AsNoTracking().Where(x => x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel && x.OrderId == row["sourceOrderId"] && x.LineId == row["sourceLineId"] && x.IsCurrent).Select(x => new { x.Revision, x.PayloadHash }).FirstOrDefaultAsync(ct);
                if (item is not null) current = (item.Revision, item.PayloadHash);
            }
            else if (source.EndsWith("_ADS"))
            {
                var item = await db.SpendObservations.AsNoTracking().Where(x => x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel && x.SourceRowId == row["sourceRowId"] && x.IsCurrent).Select(x => new { x.Revision, x.PayloadHash }).FirstOrDefaultAsync(ct);
                if (item is not null) current = (item.Revision, item.PayloadHash);
            }
            else
            {
                var item = await db.IncomeObservations.AsNoTracking().Where(x => x.LegalEntityId == scope.Le && x.ShopId == scope.Shop && x.Channel == scope.Channel && x.SourceRowId == row["sourceRowId"] && x.IsCurrent).Select(x => new { x.Revision, x.PayloadHash }).FirstOrDefaultAsync(ct);
                if (item is not null) current = (item.Revision, item.PayloadHash);
            }
        }
        if (current.Revision > 0 && current.Hash == hash) return "DUPLICATE";
        if (current.Revision > 0 && revision <= current.Revision) return "REJECTED";
        seen[identity] = (revision, hash);
        return "ACCEPTED";
    }
    private (string Le, string Shop, string Channel) GetScope() => (actor.LegalEntities.First(), actor.Shops.First(), actor.Channels.First());
    private static int ParseRevision(string? value) => string.IsNullOrEmpty(value) ? 1 : int.Parse(value, CultureInfo.InvariantCulture);
    private static string PayloadHash(Dictionary<string,string> row)
    {
        var canonical = row.Where(x => !x.Key.Equals("sourceRevision", StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key.ToLowerInvariant(), x => x.Value.Trim(), StringComparer.Ordinal);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical)))).ToLowerInvariant();
    }
    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
    private static string[] RequiredHeaders(string source) => source switch
    {
        "TIKTOK_ADS" or "META_ADS" or "SHOPEE_ADS" => ["channel", "shopId", "accountId", "campaignId", "costType", "periodStart", "periodEnd", "amountMinor", "currency", "sourceRowId"],
        "OMS_ORDERS" => ["legalEntityId", "channel", "shopId", "sourceOrderId", "sourceLineId", "sourceRevision", "sourceState", "netMinor", "currency", "orderAt"],
        "FINANCE_INCOME" => ["channel", "shopId", "sourceRowId", "sourceOrderId", "transactionType", "amountMinor", "currency"],
        _ => throw new ArgumentException("Nguồn import không được hỗ trợ.")
    };
    private static IEnumerable<string> Validate(string source, Dictionary<string,string> row)
    {
        if (source.EndsWith("_ADS"))
        {
            if (row.TryGetValue("grain", out var grain) && grain.Length > 0 && !new[] { "CAMPAIGN", "ADSET", "AD" }.Contains(grain.ToUpperInvariant())) yield return "grain chỉ nhận CAMPAIGN, ADSET hoặc AD.";
            if (row.TryGetValue("grain", out grain) && grain.Length > 0 && grain.ToUpperInvariant() != "CAMPAIGN" && string.IsNullOrWhiteSpace(row.GetValueOrDefault("parentSourceRowId"))) yield return "Dòng ADSET/AD cần parentSourceRowId để chống cộng trùng.";
            if (!long.TryParse(row["amountMinor"], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)) yield return "amountMinor phải là số nguyên.";
            if (!DateOnly.TryParseExact(row["periodStart"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) || !DateOnly.TryParseExact(row["periodEnd"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) || end < start) yield return "Kỳ spend không hợp lệ.";
        }
        if (source == "OMS_ORDERS")
        {
            if (!long.TryParse(row["netMinor"], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)) yield return "netMinor phải là số nguyên.";
            if (!DateTimeOffset.TryParse(row["orderAt"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)) yield return "orderAt phải là timestamp ISO hợp lệ.";
            if (!int.TryParse(row["sourceRevision"], out var revision) || revision < 1) yield return "sourceRevision phải là số nguyên dương.";
        }
        if (source == "FINANCE_INCOME" && !long.TryParse(row["amountMinor"], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)) yield return "amountMinor phải là số nguyên.";
        if (row.TryGetValue("sourceRevision", out var rawRevision) && rawRevision.Length > 0 && (!int.TryParse(rawRevision, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedRevision) || parsedRevision < 1)) yield return "sourceRevision phải là số nguyên dương.";
    }
    private static object ToResult(ImportBatch batch, bool duplicate) => new { batchId = batch.BatchId, source = batch.Source, fileName = batch.FileName, checksum = batch.Checksum, rowsTotal = batch.RowsTotal, accepted = batch.Accepted, duplicate = batch.Duplicate, rejected = batch.Rejected, status = duplicate ? "DUPLICATE" : batch.Status, previewDuplicate = duplicate, rowResults = JsonSerializer.Deserialize<List<ImportRowResult>>(batch.RowResultsJson) ?? [], createdAt = batch.CreatedAt };

    private sealed record ImportRowResult(int Line, string Status, string Reason, Dictionary<string,string> Values);
    public sealed record CommitRequest(string ExpectedChecksum);
}

internal static class Csv
{
    public static (List<string> Headers, List<List<string>> Rows) Parse(string source)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var field = new StringBuilder(); var quoted = false;
        for (var i = 0; i < source.Length; i++)
        {
            var ch = source[i];
            if (quoted) { if (ch == '"' && i + 1 < source.Length && source[i + 1] == '"') { field.Append('"'); i++; } else if (ch == '"') quoted = false; else field.Append(ch); }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (ch == '\n') { row.Add(field.ToString().TrimEnd('\r')); field.Clear(); rows.Add(row); row = []; }
            else field.Append(ch);
        }
        if (quoted) throw new ArgumentException("CSV có dấu ngoặc kép chưa đóng.");
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString().TrimEnd('\r')); rows.Add(row); }
        var nonEmpty = rows.Where(x => x.Any(v => !string.IsNullOrWhiteSpace(v))).ToList();
        if (nonEmpty.Count < 2) throw new ArgumentException("CSV cần dòng header và ít nhất một dòng dữ liệu.");
        var headers = nonEmpty[0].Select((x, i) => i == 0 ? x.TrimStart('\uFEFF').Trim() : x.Trim()).ToList();
        if (headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Count) throw new ArgumentException("CSV có tên cột trùng.");
        return (headers, nonEmpty.Skip(1).ToList());
    }
}
