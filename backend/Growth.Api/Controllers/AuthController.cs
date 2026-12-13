using System.Security.Claims;
using Growth.Api.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Growth.Api.Controllers;

[ApiController, Route("api/auth")]
public sealed class AuthController(IWebHostEnvironment environment, IAntiforgery antiforgery, CurrentActor actor, OperatorAccounts accounts) : ControllerBase
{
    private static readonly IReadOnlyDictionary<string, (string Id, string Name, string Role)> DemoAccounts = new Dictionary<string, (string, string, string)>
    {
        ["analyst"] = ("demo-analyst", "Growth Analyst", "Growth Analyst"),
        ["finance"] = ("demo-finance", "Finance Reviewer", "Finance Reviewer"),
        ["owner"] = ("demo-owner", "Budget Owner", "Budget Owner"),
        ["admin"] = ("demo-admin", "Admin", "Admin"),
        ["oms-integration"] = ("demo-oms-integration", "OMS Integration", "Integration"),
        ["finance-integration"] = ("demo-finance-integration", "Finance Integration", "Integration"),
    };

    [AllowAnonymous, HttpGet("csrf")]
    public IActionResult Csrf() { var token = antiforgery.GetAndStoreTokens(HttpContext); return Ok(new { requestToken = token.RequestToken }); }

    [AllowAnonymous, HttpPost("login"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("sign-in")]
    public async Task<IActionResult> Login([FromBody] OperatorLoginRequest request)
    {
        var principal = accounts.Authenticate(request.Username, request.Password);
        if(principal is null && environment.IsDevelopment() && request.Password=="GrowthDemo!2026")return await DemoLogin(new DemoLoginRequest(request.Username.Trim().ToLowerInvariant()));
        if (principal is null) return Unauthorized(new { message = "Tên đăng nhập hoặc mật khẩu không đúng." });
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
        HttpContext.User = principal;
        return Session();
    }

    [AllowAnonymous, HttpPost("demo-login"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("sign-in")]
    public async Task<IActionResult> DemoLogin([FromBody] DemoLoginRequest request)
    {
        if (!environment.IsDevelopment()) return NotFound();
        if (!DemoAccounts.TryGetValue(request.Account, out var demo)) return BadRequest(new { code = "VALIDATION_ERROR", message = "Tài khoản demo không hợp lệ." });
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, demo.Id), new(ClaimTypes.Name, demo.Name), new(ClaimTypes.Role, demo.Role), new("legalEntity", "LE-DEMO"), new("shop", "SHOP-DEMO"), new("channel", "TIKTOK") };
        if (request.Account == "oms-integration") claims.Add(new Claim("integrationSource", "OMS"));
        if (request.Account == "finance-integration") claims.Add(new Claim("integrationSource", "FINANCE"));
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        return Ok(new { userId = demo.Id, displayName = demo.Name, role = demo.Role, scope = new { legalEntityId = "LE-DEMO", shopId = "SHOP-DEMO", channel = "TIKTOK" } });
    }

    [Authorize, HttpGet("session")]
    public IActionResult Session() => Ok(new { userId = actor.UserId, displayName = actor.DisplayName, roles = actor.Roles, scope = new { legalEntityIds = actor.LegalEntities, shopIds = actor.Shops, channels = actor.Channels } });

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout() { await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); return NoContent(); }
}

public sealed record DemoLoginRequest(string Account);
public sealed record OperatorLoginRequest(string Username, string Password);
