using SpaceBattle.GameCore;
using SpaceBattle.Infrastructure;

namespace SpaceBattle.Server;

public sealed class GamePool
{
    private readonly Thread _owner = Thread.CurrentThread;
    private readonly Dictionary<Guid, Match> _games = [];
    private readonly MatchFactory _factory;

    internal GamePool(MatchFactory factory) => _factory = factory;

    public Match Start(Guid id, IReadOnlyList<string> first, IReadOnlyList<string> second, Rules? rules = null,
        IEnumerable<Cell>? obstacles = null, Func<int, Cell>? meteorAt = null, Action<Scope>? configure = null)
    {
        CheckOwner();
        if (id == Guid.Empty || _games.ContainsKey(id)) throw new ArgumentException("ID игры пуст или уже занят.", nameof(id));
        var match = _factory.Create(id, first, second, rules, obstacles, meteorAt, configure);
        _games.Add(id, match);
        return match;
    }

    public Match Get(Guid id)
    {
        CheckOwner();
        return _games[id];
    }

    public bool RemoveFinished(Guid id)
    {
        CheckOwner();
        return _games.TryGetValue(id, out var game) && (game.Result != null || game.Faulted) && _games.Remove(id);
    }

    private void CheckOwner()
    {
        if (Thread.CurrentThread != _owner) throw new InvalidOperationException("Пул принадлежит другому потоку.");
    }
}
