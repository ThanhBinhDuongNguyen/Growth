namespace Growth.Domain;

public static class AttributionMoney
{
    // Largest remainder keeps campaign shares equal to the rounded attributed total, even for one minor unit.
    public static long Allocate(long amount,IEnumerable<AttributionAssignment> assignments,string campaignId)
    {
        var weights=assignments.GroupBy(x=>x.CampaignId).Select(g=>new {Campaign=g.Key,Weight=g.Sum(x=>x.WeightBasisPoints)}).OrderBy(x=>x.Campaign,StringComparer.Ordinal).ToArray();
        if(weights.Any(x=>x.Weight<0)||weights.Sum(x=>x.Weight)>10000) throw new InvalidOperationException("Tổng trọng số vượt 100%.");
        var magnitude=Math.Abs((decimal)amount);
        var parts=weights.Select(x=>new {x.Campaign,Exact=magnitude*x.Weight/10000m,Floor=decimal.Floor(magnitude*x.Weight/10000m)}).ToArray();
        var remaining=(int)(decimal.Round(magnitude*weights.Sum(x=>x.Weight)/10000m,0,MidpointRounding.AwayFromZero)-parts.Sum(x=>x.Floor));
        var bonuses=parts.OrderByDescending(x=>x.Exact-x.Floor).ThenBy(x=>x.Campaign,StringComparer.Ordinal).Take(remaining).Select(x=>x.Campaign).ToHashSet(StringComparer.Ordinal);
        var part=parts.SingleOrDefault(x=>x.Campaign==campaignId);
        return part is null?0:checked((long)((part.Floor+(bonuses.Contains(campaignId)?1:0))*Math.Sign(amount)));
    }
}
