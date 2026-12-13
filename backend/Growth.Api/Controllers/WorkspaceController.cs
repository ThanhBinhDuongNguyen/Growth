using System.Security.Claims;
using Growth.Api.Security;
using Growth.Infrastructure.Persistence;
using Growth.Infrastructure.Reporting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Growth.Api.Controllers;

[ApiController, Authorize, Route("api/growth")]
public sealed class WorkspaceController(CurrentActor actor, GrowthDbContext db, GrowthReportingService reports) : ControllerBase
{
    [HttpGet("meta")]
    public IActionResult Meta() => Ok(new
    {
        meta = new { product = "NexusOMS", module = "Marketing & Growth", schemaVersion = 2, environment = "API", dataNotice = "Số liệu lấy từ database Growth trong phạm vi người dùng được cấp.", period = new { start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-29).ToString("yyyy-MM-dd"), end = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"), timezone = "UTC", snapshotAt = DateTimeOffset.UtcNow }, definitionVersion = "growth-metrics-v3", roles = actor.Roles, scope = new { legalEntityId = actor.LegalEntities.FirstOrDefault(), shopId = actor.Shops.FirstOrDefault(), channel = actor.Channels.FirstOrDefault(), currency = "VND" } },
        navigation = new[] { new { id = "report", label = "Báo cáo hiệu quả", icon = "ChartNoAxesCombined", group = "GROWTH" }, new { id = "attribution", label = "Đối chiếu attribution", icon = "GitCompareArrows", group = "GROWTH" }, new { id = "offers", label = "Offer / Booking / Live", icon = "BadgePercent", group = "GROWTH" }, new { id = "proposals", label = "Đề xuất tối ưu", icon = "ClipboardCheck", group = "GROWTH" }, new { id = "imports", label = "Nhập liệu & batch", icon = "Upload", group = "DATA" }, new { id = "exceptions", label = "Hồ sơ ngoại lệ", icon = "TriangleAlert", group = "DATA" }, new { id = "sources", label = "Cấu hình nguồn", icon = "Cable", group = "ADMIN" }, new { id = "exports", label = "Báo cáo & xuất", icon = "FileDown", group = "ADMIN" } },
        dimensions = new { shops = actor.Shops.Select(id => new { id, label = id, legalEntityId = actor.LegalEntities.FirstOrDefault() }).ToArray(), channels = actor.Channels.Select(id => new { id, label = id }).ToArray(), periods = new[] { new { id = "2026-11", label = "Tháng 11, 2026" } } },
        scope = new { legalEntityId = actor.LegalEntities.FirstOrDefault(), shop = actor.Shops.FirstOrDefault(), channel = actor.Channels.FirstOrDefault(), period = "2026-11", role = actor.Roles.FirstOrDefault(), currency = "VND" }
    });

    [HttpGet("report")]
    public async Task<IActionResult> Report([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? shopId, [FromQuery] string? channel, [FromQuery] string currency = "VND", CancellationToken ct = default)
    {
        var shop = shopId ?? actor.Shops.FirstOrDefault() ?? "";
        var selectedChannel = channel ?? actor.Channels.FirstOrDefault() ?? "";
        var legalEntity = actor.LegalEntities.FirstOrDefault() ?? "";
        actor.RequireScope(legalEntity, shop, selectedChannel);
        return Ok(await reports.PerformanceAsync(legalEntity, shop, selectedChannel, from ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-29), to ?? DateOnly.FromDateTime(DateTime.UtcNow), currency, ct));
    }

    [HttpGet("attribution")]
    public async Task<IActionResult> Attribution([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? shopId, [FromQuery] string? channel, CancellationToken ct)
    {
        var shop = shopId ?? actor.Shops.FirstOrDefault() ?? ""; var selectedChannel = channel ?? actor.Channels.FirstOrDefault() ?? ""; var legalEntity = actor.LegalEntities.FirstOrDefault() ?? "";
        actor.RequireScope(legalEntity, shop, selectedChannel);
        return Ok(await reports.AttributionAsync(legalEntity, shop, selectedChannel, from ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-29), to ?? DateOnly.FromDateTime(DateTime.UtcNow), ct));
    }

    [HttpGet("imports")]
    public async Task<IActionResult> Imports(CancellationToken ct)
    {
        var scope = actor.LegalEntities.FirstOrDefault()!; var shop = actor.Shops.FirstOrDefault()!; var channel = actor.Channels.FirstOrDefault()!;
        var batches = await db.ImportBatches.AsNoTracking().Where(x => x.LegalEntityId == scope && x.ShopId == shop && x.Channel == channel).Select(x => new { batchId = x.BatchId, source = x.Source, fileName = x.FileName, checksum = x.Checksum, rowsTotal = x.RowsTotal, accepted = x.Accepted, duplicate = x.Duplicate, rejected = x.Rejected, status = x.Status, mappingVersion = 1, createdAt = x.CreatedAt, fixture = x.BatchId.StartsWith("BATCH-DEMO") }).ToListAsync(ct);
        return Ok(new { sources = new[] { "TIKTOK_ADS", "SHOPEE_ADS", "META_ADS", "OMS_ORDERS", "FINANCE_INCOME" }, acceptedHeaders = new { spend = new[] { "channel", "shopId", "accountId", "campaignId", "costType", "periodStart", "periodEnd", "amountMinor", "currency", "sourceRowId" } }, batches = batches.OrderByDescending(x => x.createdAt), sampleRows = Array.Empty<object>() });
    }

    [HttpGet("exceptions")]
    public async Task<IActionResult> Exceptions(CancellationToken ct)
    {
        var scope = actor.LegalEntities.FirstOrDefault()!; var shop = actor.Shops.FirstOrDefault()!; var channel = actor.Channels.FirstOrDefault()!;
        var items = await db.ExceptionCases.AsNoTracking().Where(x => x.LegalEntityId == scope && x.ShopId == shop && x.Channel == channel).Select(x => new { caseId = x.CaseId, type = x.Type, title = x.Title, scope = $"{x.LegalEntityId} / {x.ShopId} / {x.Channel}", owner = x.OwnerUserId, dueAt = x.DueAt, reason = x.Reason, evidence = x.EvidenceJson, verifiedOutcome = x.VerifiedOutcome, status = x.Status, createdAt = x.CreatedAt, history = x.HistoryJson, version = x.Version }).ToListAsync(ct);
        return Ok(new { items = items.OrderByDescending(x => x.createdAt).Select(x => new { x.caseId, x.type, x.title, x.scope, x.owner, x.dueAt, x.reason, evidence = System.Text.Json.JsonSerializer.Deserialize<string[]>(x.evidence) ?? [], x.verifiedOutcome, x.status, x.createdAt, history = System.Text.Json.JsonSerializer.Deserialize<object[]>(x.history) ?? [], x.version }) });
    }

    [HttpGet("sources")]
    public async Task<IActionResult> Sources(CancellationToken ct)
    {
        var scope = actor.LegalEntities.FirstOrDefault()!; var shop = actor.Shops.FirstOrDefault()!; var channel = actor.Channels.FirstOrDefault()!;
        var sources = await db.SourceAuthorities.AsNoTracking().Where(x => x.LegalEntityId == scope && x.ShopId == shop && x.Channel == channel).ToListAsync(ct);
        var active = sources.FirstOrDefault(x => x.IsWriter);
        var workflow = sources.FirstOrDefault(x => x.CutoverPhase is "PRECHECKED" or "FROZEN" or "RECONCILED" or "APPROVED") ?? active;
        var openWork = await db.ExceptionCases.CountAsync(x => x.LegalEntityId == scope && x.ShopId == shop && x.Channel == channel && x.Status != "CLOSED", ct);
        var mode = active is null ? "FROZEN" : active.Authority == "LOCAL_IMPORT" ? "STANDALONE" : "CONNECTED";
        return Ok(new { mode, singleWriter = sources.Count(x => x.IsWriter) == 1, activeWriter = active?.Source, mappingVersion = workflow?.MappingVersion ?? 1, sources = sources.Select(x => new { id = x.Source, label = x.Source == "TIKTOK_ADS" ? "TikTok Ads" : x.Source, authority = x.Authority, status = x.Status, lastCheckpoint = x.LastCheckpoint, openWork = x.IsWriter ? openWork : 0, version = x.Version }), cutover = new { source = workflow?.Source, phase = workflow?.CutoverPhase ?? "IDLE", pendingAuthority = workflow?.PendingAuthority, version = workflow?.Version ?? 1 } });
    }

    [HttpGet("exports/{dataset}")]
    public async Task<IActionResult> Export(string dataset, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string? shopId, [FromQuery] string? channel, [FromQuery] string currency = "VND", CancellationToken ct = default)
    {
        var le = actor.LegalEntities.FirstOrDefault()!;
        var shop = shopId ?? actor.Shops.FirstOrDefault()!;
        var selectedChannel = channel ?? actor.Channels.FirstOrDefault()!;
        actor.RequireScope(le, shop, selectedChannel);
        var start = from ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-29);
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        if (end < start || end.DayNumber - start.DayNumber > 366)
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Kỳ báo cáo phải hợp lệ và không quá 367 ngày." });
        static string Q(string? value)
        {
            var text = value ?? "";
            var candidate = text.TrimStart();
            if (text.StartsWith('\t') || text.StartsWith('\r') || text.StartsWith('\n') ||
                (candidate.Length > 0 && "=+-@".Contains(candidate[0]))) text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
        System.Text.Json.JsonElement rows;
        string[] columns;
        int unknownCount;
        switch (dataset.ToLowerInvariant())
        {
            case "report":
                rows = System.Text.Json.JsonSerializer.SerializeToElement(await reports.PerformanceAsync(le, shop, selectedChannel, start, end, currency, ct)).GetProperty("rows");
                columns = ["campaignName", "channel", "spendMinor", "currency", "omsOrders", "omsOrderValueMinor", "attributionStatus", "qualityStatus"];
                unknownCount = rows.EnumerateArray().Count(x => x.GetProperty("qualityStatus").GetString() != "COMPLETE");
                break;
            case "attribution":
                rows = System.Text.Json.JsonSerializer.SerializeToElement(await reports.AttributionAsync(le, shop, selectedChannel, start, end, ct)).GetProperty("rows");
                columns = ["orderId", "channel", "campaignId", "omsOrderValueMinor", "currency", "orderState", "attributionStatus", "reason"];
                unknownCount = rows.EnumerateArray().Count(x => x.GetProperty("attributionStatus").GetString() != "ATTRIBUTED");
                break;
            case "imports":
                rows = System.Text.Json.JsonSerializer.SerializeToElement(await db.ImportBatches.AsNoTracking()
                    .Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == selectedChannel)
                    .OrderByDescending(x => x.CreatedAt)
                    .Select(x => new { batchId = x.BatchId, source = x.Source, fileName = x.FileName, rowsTotal = x.RowsTotal, accepted = x.Accepted, duplicate = x.Duplicate, rejected = x.Rejected, status = x.Status }).ToListAsync(ct));
                columns = ["batchId", "source", "fileName", "rowsTotal", "accepted", "duplicate", "rejected", "status"];
                unknownCount = rows.EnumerateArray().Sum(x => x.GetProperty("rejected").GetInt32());
                break;
            default: return BadRequest(new { code = "VALIDATION_ERROR", message = "Dataset export không hỗ trợ." });
        }
        var lines = new List<string>
        {
            "timezone,UTC", $"snapshotAt,{Q(DateTimeOffset.UtcNow.ToString("O"))}",
            $"filters,{Q($"{shop}/{selectedChannel}/{currency}/{(dataset == "imports" ? "ALL_BATCHES" : $"{start:yyyy-MM-dd}..{end:yyyy-MM-dd}")}")}",
            "definitionVersion,growth-metrics-v3", $"unknownCount,{unknownCount}", $"authorizationScope,{Q($"{le}/{shop}/{selectedChannel}")}",
            "", string.Join(',', columns)
        };
        foreach (var row in rows.EnumerateArray())
            lines.Add(string.Join(',', columns.Select(key => row.TryGetProperty(key, out var value) && value.ValueKind != System.Text.Json.JsonValueKind.Null ? Q(value.ToString()) : "")));
        return File(System.Text.Encoding.UTF8.GetBytes("\uFEFF" + string.Join("\r\n", lines)), "text/csv; charset=utf-8", $"growth-{dataset}-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.csv");
    }
}
