// Copyright © Clarivex Technologies. All rights reserved.

namespace Pervaxis.Genesis.Usage.AWS.Options;

/// <summary>Settings for the DynamoDB tenant usage ledger.</summary>
public sealed class DynamoDbUsageOptions
{
    /// <summary>The DynamoDB table with partition key <c>tenantId</c> and sort key <c>meterMonth</c>.</summary>
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// The monthly limit per meter, in units. A meter without a limit is refused, so a missing setting fails closed.
    /// </summary>
    public Dictionary<string, long> MonthlyLimits { get; } = new(StringComparer.Ordinal);

    /// <summary>How many times a conditional write is retried after a concurrent change. Default: 3.</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>How long a hold lasts if it is not committed or released. Default: 15 minutes.</summary>
    public TimeSpan ReservationTimeToLive { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Validates the options.</summary>
    public bool Validate() =>
        !string.IsNullOrWhiteSpace(TableName) && MaxAttempts > 0 && ReservationTimeToLive > TimeSpan.Zero;
}
