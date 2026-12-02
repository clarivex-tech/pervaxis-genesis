// Copyright © Clarivex Technologies. All rights reserved.

using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Pervaxis.Core.Abstractions.Usage;
using Pervaxis.Genesis.Usage.AWS.Options;

namespace Pervaxis.Genesis.Usage.AWS.Providers;

/// <summary>
/// The DynamoDB records behind the usage ledger: one counter per tenant, meter and month, and one hold record per call.
/// Every change updates the counter and its hold in one transaction, so the two never disagree.
/// </summary>
internal sealed class UsageHoldStore
{
    internal const string TenantAttribute = "tenantId";
    internal const string SortAttribute = "meterMonth";
    internal const string HoldPrefix = "hold#";
    private const string UsedAttribute = "used";
    private const string ReservedAttribute = "reserved";
    private const string ExpiresAtAttribute = "expiresAt";
    private const string UnitsAttribute = "units";
    private const string MeterAttribute = "meter";
    private static readonly TimeSpan RecordRetention = TimeSpan.FromDays(62);

    private readonly IAmazonDynamoDB _dynamo;
    private readonly DynamoDbUsageOptions _options;
    private readonly TimeProvider _clock;

    internal UsageHoldStore(IAmazonDynamoDB dynamo, DynamoDbUsageOptions options, TimeProvider clock)
    {
        _dynamo = dynamo;
        _options = options;
        _clock = clock;
    }

    /// <summary>The hold's record, or null when it does not exist (already released, or never created).</summary>
    internal async Task<HoldRecord?> GetHoldAsync(string tenantId, Guid reservationId, CancellationToken cancellationToken)
    {
        var response = await _dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = _options.TableName,
            ConsistentRead = true,
            Key = Key(tenantId, HoldPrefix + reservationId.ToString("D")),
        }, cancellationToken).ConfigureAwait(false);

        if (response.Item is null || response.Item.Count == 0)
        {
            return null;
        }

        return new HoldRecord(
            TenantId: tenantId,
            ReservationId: reservationId,
            Meter: response.Item[MeterAttribute].S,
            MeterMonth: response.Item["counterMonth"].S,
            Units: Number(response.Item[UnitsAttribute]),
            ExpiresAt: DateTimeOffset.FromUnixTimeSeconds(Number(response.Item[ExpiresAtAttribute])));
    }

    /// <summary>The counter for a tenant, meter and month, read with a consistent read.</summary>
    internal async Task<Counter> ReadCounterAsync(string tenantId, string meterMonth, CancellationToken cancellationToken)
    {
        var response = await _dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = _options.TableName,
            ConsistentRead = true,
            Key = Key(tenantId, meterMonth),
        }, cancellationToken).ConfigureAwait(false);

        if (response.Item is null || response.Item.Count == 0)
        {
            return Counter.Empty;
        }

        return new Counter(Number(response.Item[UsedAttribute]), Number(response.Item[ReservedAttribute]), Exists: true);
    }

    /// <summary>
    /// Moves the counter to <paramref name="next"/> and writes or deletes the hold, in one transaction.
    /// Returns false when the counter or the hold changed first, so the caller can read again and retry.
    /// </summary>
    internal async Task<bool> TryApplyAsync(
        string tenantId,
        string meterMonth,
        Counter current,
        MonthlyUsageRules next,
        HoldChange hold,
        CancellationToken cancellationToken)
    {
        var counterUpdate = new Update
        {
            TableName = _options.TableName,
            Key = Key(tenantId, meterMonth),
            UpdateExpression = "SET #used = :used, #reserved = :reserved, #expires = :expires",
            ExpressionAttributeNames = new Dictionary<string, string>
            {
                ["#used"] = UsedAttribute,
                ["#reserved"] = ReservedAttribute,
                ["#expires"] = ExpiresAtAttribute,
            },
            ExpressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                [":used"] = Num(next.Used),
                [":reserved"] = Num(next.Reserved),
                [":expires"] = Num(_clock.GetUtcNow().Add(RecordRetention).ToUnixTimeSeconds()),
            },
        };

        if (current.Exists)
        {
            counterUpdate.ConditionExpression = "#used = :oldUsed AND #reserved = :oldReserved";
            counterUpdate.ExpressionAttributeValues[":oldUsed"] = Num(current.Used);
            counterUpdate.ExpressionAttributeValues[":oldReserved"] = Num(current.Reserved);
        }
        else
        {
            counterUpdate.ConditionExpression = "attribute_not_exists(#tenant)";
            counterUpdate.ExpressionAttributeNames["#tenant"] = TenantAttribute;
        }

        var holdWrite = hold.Create is { } created
            ? new TransactWriteItem
            {
                Put = new Put
                {
                    TableName = _options.TableName,
                    ConditionExpression = "attribute_not_exists(#tenant)",
                    ExpressionAttributeNames = new Dictionary<string, string> { ["#tenant"] = TenantAttribute },
                    Item = new Dictionary<string, AttributeValue>
                    {
                        [TenantAttribute] = new AttributeValue { S = tenantId },
                        [SortAttribute] = new AttributeValue { S = HoldPrefix + created.ReservationId.ToString("D") },
                        [MeterAttribute] = new AttributeValue { S = created.Meter },
                        [UnitsAttribute] = Num(created.Units),
                        [ExpiresAtAttribute] = Num(created.ExpiresAt.ToUnixTimeSeconds()),
                        ["counterMonth"] = new AttributeValue { S = meterMonth },
                    },
                },
            }
            : new TransactWriteItem
            {
                Delete = new Delete
                {
                    TableName = _options.TableName,
                    Key = Key(tenantId, HoldPrefix + hold.Remove!.Value.ToString("D")),
                    ConditionExpression = "attribute_exists(#tenant)",
                    ExpressionAttributeNames = new Dictionary<string, string> { ["#tenant"] = TenantAttribute },
                },
            };

        try
        {
            await _dynamo.TransactWriteItemsAsync(new TransactWriteItemsRequest
            {
                TransactItems = new List<TransactWriteItem>
                {
                    new() { Update = counterUpdate },
                    holdWrite,
                },
            }, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (TransactionCanceledException)
        {
            return false;
        }
    }

    private static Dictionary<string, AttributeValue> Key(string tenantId, string sort) => new()
    {
        [TenantAttribute] = new AttributeValue { S = tenantId },
        [SortAttribute] = new AttributeValue { S = sort },
    };

    private static AttributeValue Num(long value) =>
        new() { N = value.ToString(CultureInfo.InvariantCulture) };

    private static long Number(AttributeValue value) =>
        long.Parse(value.N, CultureInfo.InvariantCulture);

    internal readonly record struct Counter(long Used, long Reserved, bool Exists)
    {
        public static Counter Empty => new(0, 0, false);
    }

    /// <summary>A change to the hold records: create one, or remove one.</summary>
    internal readonly record struct HoldChange(HoldCreate? Create, Guid? Remove);

    internal sealed record HoldCreate(Guid ReservationId, string Meter, long Units, DateTimeOffset ExpiresAt);

    /// <summary>A stored hold, read back for commit, release or reclamation.</summary>
    internal sealed record HoldRecord(
        string TenantId,
        Guid ReservationId,
        string Meter,
        string MeterMonth,
        long Units,
        DateTimeOffset ExpiresAt);
}
