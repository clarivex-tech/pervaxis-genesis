// Copyright © Clarivex Technologies. All rights reserved.

using Amazon.DynamoDBv2;
using Microsoft.Extensions.Options;
using Pervaxis.Core.Abstractions.MultiTenancy;
using Pervaxis.Core.Abstractions.Usage;
using Pervaxis.Genesis.Usage.AWS.Options;

namespace Pervaxis.Genesis.Usage.AWS.Providers;

/// <summary>
/// A DynamoDB-backed <see cref="ITenantUsageLedger"/>. Every change is a transaction: the counter and its hold record move
/// together, and the write only succeeds when both still hold the values that were read. A call that conflicts is retried.
/// </summary>
/// <remarks>
/// The tenant comes from <see cref="ITenantContext"/>, which is set from the verified token. It is never a parameter.
/// Holds that are never committed or released are freed by <see cref="DynamoDbUsageHoldReclaimer"/>.
/// </remarks>
public sealed class DynamoDbTenantUsageLedger : ITenantUsageLedger
{
    private readonly ITenantContext _tenant;
    private readonly DynamoDbUsageOptions _options;
    private readonly UsageHoldStore _store;

    /// <summary>Initializes a new instance of the <see cref="DynamoDbTenantUsageLedger"/> class.</summary>
    public DynamoDbTenantUsageLedger(
        IAmazonDynamoDB dynamo,
        ITenantContext tenant,
        IOptions<DynamoDbUsageOptions> options,
        TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(dynamo);
        _tenant = tenant ?? throw new ArgumentNullException(nameof(tenant));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _store = new UsageHoldStore(dynamo, _options, clock ?? TimeProvider.System);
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
        var reservationId = Guid.NewGuid();
        var expiresAt = DateTimeOffset.UtcNow + _options.ReservationTimeToLive;

        for (var attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            var meterMonth = $"{meter}#{DateTimeOffset.UtcNow:yyyy-MM}";
            var current = await _store.ReadCounterAsync(tenantId, meterMonth, cancellationToken).ConfigureAwait(false);
            var rules = new MonthlyUsageRules(limit, current.Used, current.Reserved);
            if (!rules.CanReserve(units))
            {
                throw new UsageLimitExceededException(meter);
            }

            var next = rules.Reserve(units);
            var hold = new UsageHoldStore.HoldChange(new UsageHoldStore.HoldCreate(reservationId, meter, units, expiresAt), null);
            if (await _store.TryApplyAsync(tenantId, meterMonth, current, next, hold, cancellationToken).ConfigureAwait(false))
            {
                return new UsageReservation(reservationId, meter, units, expiresAt);
            }
        }

        throw ConflictAfterRetries();
    }

    /// <inheritdoc />
    public async Task CommitAsync(UsageReservation reservation, long actualUnits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        await SettleAsync(reservation, actualUnits, commit: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ReleaseAsync(UsageReservation reservation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        await SettleAsync(reservation, actualUnits: 0, commit: false, cancellationToken).ConfigureAwait(false);
    }

    private async Task SettleAsync(UsageReservation reservation, long actualUnits, bool commit, CancellationToken cancellationToken)
    {
        var tenantId = CurrentTenantId();

        for (var attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            var hold = await _store.GetHoldAsync(tenantId, reservation.ReservationId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("This hold no longer exists. It was released or expired.");

            var current = await _store.ReadCounterAsync(tenantId, hold.MeterMonth, cancellationToken).ConfigureAwait(false);
            var rules = new MonthlyUsageRules(LimitFor(hold.Meter), current.Used, current.Reserved);
            var next = commit ? rules.Commit(hold.Units, actualUnits) : rules.Release(hold.Units);
            var change = new UsageHoldStore.HoldChange(null, hold.ReservationId);

            if (await _store.TryApplyAsync(tenantId, hold.MeterMonth, current, next, change, cancellationToken).ConfigureAwait(false))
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

    private static InvalidOperationException ConflictAfterRetries() =>
        new("Usage changed during this call. Try again.");
}
