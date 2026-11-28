using System.Threading.Channels;
using SpaceBattle.GameCore;

namespace SpaceBattle.Server;

internal sealed class ServerLoop : IDisposable
{
    private readonly Channel<Action<GamePool>> _inbox = Channel.CreateUnbounded<Action<GamePool>>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly Dictionary<Guid, RunningMatch> _running = [];
    private readonly Thread _worker;
    private readonly ITimer _timer;
    private int _pulsePending;

    internal ServerLoop(Func<GamePool> createPool, TimeProvider clock, TimeSpan interval)
    {
        _worker = new Thread(() => Run(createPool())) { IsBackground = true, Name = "SpaceBattle.Server" };
        _timer = clock.CreateTimer(_ => ScheduleTick(), null, interval, interval);
        _worker.Start();
    }

    internal Task<RunningMatch> StartAsync(Guid id, Func<GamePool, Match> start) => Post(pool =>
    {
        var handle = new RunningMatch(start(pool));
        _running.Add(id, handle);
        return handle;
    });

    internal Task<OrderStatus> SubmitAsync(Guid id, string player, Order order, int? expectedTick) => Post(pool =>
    {
        if (!_running.ContainsKey(id)) return OrderStatus.InactiveMatch;
        var match = pool.Get(id);
        if (expectedTick.HasValue && expectedTick != match.Elapsed) return OrderStatus.WrongTick;
        return match.TrySubmit(player, order) ? OrderStatus.Accepted : OrderStatus.Duplicate;
    });

    private Task<T> Post<T>(Func<GamePool, T> operation)
    {
        var reply = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_inbox.Writer.TryWrite(pool =>
        {
            try { reply.SetResult(operation(pool)); }
            catch (Exception e) { reply.SetException(e); }
        })) reply.SetException(new ObjectDisposedException(nameof(MatchServer)));
        return reply.Task;
    }

    private void ScheduleTick()
    {
        // Один ожидающий сигнал ограничивает накопление тактов при перегрузке.
        if (Interlocked.Exchange(ref _pulsePending, 1) == 0) _inbox.Writer.TryWrite(Tick);
    }

    private void Tick(GamePool pool)
    {
        Interlocked.Exchange(ref _pulsePending, 0);
        foreach (var (id, handle) in _running.ToArray())
        {
            var match = pool.Get(id);
            try
            {
                var events = match.Tick();
                handle.Publish(new(match.Elapsed, match.Ships, events));
                if (match.Result == null) continue;
                handle.Finish(match.Result);
            }
            catch (Exception error) { handle.Fail(error); }
            _running.Remove(id);
            pool.RemoveFinished(id);
        }
    }

    private void Run(GamePool pool)
    {
        var reader = _inbox.Reader;
        while (reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
            while (reader.TryRead(out var message)) message(pool);
        foreach (var handle in _running.Values) handle.Cancel();
        _running.Clear();
    }

    public void Dispose()
    {
        if (Thread.CurrentThread == _worker)
            throw new InvalidOperationException("Остановите сервер из внешнего потока.");
        _timer.Dispose();
        _inbox.Writer.TryComplete();
        _worker.Join();
    }
}
