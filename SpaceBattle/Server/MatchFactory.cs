using SpaceBattle.GameCore;
using SpaceBattle.Infrastructure;

namespace SpaceBattle.Server;

internal sealed class MatchFactory(IoC ioc, Scope root)
{
    public Match Create(Guid id, IReadOnlyList<string> first, IReadOnlyList<string> second, Rules? rules = null,
        IEnumerable<Cell>? obstacles = null, Func<int, Cell>? meteorAt = null, Action<Scope>? configure = null)
    {
        rules ??= new();
        rules.Validate();
        if (first.Count != rules.TeamSize || second.Count != rules.TeamSize)
            throw new ArgumentException("Неверный размер команды.");
        var names = first.Concat(second).ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct().Count() != names.Length)
            throw new ArgumentException("Игроки должны иметь уникальные непустые ID.");
        var scope = new Scope(root);
        var ships = new List<Ship>();
        Arena? arena = null;
        var initialize = new MacroCommand([
            new ActionCommand(() =>
            {
                for (int team = 0; team < 2; team++)
                {
                    var roster = team == 0 ? first : second;
                    for (int i = 0; i < roster.Count; i++)
                    {
                        var spawn = new Cell(team == 0 ? 1 : rules.Width - 2,
                            (int)(((2L * i + 1) * rules.Height) / (2L * roster.Count)));
                        ships.Add(new Ship(roster[i], team, spawn, rules));
                    }
                }
            }),
            new ActionCommand(() =>
            {
                configure?.Invoke(scope);
                var damage = ioc.Resolve<IShotDamagePolicy>("Combat.ShotDamage");
                arena = new Arena(rules, ships.ToArray(), obstacles ?? [], damage);
                scope.Register("Game.Arena", () => arena);
                scope.Seal();
            })
        ]);
        new InSeparateScopeCommand(ioc, scope, initialize).Execute();
        meteorAt ??= _ => new Cell(Random.Shared.Next(rules.Width), Random.Shared.Next(rules.Height));
        return new Match(id, ioc, scope, arena!, rules, meteorAt);
    }
}
