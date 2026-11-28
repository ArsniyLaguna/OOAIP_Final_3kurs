using SpaceBattle.Infrastructure;

namespace SpaceBattle.GameCore;

public sealed class Match
{
    private readonly Thread _owner = Thread.CurrentThread;
    private readonly IoC _ioc;
    private readonly Scope _scope;
    private readonly Arena _arena;
    private readonly Rules _rules;
    private readonly Func<int, Cell> _meteorAt;
    private readonly Dictionary<string, Ship> _players;
    private readonly Queue<(Ship Ship, Order Order)> _orders = new();
    private readonly HashSet<string> _orderedPlayers = [];
    private int _elapsed;
    private MatchResult? _result;
    private bool _inTick;
    public Guid Id { get; }
    public MatchResult? Result { get { CheckOwner(); return _result; } }
    public int Elapsed { get { CheckOwner(); return _elapsed; } }
    public IReadOnlyList<ShipState> Ships { get { CheckOwner(); return _arena.Ships.Select(s => s.Snapshot()).ToArray(); } }

    internal Match(Guid id, IoC ioc, Scope scope, Arena arena, Rules rules, Func<int, Cell> meteorAt)
    {
        Id = id;
        _ioc = ioc;
        _scope = scope;
        _arena = arena;
        _rules = rules;
        _meteorAt = meteorAt;
        _players = arena.Ships.ToDictionary(s => s.Player);
    }

    private static readonly IReadOnlyDictionary<Order, string> OrderKeys = new Dictionary<Order, string>
    {
        [Order.Forward] = "Command.Move",
        [Order.TurnRight] = "Command.Rotate",
        [Order.Fire] = "Command.Fire",
        [Order.Supply] = "Command.Supply"
    };

    public void Submit(string player, Order order)
    {
        if (!TrySubmit(player, order)) throw new InvalidOperationException("У игрока уже есть приказ на такт.");
    }

    internal bool TrySubmit(string player, Order order)
    {
        CheckRunning();
        if (!_players.TryGetValue(player, out var ship)) throw new KeyNotFoundException(player);
        if (!OrderKeys.ContainsKey(order)) throw new ArgumentOutOfRangeException(nameof(order));
        if (!_orderedPlayers.Add(player)) return false;
        _orders.Enqueue((ship, order));
        return true;
    }

    public IReadOnlyList<GameEvent> Tick()
    {
        CheckRunning();
        _inTick = true;
        try
        {
            new InSeparateScopeCommand(_ioc, _scope, new ActionCommand(Advance)).Execute();
            return _arena.DrainEvents();
        }
        catch
        {
            // Расширение могло частично изменить мир; повтор такого такта недопустим.
            Faulted = true;
            throw;
        }
        finally { _inTick = false; }
    }

    public bool Faulted { get; private set; }
    private void Advance()
    {
        _arena.Now = _elapsed;
        while (_orders.TryDequeue(out var input))
        {
            var key = OrderKeys[input.Order];
            _ioc.Resolve<Func<Ship, ICommand>>(key)(input.Ship).Execute();
        }
        _orderedPlayers.Clear();
        _arena.AdvanceShots();
        if (_elapsed > 0 && _elapsed % _rules.MeteorInterval == 0)
            _arena.Meteor(_meteorAt(_elapsed));
        _arena.Deliver();
        if (++_elapsed == _rules.Duration) _result = _arena.Finish(Id);
    }

    private void CheckRunning()
    {
        CheckOwner();
        if (_result != null || Faulted || _inTick) throw new InvalidOperationException("Матч не принимает команды.");
    }

    private void CheckOwner()
    {
        if (_owner != Thread.CurrentThread) throw new InvalidOperationException("Матч принадлежит другому потоку.");
    }
}
