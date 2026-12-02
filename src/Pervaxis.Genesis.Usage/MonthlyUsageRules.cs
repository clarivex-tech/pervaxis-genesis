// Copyright © Clarivex Technologies. All rights reserved.

namespace Pervaxis.Genesis.Usage;

/// <summary>
/// The monthly limit rules for one tenant and meter, with no storage. A hold counts against the limit at once,
/// so two calls cannot both use the last units.
/// </summary>
public sealed record MonthlyUsageRules(long Limit, long Used, long Reserved)
{
    /// <summary>Gets the units still available for new holds.</summary>
    public long Available => Math.Max(0, Limit - Used - Reserved);

    /// <summary>Returns whether a hold of <paramref name="units"/> fits under the limit.</summary>
    public bool CanReserve(long units) => units > 0 && units <= Available;

    /// <summary>Adds a hold, or throws when it would pass the limit.</summary>
    public MonthlyUsageRules Reserve(long units)
    {
        if (units <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(units), "A hold must be at least one unit.");
        }
        if (!CanReserve(units))
        {
            throw new InvalidOperationException("The hold would pass the monthly limit.");
        }
        return this with { Reserved = Reserved + units };
    }

    /// <summary>Moves a hold into used units, and returns the part that was not used to the available pool.</summary>
    public MonthlyUsageRules Commit(long reservedUnits, long actualUnits)
    {
        if (actualUnits < 0 || actualUnits > reservedUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(actualUnits), "Actual units must be between zero and the reserved units.");
        }
        return this with { Reserved = Reserved - reservedUnits, Used = Used + actualUnits };
    }

    /// <summary>Returns a whole hold to the available pool, for example when a call failed before model work.</summary>
    public MonthlyUsageRules Release(long reservedUnits) =>
        this with { Reserved = Math.Max(0, Reserved - reservedUnits) };
}
