using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Growth.Api.Security;
using Growth.Domain;
using Growth.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Growth.Api.Controllers;

[ApiController, Authorize, Route("api/growth/advertising")]
public sealed class AdvertisingGovernanceController(GrowthDbContext db, CurrentActor actor) : ControllerBase
{
 static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
 public static readonly string[] SafeAttributes = ["eventId", "campaignId", "valueMinor", "currency", "occurredAt"];
 IQueryable<AdvertisingGovernance> Scope => db.AdvertisingGovernance.Where(x=>x.LegalEntityId==actor.LegalEntities.First()&&x.ShopId==actor.Shops.First()&&x.Channel==actor.Channels.First());
 Task<AdvertisingGovernance?> Latest(string kind,string reference,CancellationToken ct)=>Scope.OrderByDescending(x=>x.Version).FirstOrDefaultAsync(x=>x.Kind==kind&&x.Reference==reference,ct);
 static bool Text(string? value,int max=1000)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=max;
 static bool Token(string value)=>Regex.IsMatch(value,@"^[A-Za-z][A-Za-z0-9_-]{2,79}$");
 static object View(AdvertisingGovernance x)=>new{x.Id,x.Kind,x.Reference,x.Version,data=JsonSerializer.Deserialize<JsonElement>(x.DataJson),x.ActorId,x.Reason,x.At};
 [HttpGet]
 public async Task<IActionResult> Read(CancellationToken ct){actor.RequireRole("Admin","Growth Analyst","Budget Owner","Finance Reviewer");var rows=await Scope.AsNoTracking().ToListAsync(ct);return Ok(new{safeAttributes=SafeAttributes,automaticDelivery=false,items=rows.OrderByDescending(x=>x.Id).Select(View)});}
 [HttpPost("{kind}/{reference}")]
 public async Task<IActionResult> Save(string kind,string reference,GovernanceCommand input,CancellationToken ct)
 {
  actor.RequireRole("Admin","Growth Analyst","Budget Owner");
  if(!Token(reference)||!Text(input.Reason)||input.ExpectedVersion<0||kind is not("policy" or "consent" or "content" or "review"))return BadRequest(new{code="INVALID_GOVERNANCE_INPUT"});
  if(kind=="policy"){actor.RequireRole("Admin");if(reference!="current")return BadRequest(new{code="POLICY_REFERENCE_REQUIRED"});}
  else if(kind=="review")actor.RequireRole("Admin","Budget Owner");
  else actor.RequireRole("Admin","Growth Analyst");
  string dataJson;
  var policy=await Latest("policy","current",ct);
  try{
   if(kind=="policy"){
    var data=input.Data.Deserialize<AdvertisingPolicy>(Json)!;
    if(!Text(data.Purpose,200)||!Text(data.Source,100)||!Text(data.Recipient,100)||!Text(data.Method,200)||!Text(data.Frequency,200)||!Text(data.Evidence)||data.AllowedAttributes is null||data.AllowedAttributes.Length==0||data.AllowedAttributes.Distinct().Count()!=data.AllowedAttributes.Length||data.AllowedAttributes.Except(SafeAttributes).Any())return BadRequest(new{code="INVALID_POLICY",message="Cần mục đích, nguồn, nơi nhận, cách thức, tần suất, chứng cứ phạm vi và danh mục thuộc tính an toàn."});
    dataJson=JsonSerializer.Serialize(data,Json);
   }else{
    if(policy is null)return Conflict(new{code="POLICY_REQUIRED"});
    if(kind=="consent"){
     var data=input.Data.Deserialize<AdvertisingConsent>(Json)!;
     if(data.PolicyVersion!=policy.Version||!Text(data.Evidence)||data.EffectiveAt==default||data.EffectiveAt>DateTimeOffset.UtcNow.AddMinutes(5))return BadRequest(new{code="INVALID_CONSENT"});
     var previous=await Latest("consent",reference,ct);
     if(previous is not null&&data.EffectiveAt<previous.DataJson.DeserializeConsent().EffectiveAt)return Conflict(new{code="CONSENT_TIME_REVERSED"});
     dataJson=JsonSerializer.Serialize(data,Json);
    }else if(kind=="content"){
     var data=input.Data.Deserialize<AdvertisingContent>(Json)!;
     if(data.PolicyVersion!=policy.Version||!Text(data.Title,200)||!Text(data.SourceReference)||!Text(data.ClaimsEvidence)||!Text(data.PersonalRightsEvidence))return BadRequest(new{code="CONTENT_EVIDENCE_REQUIRED"});
     dataJson=JsonSerializer.Serialize(data,Json);
    }else{
     var data=input.Data.Deserialize<AdvertisingReview>(Json)!;
     var content=await Latest("content",reference,ct);
     if(content is null)return NotFound(new{code="CONTENT_NOT_FOUND"});
     if(content.ActorId==actor.UserId)return Conflict(new{code="INDEPENDENT_REVIEW_REQUIRED"});
     if(data.ContentVersion!=content.Version||data.PolicyVersion!=policy.Version||content.DataJson.DeserializeContent().PolicyVersion!=policy.Version||!Text(data.Evidence))return Conflict(new{code="STALE_CONTENT_OR_POLICY"});
     dataJson=JsonSerializer.Serialize(data,Json);
    }
   }
  }catch(JsonException){return BadRequest(new{code="INVALID_GOVERNANCE_FIELDS"});}
  catch(NullReferenceException){return BadRequest(new{code="INVALID_GOVERNANCE_FIELDS"});}
  var last=await Latest(kind,reference,ct);
  if(last?.Version==input.ExpectedVersion+1&&last.DataJson==dataJson&&last.ActorId==actor.UserId&&last.Reason==input.Reason.Trim())return Ok(View(last));
  if((last?.Version??0)!=input.ExpectedVersion)return Conflict(new{code="VERSION_CONFLICT",message="Hồ sơ đã thay đổi; tải lại trước khi lưu."});
  var row=new AdvertisingGovernance{LegalEntityId=actor.LegalEntities.First(),ShopId=actor.Shops.First(),Channel=actor.Channels.First(),Kind=kind,Reference=reference,Version=input.ExpectedVersion+1,DataJson=dataJson,ActorId=actor.UserId,Reason=input.Reason.Trim()};
  db.AdvertisingGovernance.Add(row);
  db.AuditRecords.Add(new AuditRecord{ActorId=actor.UserId,Action="ADVERTISING_"+kind.ToUpperInvariant(),Resource="AdvertisingGovernance",ResourceId=reference,Scope=$"{row.LegalEntityId}/{row.ShopId}/{row.Channel}",At=row.At,DetailsJson=JsonSerializer.Serialize(new{row.Version,row.Reason})});
  try{await db.SaveChangesAsync(ct);}catch(DbUpdateException){return Conflict(new{code="VERSION_CONFLICT"});}
  return Ok(View(row));
 }
 [HttpPost("payload-check")]
 public async Task<IActionResult> Check(AdvertisingPayload input,CancellationToken ct)
 {
  actor.RequireRole("Admin","Growth Analyst");
  var policy=await Latest("policy","current",ct);if(policy is null)return Conflict(new{code="POLICY_REQUIRED"});
  var rules=policy.DataJson.DeserializePolicy();
  if(input.PolicyVersion!=policy.Version||input.Attributes is null||input.Attributes.Count==0||input.Attributes.Keys.Except(rules.AllowedAttributes).Any())return BadRequest(new{code="ATTRIBUTES_NOT_ALLOWED"});
  foreach(var (key,value) in input.Attributes){
   var valid=key switch{
    "eventId" or "campaignId"=>value.ValueKind==JsonValueKind.String&&Token(value.GetString()??""),
    "currency"=>value.ValueKind==JsonValueKind.String&&Regex.IsMatch(value.GetString()??"", "^[A-Z]{3}$"),
    "occurredAt"=>value.ValueKind==JsonValueKind.String&&value.TryGetDateTimeOffset(out _),
    "valueMinor"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt64(out _),_=>false};
   if(!valid)return BadRequest(new{code="INVALID_ATTRIBUTE_VALUE"});
  }
  var consentVersion=(int?)null;
  if(rules.ConsentRequired){
   if(!Token(input.SubjectReference??""))return BadRequest(new{code="OPAQUE_SUBJECT_REQUIRED"});
   var consent=await Latest("consent",input.SubjectReference!,ct);var data=consent?.DataJson.DeserializeConsent();
   if(data is null||!data.Granted||data.PolicyVersion!=policy.Version||data.EffectiveAt>DateTimeOffset.UtcNow)return Conflict(new{code="CONSENT_REQUIRED_OR_WITHDRAWN"});consentVersion=consent!.Version;
  }
  var content=await Latest("content",input.ContentReference??"",ct);var review=await Latest("review",input.ContentReference??"",ct);var approved=review?.DataJson.DeserializeReview();
  if(content is null||approved is null||!approved.Approved||approved.ContentVersion!=content.Version||approved.PolicyVersion!=policy.Version)return Conflict(new{code="CONTENT_APPROVAL_REQUIRED"});
  // No recipient connector exists: return validated attributes only; never enqueue or claim delivery.
  return Ok(new{status="VALIDATED_LOCAL_ONLY",automaticDelivery=false,policyVersion=policy.Version,consentVersion,contentVersion=content.Version,reviewVersion=review!.Version,rules.Purpose,rules.Source,rules.Recipient,attributes=input.Attributes});
 }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GovernanceCommand(int ExpectedVersion,string Reason,JsonElement Data);
public sealed record AdvertisingPolicy(bool ConsentRequired,string Purpose,string Source,string Recipient,string Method,string Frequency,string Evidence,string[] AllowedAttributes);
public sealed record AdvertisingConsent(bool Granted,int PolicyVersion,DateTimeOffset EffectiveAt,string Evidence);
public sealed record AdvertisingContent(string Title,string SourceReference,string ClaimsEvidence,string PersonalRightsEvidence,int PolicyVersion);
public sealed record AdvertisingReview(bool Approved,int ContentVersion,int PolicyVersion,string Evidence);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AdvertisingPayload(int PolicyVersion,string? SubjectReference,string ContentReference,Dictionary<string,JsonElement> Attributes);
internal static class AdvertisingJson
{
 static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
 internal static AdvertisingPolicy DeserializePolicy(this string value)=>JsonSerializer.Deserialize<AdvertisingPolicy>(value,Json)!;
 internal static AdvertisingConsent DeserializeConsent(this string value)=>JsonSerializer.Deserialize<AdvertisingConsent>(value,Json)!;
 internal static AdvertisingContent DeserializeContent(this string value)=>JsonSerializer.Deserialize<AdvertisingContent>(value,Json)!;
 internal static AdvertisingReview DeserializeReview(this string value)=>JsonSerializer.Deserialize<AdvertisingReview>(value,Json)!;
}
