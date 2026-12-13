using System.Text.Json;
using Growth.Api.Security;
using Growth.Domain;
using Growth.Infrastructure.Persistence;
using Growth.Infrastructure.Reporting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Growth.Api.Controllers;

[ApiController, Authorize, Route("api/growth")]
public sealed class PlanningController(GrowthDbContext db, CurrentActor actor, GrowthReportingService reports, IConfiguration configuration) : ControllerBase
{
    private const string RuleVersion = "growth-proposal-v2";
    private const int SampleDays = 30;
    private async Task<(long? MinimumSpendMinor, int? MinimumSampleSize, int PolicyVersion)> RulesAsync(CancellationToken ct)
    {
        var (le, shop, channel) = Scope;
        var policy = await db.GrowthPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.LegalEntityId == le && x.ShopId == shop && x.Channel == channel, ct);
        if (policy is not null) return (policy.MinimumSpendMinor, policy.MinimumSampleSize, policy.Version);
        var spend = configuration.GetValue<long?>("ProposalRules:MinimumSpendMinor");
        var size = configuration.GetValue<int?>("ProposalRules:MinimumSampleSize");
        return (spend > 0 ? spend : null, size > 0 ? size : null, 0);
    }
    private static string RuleName(int version) => version == 0 ? RuleVersion : $"{RuleVersion}-policy-{version}";

    private (string LegalEntity, string Shop, string Channel) Scope =>
        (actor.LegalEntities.First(), actor.Shops.First(), actor.Channels.First());

    [HttpGet("offer-scenarios")]
    public async Task<IActionResult> OfferScenarios(CancellationToken ct)
    {
        var (legalEntity, shop, channel) = Scope;
        var rows = await db.OfferScenarios.AsNoTracking()
            .Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel)
            .OrderByDescending(x => x.Id).Take(200).ToListAsync(ct);
        return Ok(new
        {
            scenarios = rows.OrderByDescending(x => x.CreatedAt).Select(ToScenario),
            costComponents = CostComponents,
            coverageStatus = rows.Any(x => x.ContributionMinor is not null) ? "COMPLETE" : "INCOMPLETE"
        });
    }

    [HttpPost("offer-scenarios")]
    public async Task<IActionResult> CreateOfferScenario([FromBody] CreateOfferScenarioRequest request, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin");
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Cần nhập tên kịch bản." });
        if (request.Name.Trim().Length > 160)
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Tên kịch bản tối đa 160 ký tự." });
        if (request.Currency is not (null or "VND"))
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Phiên bản hiện tại chỉ nhận VND." });
        var values = new long?[] { request.RevenueMinor, request.AdsMinor, request.BookingMinor, request.VoucherMinor,
            request.CommissionMinor, request.CogsMinor, request.ShippingMinor, request.FeesMinor };
        if (values.Any(x => x < 0))
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Giá trị tiền không được âm." });

        long? contribution = null;
        if (values.All(x => x.HasValue))
        {
            try
            {
                contribution = checked(request.RevenueMinor!.Value - request.AdsMinor!.Value - request.BookingMinor!.Value
                    - request.VoucherMinor!.Value - request.CommissionMinor!.Value - request.CogsMinor!.Value
                    - request.ShippingMinor!.Value - request.FeesMinor!.Value);
            }
            catch (OverflowException)
            {
                return BadRequest(new { code = "VALIDATION_ERROR", message = "Tổng cấu phần vượt giới hạn tính toán." });
            }
        }

        var (legalEntity, shop, channel) = Scope;
        var item = new OfferScenario
        {
            ScenarioId = $"OFFER-{Guid.NewGuid():N}", LegalEntityId = legalEntity, ShopId = shop, Channel = channel,
            Name = request.Name.Trim(), RevenueMinor = request.RevenueMinor, AdsMinor = request.AdsMinor,
            BookingMinor = request.BookingMinor, VoucherMinor = request.VoucherMinor, CommissionMinor = request.CommissionMinor,
            CogsMinor = request.CogsMinor, ShippingMinor = request.ShippingMinor, FeesMinor = request.FeesMinor,
            ContributionMinor = contribution, Currency = "VND", Status = "DRAFT", CreatedBy = actor.DisplayName,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.OfferScenarios.Add(item);
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "OFFER_SCENARIO_CREATED", Resource = "OfferScenario", ResourceId = item.ScenarioId, Scope = $"{legalEntity}/{shop}/{channel}", At = item.CreatedAt, DetailsJson = JsonSerializer.Serialize(new { item.Status, item.ContributionMinor }) });
        await db.SaveChangesAsync(ct);
        return Created($"/api/growth/offer-scenarios/{item.ScenarioId}", ToScenario(item));
    }

    [HttpGet("optimization-proposals")]
    public async Task<IActionResult> Proposals(CancellationToken ct)
    {
        var (legalEntity, shop, channel) = Scope;
        var rule = await RulesAsync(ct);
        var rows = await db.OptimizationProposals.AsNoTracking()
            .Where(x => x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel)
            .OrderByDescending(x => x.Id).Take(200).ToListAsync(ct);
        return Ok(new
        {
            items = rows.OrderByDescending(x => x.CreatedAt).Select(ToProposal),
            rules = new { ruleVersion = RuleName(rule.PolicyVersion), minimumSpendMinor = rule.MinimumSpendMinor, minimumSampleSize = rule.MinimumSampleSize, sampleDays = SampleDays, currency = "VND" },
            statusDefinitions = new[] { "PROPOSED", "APPROVED", "REJECTED" }
        });
    }

    [HttpPost("optimization-proposals")]
    public async Task<IActionResult> CreateProposal([FromBody] CreateProposalRequest request, CancellationToken ct)
    {
        actor.RequireRole("Growth Analyst", "Admin");
        var reason = request.Reason?.Trim();
        var evidence = request.Evidence?.Select(x => x?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray() ?? [];
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 2000)
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Lý do là bắt buộc và tối đa 2000 ký tự." });
        if (evidence.Length is < 1 or > 20 || evidence.Any(x => x!.Length > 256))
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Cần 1–20 mã bằng chứng, mỗi mã tối đa 256 ký tự." });

        var (legalEntity, shop, channel) = Scope;
        var rule = await RulesAsync(ct);
        var sampleStatus = "INSUFFICIENT";
        var to = DateOnly.FromDateTime(DateTime.UtcNow);
        var from = to.AddDays(1 - SampleDays);
        (decimal SpendMinor, int SampleSize)? sample = null;
        if (rule.MinimumSpendMinor is long minimumSpend && rule.MinimumSampleSize is int minimumSample)
        {
            sample = await reports.ProposalSampleAsync(legalEntity, shop, channel, from, to, ct);
            if (sample.Value.SpendMinor >= minimumSpend && sample.Value.SampleSize >= minimumSample)
                sampleStatus = "SUFFICIENT";
        }
        var item = new OptimizationProposal
        {
            ProposalId = $"PROP-{Guid.NewGuid():N}", LegalEntityId = legalEntity, ShopId = shop, Channel = channel,
            Reason = reason, EvidenceJson = JsonSerializer.Serialize(evidence), RuleVersion = RuleName(rule.PolicyVersion),
            Status = "PROPOSED", SampleStatus = sampleStatus, CreatedByUserId = actor.UserId,
            CreatedBy = actor.DisplayName, CreatedAt = DateTimeOffset.UtcNow, Version = 1
        };
        db.OptimizationProposals.Add(item);
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "OPTIMIZATION_PROPOSAL_CREATED", Resource = "OptimizationProposal", ResourceId = item.ProposalId, Scope = $"{legalEntity}/{shop}/{channel}", At = item.CreatedAt, DetailsJson = JsonSerializer.Serialize(new { item.Status, evidenceCount = evidence.Length, item.RuleVersion, item.SampleStatus, from, to, rule.MinimumSpendMinor, rule.MinimumSampleSize, measuredSpendMinor = sample?.SpendMinor, measuredSampleSize = sample?.SampleSize }) });
        await db.SaveChangesAsync(ct);
        return Created($"/api/growth/optimization-proposals/{item.ProposalId}", ToProposal(item));
    }

    [HttpPost("optimization-proposals/{proposalId}/transition")]
    public async Task<IActionResult> TransitionProposal(string proposalId, [FromBody] ProposalTransitionRequest request, CancellationToken ct)
    {
        actor.RequireRole("Finance Reviewer", "Budget Owner", "Admin");
        var (legalEntity, shop, channel) = Scope;
        var item = await db.OptimizationProposals.SingleOrDefaultAsync(x => x.ProposalId == proposalId && x.LegalEntityId == legalEntity && x.ShopId == shop && x.Channel == channel, ct);
        if (item is null) return NotFound();
        if (item.Version != request.ExpectedVersion)
            return Conflict(new { code = "VERSION_CONFLICT", message = "Đề xuất đã được cập nhật; tải lại trước khi thử." });
        if (item.Status != "PROPOSED" || request.Status is not ("APPROVED" or "REJECTED"))
            return Conflict(new { code = "INVALID_TRANSITION", message = "Chỉ đề xuất PROPOSED mới có thể được duyệt hoặc từ chối." });
        if (item.CreatedByUserId == actor.UserId)
            return StatusCode(403, new { code = "SCOPE_DENIED", message = "Người tạo đề xuất không thể tự duyệt." });
        var rejectionReason = request.Reason?.Trim();
        if (request.Status == "REJECTED" && string.IsNullOrWhiteSpace(rejectionReason))
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Cần nêu lý do từ chối." });
        if (rejectionReason?.Length > 1000)
            return BadRequest(new { code = "VALIDATION_ERROR", message = "Lý do review tối đa 1000 ký tự." });

        var currentRules = await RulesAsync(ct);
        if (request.Status == "APPROVED" && item.RuleVersion != RuleName(currentRules.PolicyVersion))
            return Conflict(new { code = "RULES_CHANGED", message = "Cấu hình đã thay đổi sau khi lập đề xuất. Giữ hồ sơ cũ và tạo đề xuất đánh giá mới trước khi duyệt." });
        var previous = item.Status;
        item.Status = request.Status;
        item.ReviewedByUserId = actor.UserId;
        item.ReviewedBy = actor.DisplayName;
        item.ReviewedAt = DateTimeOffset.UtcNow;
        item.RejectionReason = request.Status == "REJECTED" ? rejectionReason : null;
        item.Version++;
        db.AuditRecords.Add(new AuditRecord { ActorId = actor.UserId, Action = "OPTIMIZATION_PROPOSAL_REVIEWED", Resource = "OptimizationProposal", ResourceId = item.ProposalId, Scope = $"{legalEntity}/{shop}/{channel}", At = item.ReviewedAt.Value, DetailsJson = JsonSerializer.Serialize(new { previous, next = item.Status, item.Version, item.RejectionReason }) });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { code = "VERSION_CONFLICT", message = "Đề xuất vừa được người khác cập nhật." }); }
        return Ok(ToProposal(item));
    }

    private static object ToScenario(OfferScenario x) => new
    {
        scenarioId = x.ScenarioId, name = x.Name, revenueMinor = x.RevenueMinor, adsMinor = x.AdsMinor,
        bookingMinor = x.BookingMinor, voucherMinor = x.VoucherMinor, commissionMinor = x.CommissionMinor,
        cogsMinor = x.CogsMinor, shippingMinor = x.ShippingMinor, feesMinor = x.FeesMinor,
        contributionMinor = x.ContributionMinor, currency = x.Currency, status = x.Status, createdBy = x.CreatedBy, createdAt = x.CreatedAt
    };

    private static object ToProposal(OptimizationProposal x) => new
    {
        proposalId = x.ProposalId, scope = $"{x.ShopId} / {x.Channel}", reason = x.Reason,
        evidence = JsonSerializer.Deserialize<string[]>(x.EvidenceJson) ?? [], ruleVersion = x.RuleVersion,
        status = x.Status, sampleStatus = x.SampleStatus, createdBy = x.CreatedBy, createdAt = x.CreatedAt,
        reviewedBy = x.ReviewedBy, reviewedAt = x.ReviewedAt, rejectionReason = x.RejectionReason, version = x.Version
    };

    private static readonly object[] CostComponents =
    [
        new { id = "revenue", label = "Doanh thu thuần" }, new { id = "ads", label = "Chi phí Ads" },
        new { id = "booking", label = "Booking / livestream" }, new { id = "voucher", label = "Voucher người bán tài trợ" },
        new { id = "commission", label = "Hoa hồng" }, new { id = "cogs", label = "Giá vốn" },
        new { id = "shipping", label = "Vận chuyển người bán chịu" }, new { id = "fees", label = "Phí nền tảng" }
    ];
}

public sealed record CreateOfferScenarioRequest(
    string Name,
    long? RevenueMinor,
    long? AdsMinor,
    long? BookingMinor,
    long? VoucherMinor,
    long? CommissionMinor,
    long? CogsMinor,
    long? ShippingMinor,
    long? FeesMinor,
    string? Currency);

public sealed record CreateProposalRequest(string Reason, List<string>? Evidence);
public sealed record ProposalTransitionRequest(string Status, int ExpectedVersion, string? Reason);
