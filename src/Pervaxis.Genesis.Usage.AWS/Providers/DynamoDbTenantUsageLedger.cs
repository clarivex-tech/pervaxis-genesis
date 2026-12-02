// Copyright © Clarivex Technologies. All rights reserved.

using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;
using Pervaxis.Core.Abstractions.MultiTenancy;
using Pervaxis.Core.Abstractions.Usage;
using Pervaxis.Genesis.Usage.AWS.Options;

namespace Pervaxis.Genesis.Usage.AWS.Providers;

/// <summary>
/// A DynamoDB-backed <see cref="ITenantUsageLedger"/>. Each change is a conditional write: it only succeeds when the
/// counter still holds the values that were read, so two concurrent holds cannot both use the last units.
/// </summary>
/// <remarks>
/// The tenant comes from <see cref="ITenantContext"/>, which is set from the verified token. It is never a parameter.
/// </remarks>
public sealed class DynamoDbTenantUsageLedger : ITenantUsageLedger
{
    private const string TenantAttribute = "tenantId";
    private const string MeterMonthAttribute = "meterMonth";
    private const string ExpiresAtAttribute = "expiresAt";
    private static readonly TimeSpan RecordRetention = TimeSpan.FromDays(62);

    private readonly IAmazonDynamoDB _dynamo;
    private readonly ITenantContext _tenant;
    private readonly DynamoDbUsageOptions _options;
    private readonly TimeProvider _clock;

    /// <summary>Initializes a new instance of the <see cref="DynamoDbTenantUsageLedger"/> class.</summary>
    public DynamoDbTenantUsageLedger(
        IAmazonDynamoDB dynamo,
        ITenantContext tenant,
        IOptions<DynamoDbUsageOptions> options,
        TimeProvider? clock = null)
    {
        _dynamo = dynamo ?? throw new ArgumentNullException(nameof(dynamo));
        _tenant = tenant ?? throw new ArgumentNullException(nameof(tenant));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<UsageReservation> ReserveAsync(string meter, long units, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(meter);
        if (units <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(units), "A hold must be at least one unit.");
        }

        var tenantId = CurrentTenantId();
        var limit = LimitFor(meter);
        var meterMonth = MeterMonthKey(meter);

        for (var attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            var current = await ReadAsync(tenantId, meterMonth, cancellationToken).ConfigureAwait(false);
            var rules = new MonthlyUsageRules(limit, current.Used, current.Reserved);
            if (!rules.CanReserve(units))
            {
                throw new UsageLimitExceededException(meter);
            }

            var next = rules.Reserve(units);
            if (await TryWriteAsync(tenantId, meterMonth, current, next, cancellationToken).ConfigureAwait(false))
            {
                return new UsageReservation(Guid.NewGuid(), meter, units, _clock.GetUtcNow() + _options.ReservationTimeToLive);
            }
        }

        throw ConflictAfterRetries();
    }

    /// <inheritdoc />
    public async Task CommitAsync(UsageReservation reservation, long actualUnits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        var tenantId = CurrentTenantId();
        var meterMonth = MeterMonthKey(reservation.Meter);

        for (var attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            var current = await ReadAsync(tenantId, meterMonth, cancellationToken).ConfigureAwait(false);
            var rules = new MonthlyUsageRules(LimitFor(reservation.Meter), current.Used, current.Reserved);
            var next = rules.Commit(reservation.ReservedUnits, actualUnits);
            if (await TryWriteAsync(tenantId, meterMonth, current, next, cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }

        throw ConflictAfterRetries();
    }

    /// <inheritdoc />
    public async Task ReleaseAsync(UsageReservation reservation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        var tenantId = CurrentTenantId();
        var meterMonth = MeterMonthKey(reservation.Meter);

        for (var attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            var current = await ReadAsync(tenantId, meterMonth, cancellationToken).ConfigureAwait(false);
            var rules = new MonthlyUsageRules(LimitFor(reservation.Meter), current.Used, current.Reserved);
            var next = rules.Release(reservation.ReservedUnits);
            if (await TryWriteAsync(tenantId, meterMonth, current, next, cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }

        throw ConflictAfterRetries();
    }

    private string CurrentTenantId()
    {
        if (!_tenant.IsResolved)
        {
            throw new InvalidOperationException("Usage can only be recorded for a resolved tenant.");
        }

        return _tenant.TenantId.Value;
    }

    private long LimitFor(string meter) =>
        _options.MonthlyLimits.TryGetValue(meter, out var limit)
            ? limit
            : throw new InvalidOperationException($"No monthly limit is configured for meter '{meter}'.");

    private string MeterMonthKey(string meter) => $"{meter}#{_clock.GetUtcNow():yyyy-MM}";

    private async Task<Counter> ReadAsync(string tenantId, string meterMonth, CancellationToken cancellationToken)
    {
        var response = await _dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = _options.TableName,
            ConsistentRead = true,
            Key = new Dictionary<string, AttributeValue>
            {
                [TenantAttribute] = new AttributeValue { S = tenantId },
                [MeterMonthAttribute] = new AttributeValue { S = meterMonth },
            },
        }, cancellationToken).ConfigureAwait(false);

        if (response.Item is null || response.Item.Count == 0)
        {
            return Counter.Empty;
        }

        return new Counter(
            Used: long.Parse(response.Item["used"].N, System.Globalization.CultureInfo.InvariantCulture),
            Reserved: long.Parse(response.Item["reserved"].N, System.Globalization.CultureInfo.InvariantCulture),
            Exists: true);
    }

    /// <summary>
    /// Writes <paramref name="next"/> only if the stored counter still equals <paramref name="current"/>.
    /// Returns false when another call changed it first.
    /// </summary>
    private async Task<bool> TryWriteAsync(
        string tenantId,
        string meterMonth,
        Counter current,
        MonthlyUsageRules next,
        CancellationToken cancellationToken)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            [TenantAttribute] = new AttributeValue { S = tenantId },
            [MeterMonthAttribute] = new AttributeValue { S = meterMonth },
            ["used"] = new AttributeValue { N = next.Used.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            ["reserved"] = new AttributeValue { N = next.Reserved.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            [ExpiresAtAttribute] = new AttributeValue
            {
                N = _clock.GetUtcNow().Add(RecordRetention).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
            },
        };

        var request = new PutItemRequest { TableName = _options.TableName, Item = item };
        if (current.Exists)
        {
            request.ConditionExpression = "#used = :used AND #reserved = :reserved";
            request.ExpressionAttributeNames = new Dictionary<string, string> { ["#used"] = "used", ["#reserved"] = "reserved" };
            request.ExpressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                [":used"] = new AttributeValue { N = current.Used.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                [":reserved"] = new AttributeValue { N = current.Reserved.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            };
        }
        else
        {
            request.ConditionExpression = "attribute_not_exists(#tenant)";
            request.ExpressionAttributeNames = new Dictionary<string, string> { ["#tenant"] = TenantAttribute };
        }

        try
        {
            await _dynamo.PutItemAsync(request, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (ConditionalCheckFailedException)
        {
            return false;
        }
    }

    private static InvalidOperationException ConflictAfterRetries() =>
        new("Usage changed during this call. Try again.");

    private readonly record struct Counter(long Used, long Reserved, bool Exists)
    {
        public static Counter Empty => new(0, 0, false);
    }
}
