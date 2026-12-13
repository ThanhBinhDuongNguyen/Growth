using System.Text.Json;
using Growth.Api.Security;
using Growth.Domain;
using Growth.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Growth.Api.Controllers;

[ApiController, Authorize, Route("api/growth/policy")]
public sealed class PolicyController(GrowthDbContext db, CurrentActor actor, IConfiguration configuration) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Read(CancellationToken ct)
    {
        var item = await db.GrowthPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.LegalEntityId == actor.LegalEntities.First() && x.ShopId == actor.Shops.First() && x.Channel == actor.Channels.First(), ct);
        return Ok(item is null ? new { version = 0, minimumSpendMinor = Positive(configuration.GetValue<long?>("ProposalRules:MinimumSpendMinor")), minimumSampleSize = Positive(configuration.GetValue<long?>("ProposalRules:MinimumSampleSize")), attributionWindowDays = (int?)null, attributionModel = "LAST_NON_DIRECT", updatedBy = (string?)null, updatedAt = (DateTimeOffset?)null } : View(item));
    }
    private static long? Positive(long? value) => value > 0 ? value : null;

    [HttpPost]
    public async Task<IActionResult> Save(PolicyRequest request, CancellationToken ct)
    {
        actor.RequireRole("Admin");
        if (request.MinimumSpendMinor is <= 0 or > 9007199254740991 || request.MinimumSampleSize is <= 0 || request.MinimumSampleSize > 1000000 || request.AttributionWindowDays is < 1 or > 365 || request.ExpectedVersion < 0 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000)
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Ngưỡng phải là số nguyên dương hoặc để trống; mẫu tối đa 1.000.000, cửa sổ 1–365 ngày; cần lý do thay đổi tối đa 1000 ký tự." });
        var le = actor.LegalEntities.First(); var shop = actor.Shops.First(); var channel = actor.Channels.First();
        var item = await db.GrowthPolicies.SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if ((item?.Version ?? 0) != request.ExpectedVersion) return Conflict(new { code = "VERSION_CONFLICT", message = "Cấu hình đã đổi; tải lại trước khi lưu." });
        if (item is null) { item = new GrowthPolicy { LegalEntityId = le, ShopId = shop, Channel = channel, UpdatedBy = actor.UserId }; db.GrowthPolicies.Add(item); }
        var before = JsonSerializer.Serialize(View(item));
        item.MinimumSpendMinor = request.MinimumSpendMinor; item.MinimumSampleSize = request.MinimumSampleSize; item.AttributionWindowDays = request.AttributionWindowDays;
        item.Version++; item.UpdatedBy = actor.UserId; item.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "POLICY_UPDATED", Resource = "GrowthPolicy", ResourceId = $"{le}/{shop}/{channel}", Scope = $"{le}/{shop}/{channel}", At = item.UpdatedAt,
            DetailsJson = JsonSerializer.Serialize(new { before, after = View(item), reason = request.Reason.Trim() }) });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { code = "VERSION_CONFLICT", message = "Cấu hình đã được người khác cập nhật." }); }
        catch (DbUpdateException error) when (error.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 }) { return Conflict(new { code = "VERSION_CONFLICT", message = "Cấu hình vừa được tạo; tải lại trước khi lưu." }); }
        return Ok(View(item));
    }
    private static object View(GrowthPolicy item) => new { version = item.Version, minimumSpendMinor = item.MinimumSpendMinor, minimumSampleSize = item.MinimumSampleSize, attributionWindowDays = item.AttributionWindowDays, attributionModel = item.AttributionModel, updatedBy = item.UpdatedBy, updatedAt = item.UpdatedAt };
}
public sealed record PolicyRequest(long? MinimumSpendMinor, int? MinimumSampleSize, int? AttributionWindowDays, int ExpectedVersion, string Reason);
