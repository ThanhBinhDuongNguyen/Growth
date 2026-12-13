using Prototype.Access;
using Microsoft.EntityFrameworkCore;

public static class ModuleAccessRegistration
{
 public static void AddModuleAccess(this WebApplicationBuilder builder)
 {
  var profile=System.Text.Json.JsonSerializer.Deserialize<AccessModule>("""{"id":"growth","title":"Marketing & Growth","loginPath":"/api/auth/login","loginField":"username","logoutPath":"/api/auth/logout","csrfPath":"/api/auth/csrf","demoPassword":"GrowthDemo!2026","demoUsers":["admin","analyst","finance","owner"],"roles":["Growth Analyst","Finance Reviewer","Budget Owner"],"screens":[{"id":"report","label":"Báo cáo hiệu quả","href":"/?screen=report","apiPrefixes":["/api/growth/report"]},{"id":"attribution","label":"Đối chiếu attribution","href":"/?screen=attribution","apiPrefixes":["/api/growth/attribution","/api/growth/campaign-mappings","/api/growth/conversions"]},{"id":"offers","label":"Kịch bản thương mại","href":"/?screen=offers","apiPrefixes":["/api/growth/offer-scenarios"]},{"id":"proposals","label":"Đề xuất","href":"/?screen=proposals","apiPrefixes":["/api/growth/optimization-proposals"]},{"id":"imports","label":"Nhập dữ liệu","href":"/?screen=imports","apiPrefixes":["/api/growth/imports"]},{"id":"exceptions","label":"Ngoại lệ","href":"/?screen=exceptions","apiPrefixes":["/api/growth/exceptions"]},{"id":"sources","label":"Cấu hình nguồn","href":"/?screen=sources","apiPrefixes":["/api/growth/sources","/api/growth/policy","/api/growth/advertising"]},{"id":"exports","label":"Xuất báo cáo","href":"/?screen=exports","apiPrefixes":["/api/growth/exports"]}],"roleScreens":{"Growth Analyst":["report","attribution","offers","proposals","imports","exceptions","sources","exports"],"Finance Reviewer":["report","attribution","offers","proposals","exceptions","exports"],"Budget Owner":["report","attribution","offers","proposals","sources","exports"]},"rolePermissions":{}}""",new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
  builder.AddPrototypeAccess(profile,sp=>sp.GetRequiredService<Growth.Infrastructure.Persistence.GrowthDbContext>().Database.GetConnectionString()!);
 }
}
