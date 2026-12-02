// Copyright © Clarivex Technologies. All rights reserved.

namespace Pervaxis.Genesis.Usage.Tests;

public sealed class MonthlyUsageRulesTests
{
    [Fact]
    public void Reserve_CountsAgainstTheLimitImmediately()
    {
        var rules = new MonthlyUsageRules(Limit: 10, Used: 0, Reserved: 0).Reserve(7);

        Assert.Equal(7, rules.Reserved);
        Assert.Equal(3, rules.Available);
    }

    [Fact]
    public void Reserve_RefusesAHoldThatWouldPassTheLimit()
    {
        var rules = new MonthlyUsageRules(Limit: 10, Used: 6, Reserved: 3);

        Assert.False(rules.CanReserve(2));
        Assert.Throws<InvalidOperationException>(() => rules.Reserve(2));
    }

    [Fact]
    public void Commit_MovesOnlyTheActualUnitsToUsed()
    {
        var rules = new MonthlyUsageRules(Limit: 10, Used: 0, Reserved: 0).Reserve(5).Commit(reservedUnits: 5, actualUnits: 2);

        Assert.Equal(2, rules.Used);
        Assert.Equal(0, rules.Reserved);
        Assert.Equal(8, rules.Available);
    }

    [Fact]
    public void Commit_RefusesMoreThanWasReserved()
    {
        var rules = new MonthlyUsageRules(Limit: 10, Used: 0, Reserved: 5);

        Assert.Throws<ArgumentOutOfRangeException>(() => rules.Commit(reservedUnits: 5, actualUnits: 6));
    }

    [Fact]
    public void Release_ReturnsTheWholeHoldToTheAvailablePool()
    {
        var rules = new MonthlyUsageRules(Limit: 10, Used: 4, Reserved: 0).Reserve(6).Release(6);

        Assert.Equal(0, rules.Reserved);
        Assert.Equal(6, rules.Available);
    }

    [Fact]
    public void Reserve_RefusesZeroOrNegativeUnits()
    {
        var rules = new MonthlyUsageRules(Limit: 10, Used: 0, Reserved: 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => rules.Reserve(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rules.Reserve(-1));
    }
}
