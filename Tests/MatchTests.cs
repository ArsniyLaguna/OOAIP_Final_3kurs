using SpaceBattle.GameCore;
using SpaceBattle.Infrastructure;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class MatchTests : IDisposable
{
    private readonly MatchServer _server = new();
    private static Rules Small => new() { Width = 9, Height = 5, TeamSize = 1, Duration = 4 };
    private Match Start(Rules? r = null, Cell[]? walls = null, Func<int, Cell>? meteor = null,
        Action<Scope>? configure = null) => _server.CreatePool().Start(Guid.NewGuid(), ["A"], ["B"],
            r ?? Small, walls, meteor, configure);
    public void Dispose() => _server.Dispose();

    [Fact]
    public void EnemyShotScoresRespawnsAndMatchContinuesUntilDeadline()
    {
        var m = Start(Small with { ShotDamage = 60 });
        var b = m.Ships[1];
        m.Submit("A", Order.Fire);
        m.Tick();
        Assert.Equal(40, m.Ships[1].Hull);
        m.Submit("B", Order.Forward);
        m.Submit("A", Order.Fire);
        Assert.Contains(m.Tick(), e => e.Kind == "возрождение" && e.At == b.Spawn);
        b = m.Ships[1];
        Assert.Equal((100, 50, 5, b.Spawn), (b.Hull, b.Fuel, b.Ammo, b.Position));
        Assert.Null(m.Result);
        m.Tick();
        m.Tick();
        Assert.Equal((1, 0, 0), (m.Result!.FirstScore, m.Result.SecondScore, m.Result.Winner));
        Assert.Equal(1, m.Result.Players.Single(p => p.Player == "A").Kills);
        Assert.Throws<InvalidOperationException>(() => m.Tick());
        Assert.Throws<InvalidOperationException>(() => m.Submit("A", Order.Fire));
    }

    [Fact]
    public void MeteorCancelsDeliveryBeforeItCanArriveAndCooldownSurvivesRespawn()
    {
        var m = Start(Small with { Duration = 8, DeliveryDelay = 2, DeliveryCooldown = 3,
            MeteorInterval = 2, MeteorRadius = 0 }, meteor: t => t == 2 ? new(1, 2) : new(0, 0));
        m.Submit("A", Order.Supply);
        m.Tick();
        m.Submit("A", Order.Supply);
        m.Tick();
        var events = m.Tick();
        Assert.DoesNotContain(events, e => e.Kind == "доставка");
        Assert.Equal(1, m.Ships[0].Deaths);
        m.Submit("A", Order.Supply);
        m.Tick();
        Assert.Null(m.Ships[0].DeliveryAt);
        m.Tick();
        m.Submit("A", Order.Supply);
        m.Tick();
        m.Tick();
        Assert.Contains(m.Tick(), e => e.Kind == "доставка");
        Assert.Equal(75, m.Ships[0].Fuel);
        Assert.Equal((0, 1, 1), (m.Result!.FirstScore, m.Result.SecondScore, m.Result.Winner));
        Assert.All(m.Result.Players, p => Assert.Equal(0, p.Kills));
    }

    [Fact]
    public void FuelWallsAndRotation()
    {
        var m = Start(Small with { Fuel = 4, Duration = 8 });
        m.Submit("A", Order.Forward);
        m.Tick();
        m.Submit("A", Order.Forward);
        m.Tick();
        Assert.Equal(new Cell(2,2), m.Ships[0].Position);
        m.Submit("A", Order.TurnRight);
        m.Tick();
        Assert.Equal((Heading.South, 0), (m.Ships[0].Heading, m.Ships[0].Fuel));
        var wall = Start(walls: [new(2,2)]);
        wall.Submit("A", Order.Forward);
        wall.Tick();
        Assert.Equal(1, wall.Ships[0].Deaths);
        Assert.Equal(0, wall.Ships[1].Kills);
    }

    [Fact]
    public void CrossingPathsCollideAndEachDeathCountsOnce()
    {
        var m = Start(Small with { Width = 5, Duration = 1 });
        m.Submit("A", Order.Forward);
        m.Submit("B", Order.Forward);
        m.Tick();
        Assert.Null(m.Result!.Winner);
        Assert.Equal((1,1), (m.Result.FirstScore,m.Result.SecondScore));
        Assert.All(m.Result.Players, p => Assert.Equal((1,1), (p.Deaths,p.Kills)));
    }

    [Fact]
    public void ExpiryObstaclesAndFiringInterval()
    {
        var m = Start(Small with { ShotSpeed = 1, ShotLifetime = 1, FireInterval = 2, Ammo = 4 });
        for (int i = 0; i < 4; i++) { m.Submit("A", Order.Fire); m.Tick(); }
        Assert.Equal(0, m.Ships[0].Ammo);
        Assert.Equal(0, m.Ships[1].Deaths);
        var blocked = Start(walls: [new(3,2)]);
        blocked.Submit("A", Order.Fire);
        blocked.Tick();
        Assert.Equal(100, blocked.Ships[1].Hull);
    }

    [Fact]
    public async Task ParallelGamesResolveTheirOwnFactoriesAndWorlds()
    {
        using var barrier = new Barrier(2);
        void Play(bool replace)
        {
            var match = Start(configure: scope =>
            {
                if (replace) scope.Register<Func<Ship, ICommand>>("Command.Fire",
                    () => _ => new ActionCommand(() => { }));
            });
            match.Submit("A", Order.Fire);
            Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(5)));
            match.Tick();
            Assert.Equal(replace ? 0 : 1, match.Ships[1].Deaths);
        }
        var first = Task.Factory.StartNew(() => Play(true), TaskCreationOptions.LongRunning);
        var second = Task.Factory.StartNew(() => Play(false), TaskCreationOptions.LongRunning);
        await Task.WhenAll(first, second);
    }

    [Fact]
    public void NestedScopeRestoresEvenAfterFailure()
    {
        var root = new Scope();
        root.Register("key", () => 1);
        using var ioc = new IoC(root);
        var child = new Scope(root);
        child.Register("key", () => 2);
        var inner = new Scope(child);
        new InSeparateScopeCommand(ioc, child, new ActionCommand(() =>
        {
            Assert.Throws<FormatException>(() => new InSeparateScopeCommand(ioc, inner, new ActionCommand(() =>
            {
                Assert.Same(inner, ioc.Current);
                Assert.Equal(2, ioc.Resolve<int>("key"));
                throw new FormatException();
            })).Execute());
            Assert.Same(child, ioc.Current);
        })).Execute();
        Assert.Equal(1, ioc.Resolve<int>("key"));
        Assert.Throws<KeyNotFoundException>(() => ioc.Resolve<int>("absent"));
        Assert.Throws<InvalidOperationException>(() => root.Register("later", () => 2));
    }

    [Fact]
    public void PoolRosterValidationAndFailedTick()
    {
        var pool = _server.CreatePool();
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => pool.Start(id, ["A"], ["A"], Small));
        Assert.Throws<ArgumentException>(() => pool.Start(id, [], ["B"], Small));
        Assert.Throws<ArgumentException>(() => pool.Start(id, ["A"], ["B"], Small, [new(1,2)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Start(Small with { Duration = 0 }));
        var m = pool.Start(id, ["A"], ["B"], Small, configure: scope =>
            scope.Register<Func<Ship,ICommand>>("Command.Move", () => _ => new ActionCommand(() => throw new FormatException())));
        Assert.Same(m,pool.Get(id));
        Assert.False(pool.RemoveFinished(id));
        Assert.Throws<ArgumentException>(() => pool.Start(id, ["C"], ["D"], Small));
        Assert.Throws<KeyNotFoundException>(() => m.Submit("C", Order.Fire));
        Assert.Throws<ArgumentOutOfRangeException>(() => m.Submit("A", (Order)88));
        m.Submit("A", Order.Forward);
        Assert.Throws<InvalidOperationException>(() => m.Submit("A", Order.Fire));
        Assert.Throws<FormatException>(() => m.Tick());
        Assert.Throws<InvalidOperationException>(() => m.Tick());
        Assert.True(pool.RemoveFinished(id));
        Assert.False(pool.RemoveFinished(id));
    }

    [Fact]
    public void PoolRejectsForeignThreadAndCanReclaimFinishedGame()
    {
        var pool = _server.CreatePool();
        var id = Guid.NewGuid();
        var m = pool.Start(id, ["A"], ["B"], Small with { Duration = 1 });
        Exception? matchError = null, poolError = null;
        var thread = new Thread(() =>
        {
            matchError = Record.Exception(() => m.Tick());
            poolError = Record.Exception(() => pool.Get(id));
        });
        thread.Start();
        thread.Join();
        Assert.IsType<InvalidOperationException>(matchError);
        Assert.IsType<InvalidOperationException>(poolError);
        m.Tick();
        Assert.Equal(1, m.Elapsed);
        Assert.True(pool.RemoveFinished(id));
        Assert.Throws<ArgumentException>(() => pool.Start(Guid.Empty, [], []));
        Assert.Throws<ArgumentException>(() => pool.Start(id, [" "], ["B"], Small));
        Assert.Throws<ArgumentException>(() => pool.Start(id, ["A"], [], Small));
        var defaults = pool.Start(id, ["a","b","c","d","e"], ["f","g","h","i","j"]);
        Assert.Equal(10, defaults.Ships.Count);
    }

    [Fact]
    public void BoundariesAndFriendlyFire()
    {
        var p = new Cell(3,3);
        Assert.Equal(new Cell(3,4), p.Step(Heading.South));
        Assert.Equal(new Cell(3,2), p.Step(Heading.North));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.Step((Heading)8));
        foreach (var outside in new Cell[] {new(-1,1),new(9,2),new(2,-1),new(2,5)})
            Assert.Throws<ArgumentException>(() => Start(walls: [outside]));

        var m = _server.CreatePool().Start(Guid.NewGuid(), ["A","Ally"], ["B","Other"],
            Small with { TeamSize = 2, Height = 8, Duration = 15 });
        void Act(Order order) { m.Submit("A", order); m.Tick(); }
        Act(Order.TurnRight);
        Act(Order.Fire);
        Assert.Equal(100, m.Ships[1].Hull);
        for (int i = 0; i < 4; i++) Act(Order.Forward);
        Assert.Equal(new Cell(1,5), m.Ships[0].Position);
        Act(Order.TurnRight);
        Act(Order.Forward);
        Act(Order.Forward);
        Assert.Equal(new Cell(0,5), m.Ships[0].Position);
        Act(Order.Fire);
        Assert.All(m.Ships, s => Assert.Equal(0, s.Deaths));
    }

    [Fact]
    public void AGameCanReplaceItsMovementDirectionAndKeepCollisionRules()
    {
        var m = Start(configure: scope => scope.Register<Func<ShipState, Heading>>(
            "Movement.Direction", () => _ => Heading.North));
        m.Submit("A", Order.Forward);
        m.Tick();
        Assert.Equal(new Cell(1,1), m.Ships[0].Position);
        Assert.Equal(48, m.Ships[0].Fuel);
        Assert.Equal(Heading.East, m.Ships[0].Heading);
    }
}
