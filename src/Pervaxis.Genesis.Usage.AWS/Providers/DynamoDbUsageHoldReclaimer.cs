// Copyright © Clarivex Technologies. All rights reserved.

using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;
using Pervaxis.Genesis.Usage.AWS.Options;

namespace Pervaxis.Genesis.Usage.AWS.Providers;

/// <summary>
/// Frees holds whose expiry time has passed, so a call that crashed before it committed or released cannot keep units
/// reserved forever. The host runs it on a timer.
/// </summary>
/// <remarks>
/// This is a platform operation across all tenants, so it does not use <see cref="Core.Abstractions.MultiTenancy.ITenantContext"/>.
/// It only ever releases a hold through the same conditional transaction as a normal release, so running it on several
/// instances at once cannot release a hold twice.
/// </remarks>
public sealed class DynamoDbUsageHoldReclaimer
{
    private const string TenantAttribute = "tenantId";
    private const string SortAttribute = "meterMonth";
    private const string ExpiresAtAttribute = "expiresAt";
    private const string MeterAttribute = "meter";
    private const string UnitsAttribute = "units";
    private const string CounterMonthAttribute = "counterMonth";

    private readonly IAmazonDynamoDB _dynamo;
    private readonly DynamoDbUsageOptions _options;
    private readonly TimeProvider _clock;
    private readonly UsageHoldStore _store;

    /// <summary>Initializes a new instance of the <see cref="DynamoDbUsageHoldReclaimer"/> class.</summary>
    public DynamoDbUsageHoldReclaimer(IAmazonDynamoDB dynamo, IOptions<DynamoDbUsageOptions> options, TimeProvider? clock = null)
    {
        _dynamo = dynamo ?? throw new ArgumentNullException(nameof(dynamo));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? TimeProvider.System;
        _store = new UsageHoldStore(_dynamo, _options, _clock);
    }

    /// <summary>Releases every hold that expired before now, and returns how many it freed.</summary>
    public async Task<int> ReclaimExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var reclaimed = 0;
        Dictionary<string, AttributeValue>? startKey = null;

        while (true)
        {
            var response = await _dynamo.ScanAsync(new ScanRequest
            {
                TableName = _options.TableName,
                FilterExpression = "begins_with(#sort, :hold) AND #expires < :now",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#sort"] = SortAttribute,
                    ["#expires"] = ExpiresAtAttribute,
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":hold"] = new AttributeValue { S = UsageHoldStore.HoldPrefix },
                    [":now"] = new AttributeValue { N = now.ToString(CultureInfo.InvariantCulture) },
                },
                ExclusiveStartKey = startKey,
            }, cancellationToken).ConfigureAwait(false);

            foreach (var item in response.Items)
            {
                if (await ReleaseIfStillHeldAsync(item, cancellationToken).ConfigureAwait(false))
                {
                    reclaimed++;
                }
            }

            if (response.LastEvaluatedKey is not { Count: > 0 } next)
            {
                break;
            }

            startKey = next;
        }

        return reclaimed;
    }

    private async Task<bool> ReleaseIfStillHeldAsync(Dictionary<string, AttributeValue> item, CancellationToken cancellationToken)
    {
        var tenantId = item[TenantAttribute].S;
        var reservationId = Guid.Parse(item[SortAttribute].S[UsageHoldStore.HoldPrefix.Length..]);
        var meter = item[MeterAttribute].S;
        var units = long.Parse(item[UnitsAttribute].N, CultureInfo.InvariantCulture);
        var counterMonth = item[CounterMonthAttribute].S;

        if (!_options.MonthlyLimits.TryGetValue(meter, out var limit))
        {
            // Without a limit the counter cannot be recomputed safely, so leave the hold for a configured instance.
            return false;
        }

        for (var attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            // Another worker may have released the hold already. If so, there is nothing to do.
            var stillHeld = await _store.GetHoldAsync(tenantId, reservationId, cancellationToken).ConfigureAwait(false);
            if (stillHeld is null)
            {
                return false;
            }

            var current = await _store.ReadCounterAsync(tenantId, counterMonth, cancellationToken).ConfigureAwait(false);
            var next = new MonthlyUsageRules(limit, current.Used, current.Reserved).Release(units);
            var change = new UsageHoldStore.HoldChange(null, reservationId);

            if (await _store.TryApplyAsync(tenantId, counterMonth, current, next, change, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }
}
