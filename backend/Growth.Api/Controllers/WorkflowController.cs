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
public sealed class WorkflowController(GrowthDbContext db, CurrentActor actor) : ControllerBase
{
    private (string Le, string Shop, string Channel) Scope => (actor.LegalEntities.First(), actor.Shops.First(), actor.Channels.First());

    [HttpPost("exceptions/{caseId}/transition")]
    public async Task<IActionResult> Transition(string caseId, [FromBody] ExceptionTransition request, CancellationToken ct)
    {
        var (le, shop, channel) = Scope;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await db.ExceptionCases.SingleOrDefaultAsync(x => x.CaseId == caseId && x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (item is null) return NotFound();
        if (item.Version != request.ExpectedVersion) return Conflict(new { code = "VERSION_CONFLICT", message = "Hồ sơ đã được cập nhật; tải lại trước khi thử." });
        var next = request.Status.Trim().ToUpperInvariant();
        var allowed = item.Status switch { "NEW" => new[] { "ASSIGNED" }, "ASSIGNED" => new[] { "INVESTIGATING" }, "INVESTIGATING" => new[] { "PROPOSED" }, "PROPOSED" => new[] { "APPROVED", "REJECTED" }, "APPROVED" => new[] { "EXECUTED" }, "EXECUTED" => new[] { "VERIFIED" }, "VERIFIED" => new[] { "CLOSED" }, "REJECTED" => new[] { "INVESTIGATING" }, _ => Array.Empty<string>() };
        if (!allowed.Contains(next)) return Conflict(new { code = "INVALID_TRANSITION", message = $"Không thể chuyển {item.Status} sang {next}." });
        if (next is "APPROVED" or "REJECTED")
        {
            actor.RequireRole("Finance Reviewer", "Budget Owner", "Admin");
            using var priorHistory=JsonDocument.Parse(item.HistoryJson);
            var proposer=priorHistory.RootElement.EnumerateArray().LastOrDefault(x=>x.TryGetProperty("state",out var state)&&state.GetString()=="PROPOSED");
            var selfProposed=proposer.ValueKind==JsonValueKind.Object&&proposer.TryGetProperty("actorId",out var proposerId)&&proposerId.GetString()==actor.UserId;
            if (item.OwnerUserId == actor.UserId || selfProposed) return StatusCode(403, new { code = "SCOPE_DENIED", message = "Người tạo/owner không thể tự duyệt hồ sơ." });
        }
        else if (next == "VERIFIED") actor.RequireRole("Finance Reviewer", "Budget Owner", "Admin");
        else actor.RequireRole("Growth Analyst", "Admin");
        if (next == "VERIFIED" && (string.IsNullOrWhiteSpace(request.VerifiedOutcome) || request.Evidence is not { Count: > 0 })) return Conflict(new { code = "WAITING_EVIDENCE", reasonCode = "WAITING_EVIDENCE", message = "Cần outcome đã xác minh và evidence tham chiếu." });
        if (next == "CLOSED" && (item.Status != "VERIFIED" || string.IsNullOrWhiteSpace(item.VerifiedOutcome))) return Conflict(new { code = "WAITING_EVIDENCE", reasonCode = "WAITING_EVIDENCE", message = "Case chỉ được đóng sau khi outcome đã xác minh." });
        item.Status = next; item.Version++;
        if (next == "VERIFIED") item.VerifiedOutcome = request.VerifiedOutcome!.Trim();
        var history = JsonSerializer.Deserialize<List<object>>(item.HistoryJson) ?? [];
        history.Add(new { state = next, actor = actor.DisplayName, actorId = actor.UserId, at = DateTimeOffset.UtcNow, note = request.Note ?? "Workflow transition", evidence = request.Evidence ?? [] });
        item.HistoryJson = JsonSerializer.Serialize(history);
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "EXCEPTION_TRANSITION", Resource = "ExceptionCase", ResourceId = item.CaseId, Scope = $"{le}/{shop}/{channel}", At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(new { previous = allowed.Length > 0 ? "state-version-checked" : "", next, item.Version }) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Ok(new { caseId = item.CaseId, status = item.Status, version = item.Version, verifiedOutcome = item.VerifiedOutcome });
    }

    [HttpPost("sources/{source}/cutover/precheck")]
    public async Task<IActionResult> Precheck(string source, [FromBody] CutoverRequest request, CancellationToken ct)
    {
        actor.RequireRole("Admin");
        var (le, shop, channel) = Scope;
        if (string.IsNullOrWhiteSpace(request.TargetAuthority)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Cần nguồn authority đích." });
        var authority = await db.SourceAuthorities.SingleOrDefaultAsync(x => x.Source == source && x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (authority is null) return NotFound();
        if (authority.Version != request.ExpectedVersion) return Conflict(new { code = "VERSION_CONFLICT", message = "Source version không khớp." });
        var openCases = await db.ExceptionCases.CountAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.Status != "CLOSED", ct);
        var pendingImports = await db.ImportBatches.CountAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.Status == "PREVIEW", ct);
        if (openCases > 0 || pendingImports > 0) return Conflict(new { code = "WAITING_EVIDENCE", message = $"Còn {openCases} case và {pendingImports} import preview chưa xử lý." });
        if (authority.CutoverPhase is not ("IDLE" or "ACTIVATED" or "ROLLED_BACK")) return Conflict(new { code = "VERSION_CONFLICT", message = "Đã có cutover đang xử lý." });
        authority.CutoverPhase = "PRECHECKED"; authority.PendingAuthority = request.TargetAuthority.Trim(); authority.CutoverRequestedBy = actor.UserId; authority.CutoverApprovedBy = null; authority.Version++;
        await AuditAsync("SOURCE_PRECHECK", source, new { request.TargetAuthority, authority.Version }, ct);
        return Ok(new { source, phase = authority.CutoverPhase, pendingAuthority = authority.PendingAuthority, version = authority.Version, openCases, pendingImports });
    }

    [HttpPost("sources/{source}/cutover/freeze")]
    public async Task<IActionResult> Freeze(string source, [FromBody] VersionRequest request, CancellationToken ct)
    {
        actor.RequireRole("Admin"); var (le, shop, channel) = Scope;
        var item = await db.SourceAuthorities.SingleOrDefaultAsync(x => x.Source == source && x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (item is null) return NotFound();
        if (item.Version != request.ExpectedVersion || item.CutoverPhase != "PRECHECKED") return Conflict(new { code = "VERSION_CONFLICT", message = "Precheck/version không còn hợp lệ." });
        item.IsWriter = false; item.Status = "FROZEN"; item.CutoverPhase = "FROZEN"; item.Version++;
        await AuditAsync("SOURCE_FREEZE", source, new { item.Version }, ct);
        return Ok(new { source, phase = item.CutoverPhase, version = item.Version });
    }

    [HttpPost("sources/{source}/cutover/reconcile")]
    public async Task<IActionResult> Reconcile(string source, [FromBody] ReconcileRequest request, CancellationToken ct)
    {
        actor.RequireRole("Admin"); var (le, shop, channel) = Scope;
        var item = await db.SourceAuthorities.SingleOrDefaultAsync(x => x.Source == source && x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (item is null) return NotFound();
        if (item.Version != request.ExpectedVersion || item.CutoverPhase != "FROZEN") return Conflict(new { code = "VERSION_CONFLICT", message = "Source chưa freeze hoặc version không khớp." });
        if (string.IsNullOrWhiteSpace(request.Checkpoint) || request.MappingVersion <= item.MappingVersion) return BadRequest(new { code = "VALIDATION_ERROR", message = "Checkpoint và mapping version mới là bắt buộc." });
        item.LastCheckpoint = request.Checkpoint.Trim(); item.MappingVersion = request.MappingVersion; item.CutoverPhase = "RECONCILED"; item.Version++;
        await AuditAsync("SOURCE_RECONCILE", source, new { item.LastCheckpoint, item.MappingVersion, item.Version }, ct);
        return Ok(new { source, phase = item.CutoverPhase, version = item.Version, mappingVersion = item.MappingVersion });
    }

    [HttpPost("sources/{source}/cutover/approve")]
    public async Task<IActionResult> Approve(string source, [FromBody] VersionRequest request, CancellationToken ct)
    {
        actor.RequireRole("Budget Owner", "Admin"); var (le, shop, channel) = Scope;
        var item = await db.SourceAuthorities.SingleOrDefaultAsync(x => x.Source == source && x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (item is null) return NotFound();
        if (item.Version != request.ExpectedVersion || item.CutoverPhase != "RECONCILED") return Conflict(new { code = "VERSION_CONFLICT", message = "Reconcile/version không còn hợp lệ." });
        if (item.CutoverRequestedBy == actor.UserId) return StatusCode(403, new { code = "SCOPE_DENIED", message = "Người đề xuất cutover không thể tự duyệt." });
        item.CutoverApprovedBy = actor.UserId; item.CutoverPhase = "APPROVED"; item.Version++;
        await AuditAsync("SOURCE_APPROVE", source, new { item.Version }, ct);
        return Ok(new { source, phase = item.CutoverPhase, version = item.Version });
    }

    [HttpPost("sources/{source}/cutover/activate")]
    public async Task<IActionResult> Activate(string source, [FromBody] VersionRequest request, CancellationToken ct)
    {
        actor.RequireRole("Admin"); var (le, shop, channel) = Scope;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var current = await db.SourceAuthorities.SingleOrDefaultAsync(x => x.Source == source && x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (current is null) return NotFound();
        if (current.Version != request.ExpectedVersion || current.CutoverPhase != "APPROVED" || current.CutoverApprovedBy == actor.UserId) return Conflict(new { code = "VERSION_CONFLICT", message = "Cutover chưa được người kiểm tra độc lập duyệt." });
        var target = await db.SourceAuthorities.SingleOrDefaultAsync(x => x.Source == current.PendingAuthority && x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (target is null)
        {
            target = new SourceAuthority { LegalEntityId = le, ShopId = shop, Channel = channel, Source = current.PendingAuthority!, Authority = "CONNECTED", Status = "READY", MappingVersion = current.MappingVersion, LastCheckpoint = current.LastCheckpoint };
            db.SourceAuthorities.Add(target);
        }
        current.IsWriter = false; current.Status = "LOCKED"; current.CutoverPhase = "ACTIVATED"; current.Version++;
        await db.SaveChangesAsync(ct);
        target.IsWriter = true; target.Status = "ACTIVE"; target.Version++;
        var otherWriters = await db.SourceAuthorities.Where(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel && x.Id != target.Id && x.IsWriter).ToListAsync(ct);
        foreach (var writer in otherWriters) { writer.IsWriter = false; writer.Status = "LOCKED"; writer.Version++; }
        await db.SaveChangesAsync(ct); await AuditAsync("SOURCE_ACTIVATE", source, new { target.Source, current.Version }, ct); await tx.CommitAsync(ct);
        return Ok(new { activeWriter = target.Source, mode = target.Authority, phase = "ACTIVATED", version = current.Version });
    }

    private async Task AuditAsync(string action, string resource, object details, CancellationToken ct)
    {
        var (le, shop, channel) = Scope;
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = action, Resource = "SourceAuthority", ResourceId = resource, Scope = $"{le}/{shop}/{channel}", At = DateTimeOffset.UtcNow, DetailsJson = JsonSerializer.Serialize(details) });
        await db.SaveChangesAsync(ct);
    }
}

public sealed record ExceptionTransition(string Status, int ExpectedVersion, string? VerifiedOutcome, List<string>? Evidence, string? Note);
public sealed record CutoverRequest(string TargetAuthority, int ExpectedVersion);
public sealed record VersionRequest(int ExpectedVersion);
public sealed record ReconcileRequest(string Checkpoint, int MappingVersion, int ExpectedVersion);
