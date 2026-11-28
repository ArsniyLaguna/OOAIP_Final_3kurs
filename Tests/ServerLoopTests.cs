using SpaceBattle.GameCore;
using SpaceBattle.Infrastructure;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public sealed class ServerLoopTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static Rules Duel(int seconds) => new() { TeamSize = 1, Duration = seconds, Width = 9, Height = 5 };

    // Только источник сигналов заменён. Очередь и поток сервера настоящие.
    private sealed class ManualClock : TimeProvider
    {
        private Action _pulse = null!;
        public void Pulse() => _pulse();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _pulse = () => callback(state);
            return new ManualTimer();
        }

        private sealed class ManualTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task OrdersAndTickBoundariesFollowMailboxOrder()
    {
        var clock = new ManualClock();
        using var server = new MatchServer(clock: clock);
        var id = Guid.NewGuid();
        var m = await server.StartAsync(id, ["A"], ["B"], Duel(2));
        var b = server.SubmitAsync(id, "B", Order.Fire);
        var a = server.SubmitAsync(id, "A", Order.Fire);
        var duplicate = server.SubmitAsync(id, "B", Order.TurnRight);
        clock.Pulse();
        var stale = server.SubmitAsync(id, "B", Order.Fire, 0);
        var next = server.SubmitAsync(id, "B", Order.TurnRight, 1);
        Assert.Equal(OrderStatus.Accepted, await b);
        Assert.Equal(OrderStatus.Accepted, await a);
        Assert.Equal(OrderStatus.Duplicate, await duplicate);
        Assert.Equal(OrderStatus.WrongTick, await stale);
        Assert.Equal(OrderStatus.Accepted, await next);
        var frame = await m.Frames.ReadAsync().AsTask().WaitAsync(Timeout);
        Assert.Equal(new[] { "B", "A" }, frame.Events.Where(e => e.Kind == "выстрел").Select(e => e.Player));
        Assert.Equal(1, frame.Elapsed);
        Assert.All(frame.Ships, s => Assert.Equal(1, s.Deaths));
        clock.Pulse();
        Assert.Null((await m.Completion.WaitAsync(Timeout)).Winner);
        var last = await m.Frames.ReadAsync();
        Assert.Equal(Heading.North, last.Ships.Single(s => s.Player == "B").Heading);
        Assert.False(await m.Frames.WaitToReadAsync());
        Assert.Equal(OrderStatus.InactiveMatch, await server.SubmitAsync(id, "A", Order.Fire));
    }

    [Fact]
    public async Task InputAndTickErrorsStayWithTheirMatch()
    {
        var clock = new ManualClock();
        using var server = new MatchServer(clock: clock);
        var bad = await server.StartAsync(Guid.NewGuid(), ["A"], ["B"], Duel(2), configure: scope =>
            scope.Register<Func<Ship,ICommand>>("Command.Fire", () => _ => new ActionCommand(() => throw new FormatException("boom"))));
        var good = await server.StartAsync(Guid.NewGuid(), ["A"], ["B"], Duel(2));
        await Assert.ThrowsAsync<ArgumentException>(() => server.StartAsync(good.Id, ["C"], ["D"], Duel(2)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => server.SubmitAsync(good.Id, "unknown", Order.Fire));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => server.SubmitAsync(good.Id, "A", (Order)42));
        Assert.Equal(OrderStatus.Accepted, await server.SubmitAsync(bad.Id, "A", Order.Fire));
        clock.Pulse();
        await Assert.ThrowsAsync<FormatException>(() => bad.Completion.WaitAsync(Timeout));
        await Assert.ThrowsAsync<FormatException>(() => bad.Frames.Completion.WaitAsync(Timeout));
        var frame = await good.Frames.ReadAsync();
        Assert.Empty(frame.Events);
        Assert.All(frame.Ships, ship => Assert.Equal(0, ship.Deaths));
        Assert.Equal(OrderStatus.InactiveMatch, await server.SubmitAsync(bad.Id, "A", Order.Fire));
        clock.Pulse();
        Assert.Equal(good.Id, (await good.Completion.WaitAsync(Timeout)).Id);
    }

    [Fact]
    public async Task ConcurrentProducersGetExactlyOneAcceptancePerPlayer()
    {
        var clock = new ManualClock();
        using var server = new MatchServer(clock: clock);
        var m = await server.StartAsync(Guid.NewGuid(), ["A"], ["B"], Duel(1));
        var requests = Enumerable.Range(0,64).Select(_ => Task.Run(() => server.SubmitAsync(m.Id, "A", Order.Fire)));
        var answers = await Task.WhenAll(requests).WaitAsync(Timeout);
        Assert.Single(answers, a => a == OrderStatus.Accepted);
        Assert.Equal(63, answers.Count(a => a == OrderStatus.Duplicate));
        clock.Pulse();
        Assert.Equal(1, (await m.Completion.WaitAsync(Timeout)).FirstScore);
    }

    [Fact]
    public async Task OverduePulsesCoalesceAndShutdownDrainsAcceptedMessages()
    {
        var clock = new ManualClock();
        using var server = new MatchServer(clock: clock);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        string[] names = ["A"];
        var start = server.StartAsync(Guid.NewGuid(), names, ["B"], Duel(3), configure: _ =>
        {
            entered.Set();
            if (!release.Wait(Timeout)) throw new TimeoutException();
        });
        Assert.True(entered.Wait(Timeout));
        var walls = new[] { new Cell(2,2) };
        var nextGame = server.StartAsync(Guid.NewGuid(), names, ["B"], Duel(1), walls);
        names[0] = "changed";
        walls[0] = new Cell(1,2); // Место появления сделало бы создание матча недопустимым.
        for (int i = 0; i < 10; i++) clock.Pulse();
        release.Set();
        var match = await start.WaitAsync(Timeout);
        var copied = await nextGame.WaitAsync(Timeout);
        Assert.Equal("A", copied.Initial.Ships[0].Player);
        await copied.Completion.WaitAsync(Timeout);
        var input = server.SubmitAsync(match.Id, "A", Order.Fire, expectedTick: 1);
        server.Dispose();
        Assert.Throws<ObjectDisposedException>(() => server.CreatePool());
        Assert.Equal(OrderStatus.Accepted, await input);
        Assert.Equal(1, (await match.Frames.ReadAsync()).Elapsed);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => match.Completion);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => match.Frames.Completion);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.SubmitAsync(match.Id, "A", Order.Fire));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.StartAsync(Guid.NewGuid(), ["A"], ["B"], Duel(1)));
    }

    [Fact]
    public async Task ProductionTimerFinishesAnIdleMatch()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MatchServer(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MatchServer(TimeSpan.MaxValue));
        using var server = new MatchServer(TimeSpan.FromMilliseconds(10));
        var game = await server.StartAsync(Guid.NewGuid(), ["A"], ["B"], Duel(2));
        Assert.Null((await game.Completion.WaitAsync(Timeout)).Winner);
        Assert.Equal(2, (await Drain(game)).Length);
    }

    [Fact]
    public async Task WorkerCannotJoinItselfAndLaterRequestsStillRun()
    {
        var clock = new ManualClock();
        using var server = new MatchServer(clock: clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync(Guid.NewGuid(),
            ["A"], ["B"], Duel(1), configure: _ => server.Dispose()).WaitAsync(Timeout));
        var game = await server.StartAsync(Guid.NewGuid(), ["A"], ["B"], Duel(1));
        clock.Pulse();
        Assert.Equal(game.Id, (await game.Completion.WaitAsync(Timeout)).Id);
    }

    private static async Task<MatchFrame[]> Drain(RunningMatch game)
    {
        var frames = new List<MatchFrame>();
        await foreach (var frame in game.Frames.ReadAllAsync()) frames.Add(frame);
        return frames.ToArray();
    }
}
