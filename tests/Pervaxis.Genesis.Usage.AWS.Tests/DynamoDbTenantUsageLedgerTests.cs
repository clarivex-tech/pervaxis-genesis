// Copyright © Clarivex Technologies. All rights reserved.

using Amazon;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using System.Globalization;
using Microsoft.Extensions.Options;
using Pervaxis.Core.Abstractions.MultiTenancy;
using Pervaxis.Core.Abstractions.Usage;
using Pervaxis.Genesis.Usage.AWS.Options;
using Pervaxis.Genesis.Usage.AWS.Providers;

namespace Pervaxis.Genesis.Usage.AWS.Tests;

/// <summary>
/// Runs against a real DynamoDB table. It is skipped unless <c>PERVAXIS_USAGE_TABLE</c> names a table with partition key
/// <c>tenantId</c> and sort key <c>meterMonth</c>, and AWS credentials are available.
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
        var meterMonth = $"{Meter}#{DateTimeOffset.UtcNow:yyyy-MM}";
        using var dynamo = new AmazonDynamoDBClient(RegionEndpoint.USEast1);
        await SeedCounterAsync(dynamo, tenantId, meterMonth, used: 8, reserved: 0);

        try
        {
            var settings = new DynamoDbUsageOptions { TableName = TableName! };
            settings.MonthlyLimits[Meter] = 10;
            var options = Microsoft.Extensions.Options.Options.Create(settings);
            var first = new DynamoDbTenantUsageLedger(dynamo, new FixedTenant(tenantId), options);
            var second = new DynamoDbTenantUsageLedger(dynamo, new FixedTenant(tenantId), options);

            var results = await Task.WhenAll(
                Attempt(first),
                Attempt(second));

            Assert.Equal(1, results.Count(result => result == Outcome.Succeeded));
            Assert.Equal(1, results.Count(result => result == Outcome.LimitExceeded));

            var counter = await ReadCounterAsync(dynamo, tenantId, meterMonth);
            Assert.Equal(8, counter.used);
            Assert.Equal(2, counter.reserved);
        }
        finally
        {
            await dynamo.DeleteItemAsync(TableName!, new Dictionary<string, AttributeValue>
            {
                ["tenantId"] = new AttributeValue { S = tenantId },
                ["meterMonth"] = new AttributeValue { S = meterMonth },
            });
        }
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

    private static async Task SeedCounterAsync(IAmazonDynamoDB dynamo, string tenantId, string meterMonth, long used, long reserved)
    {
        await dynamo.PutItemAsync(new PutItemRequest
        {
            TableName = TableName!,
            Item = new Dictionary<string, AttributeValue>
            {
                ["tenantId"] = new AttributeValue { S = tenantId },
                ["meterMonth"] = new AttributeValue { S = meterMonth },
                ["used"] = new AttributeValue { N = used.ToString(CultureInfo.InvariantCulture) },
                ["reserved"] = new AttributeValue { N = reserved.ToString(CultureInfo.InvariantCulture) },
            },
        });
    }

    private static async Task<(long used, long reserved)> ReadCounterAsync(IAmazonDynamoDB dynamo, string tenantId, string meterMonth)
    {
        var response = await dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = TableName!,
            ConsistentRead = true,
            Key = new Dictionary<string, AttributeValue>
            {
                ["tenantId"] = new AttributeValue { S = tenantId },
                ["meterMonth"] = new AttributeValue { S = meterMonth },
            },
        });
        return (long.Parse(response.Item["used"].N, CultureInfo.InvariantCulture), long.Parse(response.Item["reserved"].N, CultureInfo.InvariantCulture));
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
