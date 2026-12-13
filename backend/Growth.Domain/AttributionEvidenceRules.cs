namespace Growth.Domain;

public static class AttributionEvidenceRules
{
    public const string TimeBasis = "SOURCE_EVENT_TO_ORIGINAL_ORDER_UTC_V1";
    public static bool Matches(ConversionEvent item, string orderId, string currency, int windowDays) =>
        windowDays is >= 1 and <= 365 && item.OrderId == orderId && item.Currency == currency &&
        !string.IsNullOrWhiteSpace(item.SourceReference) && item.OrderOccurredAt is DateTimeOffset orderAt &&
        item.OccurredAt <= orderAt && item.OccurredAt >= orderAt.AddDays(-windowDays);
}
