using Prototype.Access;
using System.Security.Claims;
using System.Text.Json;
using Growth.Api.Security;
using Growth.Infrastructure.Persistence;
using Growth.Infrastructure.Reporting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("sign-in", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options => options.JsonSerializerOptions.MaxDepth = 32);
builder.Services.AddDataProtection().SetApplicationName("Commerce.Growth")
    .PersistKeysToFileSystem(Directory.CreateDirectory(builder.Configuration["DataProtection:Path"] ?? Path.Combine(builder.Environment.ContentRootPath, ".data", "keys")));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentActor>();
builder.Services.AddSingleton(new OperatorAccounts(builder.Configuration));
builder.Services.AddDbContext<GrowthDbContext>(options => options.UseSqlite(builder.Configuration.GetConnectionString("GrowthDb") ?? "Data Source=growth.db"));
builder.Services.AddScoped<GrowthReportingService>();
var secureCookies = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
builder.Services.AddAntiforgery(options => { options.HeaderName = "X-CSRF-TOKEN"; options.Cookie.Name = "growth.csrf"; options.Cookie.HttpOnly = true; options.Cookie.SameSite = SameSiteMode.Strict; options.Cookie.SecurePolicy = secureCookies; });
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "growth.session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = secureCookies;
    options.ExpireTimeSpan = TimeSpan.FromHours(4);
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = async context =>
    {
        var accounts = context.HttpContext.RequestServices.GetRequiredService<OperatorAccounts>();
        if (accounts.IsCurrent(context.Principal) ||
            (builder.Environment.IsDevelopment() && !accounts.HasOperatorSession(context.Principal))) return;
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    };
});
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    options.AddPolicy("Integration", policy => policy.RequireRole("Integration"));
});
builder.Services.AddControllers().AddJsonOptions(options => options.JsonSerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 10_000_000;
});
builder.AddModuleAccess();
var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/internal"))
            context.Response.Headers.CacheControl = "no-store";
        return Task.CompletedTask;
    });
    await next();
});
app.UseExceptionHandler();
app.UseRouting();
app.UseRateLimiter();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }
app.UseAuthentication(); app.UsePrototypeAccess();
app.Use(async (context, next) =>
{
    try
    {
        var path = context.Request.Path.Value?.TrimEnd('/');
        var login = string.Equals(path, "/api/auth/demo-login", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path, "/api/auth/login", StringComparison.OrdinalIgnoreCase);
        if (context.Request.Path.StartsWithSegments("/api") && context.Request.Method is not ("GET" or "HEAD" or "OPTIONS") && (context.User.Identity?.IsAuthenticated == true || login))
            await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);
        await next();
    }
    catch (Exception error)
    {
        var (status, code) = error switch
        {
            AntiforgeryValidationException => (400, "CSRF_VALIDATION_FAILED"),
            UnauthorizedAccessException => (403, "SCOPE_DENIED"),
            KeyNotFoundException => (404, "NOT_FOUND"),
            ArgumentException => (400, "VALIDATION_ERROR"),
            DbUpdateException => (409, "VERSION_CONFLICT"),
            InvalidOperationException => (409, "VERSION_CONFLICT"),
            _ => (500, "INTERNAL_ERROR"),
        };
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        var correlationId = context.TraceIdentifier;
        await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = status >= 500 ? "Lỗi xử lý Growth." : error.Message, Detail = status >= 500 ? null : error.Message, Extensions = { ["code"] = code, ["correlationId"] = correlationId } });
    }
});
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", async (GrowthDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503))
    .AllowAnonymous();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GrowthDbContext>();
    await DatabaseInitializer.InitializeAsync(db, app.Environment.IsDevelopment());
    foreach (var (legalEntity, shop, channel) in app.Services.GetRequiredService<OperatorAccounts>().Scopes)
    {
        if (!await db.SourceAuthorities.AnyAsync(item => item.LegalEntityId == legalEntity && item.ShopId == shop && item.Channel == channel))
            db.SourceAuthorities.Add(new Growth.Domain.SourceAuthority
            {
                LegalEntityId = legalEntity, ShopId = shop, Channel = channel, Source = "LOCAL_CSV",
                Authority = "LOCAL_IMPORT", Status = "ACTIVE", IsWriter = true
            });
    }
    await db.SaveChangesAsync();
}
if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("DemoData:Enabled"))
    await using (var demoScope = app.Services.CreateAsyncScope()) await UiDemoSeed.InitializeAsync(demoScope.ServiceProvider.GetRequiredService<GrowthDbContext>());
app.Run();

public partial class Program;
