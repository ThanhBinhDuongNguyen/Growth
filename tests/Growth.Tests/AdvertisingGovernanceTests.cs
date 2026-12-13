using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Growth.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
namespace Growth.Tests;
public sealed class AdvertisingGovernanceTests
{
 static async Task Login(HttpClient c,string account){var token=(await c.GetFromJsonAsync<JsonElement>("/api/auth/csrf")).GetProperty("requestToken").GetString();using var r=new HttpRequestMessage(HttpMethod.Post,"/api/auth/demo-login"){Content=JsonContent.Create(new{account})};r.Headers.Add("X-CSRF-TOKEN",token);(await c.SendAsync(r)).EnsureSuccessStatusCode();}
 static async Task<HttpResponseMessage> Post(HttpClient c,string path,object data){var token=(await c.GetFromJsonAsync<JsonElement>("/api/auth/csrf")).GetProperty("requestToken").GetString();using var r=new HttpRequestMessage(HttpMethod.Post,"/api/growth/advertising/"+path){Content=JsonContent.Create(data)};r.Headers.Add("X-CSRF-TOKEN",token);return await c.SendAsync(r);}
 static object Policy(int version=0)=>new{expectedVersion=version,reason="DEMO policy evidence",data=new{consentRequired=true,purpose="DEMO measurement",source="DEMO-WEB",recipient="DEMO-ADS",method="DEMO permitted content",frequency="DEMO once daily",evidence="DEMO scope approval",allowedAttributes=new[]{"eventId","currency","valueMinor"}}};
 static object Consent(bool granted,int version=0)=>new{expectedVersion=version,reason="DEMO subject decision",data=new{granted,policyVersion=1,effectiveAt="2026-11-01T00:00:00Z",evidence="DEMO consent record"}};
 static object Content(int version=0)=>new{expectedVersion=version,reason="DEMO creative evidence",data=new{title="DEMO content",sourceReference="DEMO-v1.pdf",claimsEvidence="DEMO factual evidence",personalRightsEvidence="DEMO rights agreement",policyVersion=1}};
 static object Review(int contentVersion=1,int version=0)=>new{expectedVersion=version,reason="DEMO independent review",data=new{approved=true,contentVersion,policyVersion=1,evidence="DEMO review source"}};
 static object Payload()=>new{policyVersion=1,subjectReference="SUBJECT-DEMO",contentReference="CONTENT-DEMO",attributes=new{eventId="EVENT-DEMO",currency="VND",valueMinor=120}};
 [Fact] public async Task Consent_revocation_blocks_payload_and_policy_change_invalidates_old_evidence()
 {
  using var f=new GrowthApiFactory();using var c=f.CreateClient();await Login(c,"admin");(await Post(c,"policy/current",Policy())).EnsureSuccessStatusCode();
  await Login(c,"analyst");(await Post(c,"consent/SUBJECT-DEMO",Consent(true))).EnsureSuccessStatusCode();(await Post(c,"content/CONTENT-DEMO",Content())).EnsureSuccessStatusCode();
  Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,"review/CONTENT-DEMO",Review())).StatusCode);
  Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"payload-check",Payload())).StatusCode);
  await Login(c,"owner");(await Post(c,"review/CONTENT-DEMO",Review())).EnsureSuccessStatusCode();
  await Login(c,"analyst");var good=await Post(c,"payload-check",Payload());good.EnsureSuccessStatusCode();Assert.False((await good.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("automaticDelivery").GetBoolean());
  (await Post(c,"consent/SUBJECT-DEMO",Consent(false,1))).EnsureSuccessStatusCode();Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"payload-check",Payload())).StatusCode);
  await Login(c,"admin");(await Post(c,"policy/current",Policy(1))).EnsureSuccessStatusCode();Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,"payload-check",Payload())).StatusCode);
  using var scope=f.Services.CreateScope();var db=scope.ServiceProvider.GetRequiredService<GrowthDbContext>();Assert.Equal(2,await db.AdvertisingGovernance.CountAsync(x=>x.Kind=="consent"));
 }
 [Fact] public async Task Independent_review_versions_replay_and_unknown_fields_are_enforced()
 {
  using var f=new GrowthApiFactory();using var c=f.CreateClient();await Login(c,"admin");(await Post(c,"policy/current",Policy())).EnsureSuccessStatusCode();(await Post(c,"content/CONTENT-DEMO",Content())).EnsureSuccessStatusCode();
  Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"review/CONTENT-DEMO",Review())).StatusCode);
  var duplicate=await Post(c,"content/CONTENT-DEMO",Content());duplicate.EnsureSuccessStatusCode();Assert.Equal(1,(await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32());
  await Login(c,"owner");(await Post(c,"review/CONTENT-DEMO",Review())).EnsureSuccessStatusCode();
  await Login(c,"admin");(await Post(c,"content/CONTENT-DEMO",Content(1))).EnsureSuccessStatusCode();(await Post(c,"consent/SUBJECT-DEMO",Consent(true))).EnsureSuccessStatusCode();Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"payload-check",Payload())).StatusCode);
  Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,"consent/SUBJECT-DEMO",new{expectedVersion=1,reason="DEMO",data=new{granted=true,policyVersion=1,effectiveAt="2026-11-01T00:00:00Z",evidence="DEMO",email="private@example.invalid"}})).StatusCode);
 }
 [Fact] public async Task Raw_personal_fields_roles_and_bad_values_are_rejected_without_persistence()
 {
  using var f=new GrowthApiFactory();using var c=f.CreateClient();await Login(c,"finance");Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,"policy/current",Policy())).StatusCode);
  await Login(c,"admin");(await Post(c,"policy/current",Policy())).EnsureSuccessStatusCode();
  Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,"payload-check",new{policyVersion=1,subjectReference="SUBJECT-DEMO",contentReference="CONTENT-DEMO",attributes=new{email="private@example.invalid"}})).StatusCode);
  Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,"payload-check",new{policyVersion=1,subjectReference="SUBJECT-DEMO",contentReference="CONTENT-DEMO",attributes=new{valueMinor="private@example.invalid"}})).StatusCode);
  Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,"consent/raw@example.invalid",Consent(true))).StatusCode);
  using var scope=f.Services.CreateScope();var db=scope.ServiceProvider.GetRequiredService<GrowthDbContext>();Assert.Equal(1,await db.AdvertisingGovernance.CountAsync());Assert.DoesNotContain("private@example.invalid",string.Join("",await db.AuditRecords.Select(x=>x.DetailsJson).ToArrayAsync()));
 }
}
