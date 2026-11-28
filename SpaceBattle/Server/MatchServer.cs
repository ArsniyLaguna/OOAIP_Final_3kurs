using SpaceBattle.GameCore;
using SpaceBattle.Infrastructure;

namespace SpaceBattle.Server;

public sealed class MatchServer : IDisposable
{
    private readonly GameServices _services;

    private readonly ServerLoop _loop;
    private int _disposed;

    public MatchServer(TimeSpan? tickInterval = null, TimeProvider? clock = null)
    {
        var interval = tickInterval ?? TimeSpan.FromSeconds(1);
        if (interval < TimeSpan.FromMilliseconds(1) || interval.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(tickInterval));
        _services = new GameServices();
        _loop = new ServerLoop(_services.CreatePool, clock ?? TimeProvider.System, interval);
    }

    public Task<RunningMatch> StartAsync(Guid id, IReadOnlyList<string> first, IReadOnlyList<string> second,
        Rules? rules = null, IEnumerable<Cell>? obstacles = null, Func<int, Cell>? meteorAt = null,
        Action<Scope>? configure = null)
    {
        var firstTeam = first.ToArray();
        var secondTeam = second.ToArray();
        var walls = obstacles?.ToArray();
        return _loop.StartAsync(id, pool => pool.Start(id, firstTeam, secondTeam, rules, walls, meteorAt, configure));
    }

    public Task<OrderStatus> SubmitAsync(Guid id, string player, Order order, int? expectedTick = null)
        => _loop.SubmitAsync(id, player, order, expectedTick);

    public GamePool CreatePool()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return _services.CreatePool();
    }

    public void Dispose()
    {
        _loop.Dispose();
        if (Interlocked.Exchange(ref _disposed, 1) == 0) _services.Dispose();
    }
}
