// Copyright © Clarivex Technologies. All rights reserved.

using System.Globalization;
using Amazon;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;
using Pervaxis.Core.Abstractions.MultiTenancy;
using Pervaxis.Core.Abstractions.Usage;
using Pervaxis.Genesis.Usage.AWS.Options;
using Pervaxis.Genesis.Usage.AWS.Providers;

namespace Pervaxis.Genesis.Usage.AWS.Tests;

/// <summary>
/// Runs against a real DynamoDB table. Each test is skipped unless <c>PERVAXIS_USAGE_TABLE</c> names a table with partition
/// key <c>tenantId</c> and sort key <c>meterMonth</c>, and AWS credentials are available.
/// </summary>
public sealed class DynamoDbTenantUsageLedgerTests
{
    private const string Meter = "ai.chat.tokens";

    private static string? TableName => Environment.GetEnvironmentVariable("PERVAXIS_USAGE_TABLE");

    [Fact]
    public async Task ConcurrentHoldsOnTheLastUnits_OnlyOneSucceeds()
    {
        if (string.IsNullOrWhiteSpace(TableName))
        {
            return;
        }

        var tenantId = Guid.NewGuid().ToString("D");
        using var dynamo = new AmazonDynamoDBClient(RegionEndpoint.USEast1);
        try
        {
            await SeedCounterAsync(dynamo, tenantId, used: 8, reserved: 0);
            var options = OptionsFor(TimeSpan.FromMinutes(15));

            var results = await Task.WhenAll(
                Attempt(new DynamoDbTenantUsageLedger(dynamo, new FixedTenant(tenantId), options)),
                Attempt(new DynamoDbTenantUsageLedger(dynamo, new FixedTenant(tenantId), options)));

            Assert.Equal(1, results.Count(result => result == Outcome.Succeeded));
            Assert.Equal(1, results.Count(result => result == Outcome.LimitExceeded));

            var counter = await ReadCounterAsync(dynamo, tenantId);
            Assert.Equal(8, counter.used);
            Assert.Equal(2, counter.reserved);
        }
        finally
        {
            await DeleteTenantItemsAsync(dynamo, tenantId);
        }
    }

    [Fact]
    public async Task ExpiredHold_IsReleasedByTheReclaimer()
    {
        if (string.IsNullOrWhiteSpace(TableName))
        {
            return;
        }

        var tenantId = Guid.NewGuid().ToString("D");
        using var dynamo = new AmazonDynamoDBClient(RegionEndpoint.USEast1);
        try
        {
            // A one-second hold, so it expires while the test waits.
            var ledger = new DynamoDbTenantUsageLedger(dynamo, new FixedTenant(tenantId), OptionsFor(TimeSpan.FromSeconds(1)));
            await ledger.ReserveAsync(Meter, units: 2);

            await Task.Delay(TimeSpan.FromSeconds(2));
            var reclaimer = new DynamoDbUsageHoldReclaimer(dynamo, OptionsFor(TimeSpan.FromSeconds(1)));
            var reclaimed = await reclaimer.ReclaimExpiredAsync();

            Assert.True(reclaimed >= 1);
            var counter = await ReadCounterAsync(dynamo, tenantId);
            Assert.Equal(0, counter.reserved);
        }
        finally
        {
            await DeleteTenantItemsAsync(dynamo, tenantId);
        }
    }

    private static IOptions<DynamoDbUsageOptions> OptionsFor(TimeSpan holdLifetime)
    {
        var settings = new DynamoDbUsageOptions
        {
            TableName = TableName!,
            ReservationTimeToLive = holdLifetime,
        };
        settings.MonthlyLimits[Meter] = 10;
        return Microsoft.Extensions.Options.Options.Create(settings);
    }

    private static async Task<Outcome> Attempt(ITenantUsageLedger ledger)
    {
        try
        {
            await ledger.ReserveAsync(Meter, units: 2);
            return Outcome.Succeeded;
        }
        catch (UsageLimitExceededException)
        {
            return Outcome.LimitExceeded;
        }
    }

    private static async Task SeedCounterAsync(IAmazonDynamoDB dynamo, string tenantId, long used, long reserved)
    {
        await dynamo.PutItemAsync(new PutItemRequest
        {
            TableName = TableName!,
            Item = new Dictionary<string, AttributeValue>
            {
                ["tenantId"] = new AttributeValue { S = tenantId },
                ["meterMonth"] = new AttributeValue { S = $"{Meter}#{DateTimeOffset.UtcNow:yyyy-MM}" },
                ["used"] = new AttributeValue { N = used.ToString(CultureInfo.InvariantCulture) },
                ["reserved"] = new AttributeValue { N = reserved.ToString(CultureInfo.InvariantCulture) },
            },
        });
    }

    private static async Task<(long used, long reserved)> ReadCounterAsync(IAmazonDynamoDB dynamo, string tenantId)
    {
        var response = await dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = TableName!,
            ConsistentRead = true,
            Key = new Dictionary<string, AttributeValue>
            {
                ["tenantId"] = new AttributeValue { S = tenantId },
                ["meterMonth"] = new AttributeValue { S = $"{Meter}#{DateTimeOffset.UtcNow:yyyy-MM}" },
            },
        });
        return (
            long.Parse(response.Item["used"].N, CultureInfo.InvariantCulture),
            long.Parse(response.Item["reserved"].N, CultureInfo.InvariantCulture));
    }

    /// <summary>Removes every item the test wrote for this tenant, including hold records.</summary>
    private static async Task DeleteTenantItemsAsync(IAmazonDynamoDB dynamo, string tenantId)
    {
        var query = await dynamo.QueryAsync(new QueryRequest
        {
            TableName = TableName!,
            KeyConditionExpression = "tenantId = :tenant",
            ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":tenant"] = new AttributeValue { S = tenantId } },
        });

        foreach (var item in query.Items)
        {
            await dynamo.DeleteItemAsync(TableName!, new Dictionary<string, AttributeValue>
            {
                ["tenantId"] = item["tenantId"],
                ["meterMonth"] = item["meterMonth"],
            });
        }
    }

    private enum Outcome
    {
        Succeeded,
        LimitExceeded,
    }

    private sealed class FixedTenant(string tenantId) : ITenantContext
    {
        public TenantId TenantId { get; } = new(tenantId);

        public string TenantName => "Test tenant";

        public TenantStatus Status => TenantStatus.Active;

        public bool IsResolved => true;
    }
}
