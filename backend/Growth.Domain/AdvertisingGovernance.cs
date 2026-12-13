namespace Growth.Domain;
// Append-only, scoped decisions; subject references are opaque tokens, never contact details.
public sealed class AdvertisingGovernance
{
 public int Id { get; set; }
 public string LegalEntityId { get; set; } = "";
 public string ShopId { get; set; } = "";
 public string Channel { get; set; } = "";
 public string Kind { get; set; } = "";
 public string Reference { get; set; } = "";
 public int Version { get; set; }
 public string DataJson { get; set; } = "{}";
 public string ActorId { get; set; } = "";
 public string Reason { get; set; } = "";
 public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}
