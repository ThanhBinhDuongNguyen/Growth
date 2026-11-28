using System.Security.Claims;

namespace Growth.Api.Security;

public sealed class CurrentActor(IHttpContextAccessor accessor)
{
    private ClaimsPrincipal User => accessor.HttpContext?.User ?? new ClaimsPrincipal();
    public string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    public string DisplayName => User.Identity?.Name ?? UserId;
    public IReadOnlyList<string> Roles => User.FindAll(ClaimTypes.Role).Select(x => x.Value).ToArray();
    public IReadOnlyList<string> Shops => User.FindAll("shop").Select(x => x.Value).ToArray();
    public IReadOnlyList<string> LegalEntities => User.FindAll("legalEntity").Select(x => x.Value).ToArray();
    public IReadOnlyList<string> Channels => User.FindAll("channel").Select(x => x.Value).ToArray();
    public IReadOnlyList<string> IntegrationSources => User.FindAll("integrationSource").Select(x => x.Value).ToArray();
    public bool HasRole(params string[] roles) => roles.Any(Roles.Contains);
    public void RequireRole(params string[] roles)
    {
        if (!HasRole(roles)) throw new UnauthorizedAccessException("Bạn không có quyền thực hiện thao tác này.");
    }
    public void RequireScope(string legalEntity, string shop, string channel)
    {
        if (!LegalEntities.Contains(legalEntity) || !Shops.Contains(shop) || !Channels.Contains(channel)) throw new KeyNotFoundException("Không tìm thấy tài nguyên trong phạm vi được cấp.");
    }
    public void RequireIntegrationSource(string source)
    {
        if (!IntegrationSources.Contains(source, StringComparer.OrdinalIgnoreCase)) throw new UnauthorizedAccessException("Integration principal không được cấp cho nguồn sự kiện này.");
    }
}
