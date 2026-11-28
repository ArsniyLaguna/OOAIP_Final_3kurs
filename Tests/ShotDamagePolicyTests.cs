using SpaceBattle.GameCore;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public class ShotDamagePolicyTests
{
    private sealed class FixedDamage(int amount) : IShotDamagePolicy
    {
        public int Calls { get; private set; }
        public int Calculate(ShipState attacker, ShipState target, int baseDamage)
        {
            Calls++;
            Assert.NotEqual(attacker.Team, target.Team);
            Assert.Equal(100, baseDamage);
            return amount;
        }
    }

    [Fact]
    public void MatchUsesItsOwnPolicyAndOtherMatchUsesDefault()
    {
        using var server = new MatchServer();
        var pool = server.CreatePool();
        var rules = new Rules { TeamSize = 1, Width = 9, Height = 5, Duration = 2 };
        var policy = new FixedDamage(25);
        var custom = pool.Start(Guid.NewGuid(), ["A"], ["B"], rules,
            configure: scope => scope.Register<IShotDamagePolicy>("Combat.ShotDamage", () => policy));
        var normal = pool.Start(Guid.NewGuid(), ["A"], ["B"], rules);
        custom.Submit("A", Order.Fire);
        normal.Submit("A", Order.Fire);
        custom.Tick();
        normal.Tick();
        Assert.Equal(75, custom.Ships[1].Hull);
        Assert.Equal(0, custom.Ships[1].Deaths);
        Assert.Equal(1, policy.Calls);
        Assert.Equal(1, normal.Ships[1].Deaths);
    }

    [Fact]
    public void InvalidPolicyDamageFailsTheMatchWithoutHealingTarget()
    {
        using var server = new MatchServer();
        var game = server.CreatePool().Start(Guid.NewGuid(), ["A"], ["B"],
            new Rules { TeamSize = 1, Width = 9, Height = 5 },
            configure: scope => scope.Register<IShotDamagePolicy>("Combat.ShotDamage", () => new FixedDamage(-1)));
        game.Submit("A", Order.Fire);
        Assert.Throws<InvalidOperationException>(() => game.Tick());
        Assert.True(game.Faulted);
        Assert.Equal(100, game.Ships[1].Hull);
    }
}
