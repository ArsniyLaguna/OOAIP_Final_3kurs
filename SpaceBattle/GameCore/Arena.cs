namespace SpaceBattle.GameCore;

public sealed record GameEvent(int Second, string Kind, string? Player, Cell At);
public sealed record PlayerResult(string Player, int Team, int Kills, int Deaths);
public sealed record MatchResult(Guid Id, int FirstScore, int SecondScore, IReadOnlyList<PlayerResult> Players)
{
    public int? Winner => FirstScore == SecondScore ? null : FirstScore > SecondScore ? 0 : 1;
}

internal sealed class Arena
{
    private sealed class Shot(Ship owner, int now, Rules rules)
    {
        public Ship Owner { get; } = owner;
        public Heading Direction { get; } = owner.Heading;
        public Cell Position { get; set; } = owner.Position;
        public long Expires { get; } = (long)now + rules.ShotLifetime;
    }

    private readonly Rules _rules;
    private readonly IShotDamagePolicy _shotDamage;
    private readonly HashSet<Cell> _walls;
    private readonly List<Shot> _shots = [];
    private readonly List<GameEvent> _events = [];
    public IReadOnlyList<Ship> Ships { get; }
    public int Now { get; set; }
    public Arena(Rules rules, Ship[] ships, IEnumerable<Cell> walls, IShotDamagePolicy shotDamage)
    {
        _rules = rules;
        _shotDamage = shotDamage;
        Ships = Array.AsReadOnly(ships);
        _walls = walls.ToHashSet();
        if (_walls.Any(p => p.Outside(rules) || ships.Any(s => s.Spawn == p)))
            throw new ArgumentException("Препятствие за картой или на старте.", nameof(walls));
    }

    private void Log(string kind, Ship? ship, Cell at) => _events.Add(new(Now, kind, ship?.Player, at));
    public IReadOnlyList<GameEvent> DrainEvents()
    {
        var result = _events.ToArray();
        _events.Clear();
        return result;
    }

    public void Move(Ship ship, Heading direction)
    {
        var next = ship.Position.Step(direction);
        if (next.Outside(_rules)) return;
        var other = Ships.FirstOrDefault(s => s != ship && s.Position == next);
        if (other?.Team == ship.Team || !ship.SpendMoveFuel()) return;
        if (_walls.Contains(next)) Hit(ship, _rules.Hull, null);
        else if (other != null)
        {
            Hit(other, _rules.Hull, ship);
            Hit(ship, _rules.Hull, other);
        }
        else
        {
            ship.Position = next;
            Log("движение", ship, next);
        }
    }

    public void Fire(Ship ship)
    {
        if (!ship.TryFire(Now)) return;
        _shots.Add(new(ship, Now, _rules));
        Log("выстрел", ship, ship.Position);
    }

    public void AdvanceShots()
    {
        _shots.RemoveAll(shot =>
        {
            if (Now >= shot.Expires) return true;
            for (int i = 0; i < _rules.ShotSpeed; i++)
            {
                shot.Position = shot.Position.Step(shot.Direction);
                var p = shot.Position;
                if (p.Outside(_rules) || p.X == 0 || p.Y == 0 || p.X == _rules.Width - 1
                    || p.Y == _rules.Height - 1 || _walls.Contains(p)) return true;
                var target = Ships.FirstOrDefault(s => s != shot.Owner && s.Position == p);
                if (target == null) continue;
                if (target.Team != shot.Owner.Team)
                {
                    var damage = _shotDamage.Calculate(shot.Owner.Snapshot(), target.Snapshot(), _rules.ShotDamage);
                    if (damage < 0) throw new InvalidOperationException("Урон не может быть отрицательным.");
                    Hit(target, damage, shot.Owner);
                }
                return true;
            }
            return false;
        });
    }

    private void Hit(Ship target, int amount, Ship? source)
    {
        var at = target.Position;
        if (target.Team == source?.Team) return;
        Log("попадание", target, at);
        if (!target.Damage(amount, source, Now)) return;
        Log("гибель", target, at);
        Log("возрождение", target, target.Spawn);
    }

    public void Meteor(Cell at)
    {
        Log("метеорит", null, at);
        var victims = Ships.Where(s => Math.Abs((long)s.Position.X - at.X) <= _rules.MeteorRadius
            && Math.Abs((long)s.Position.Y - at.Y) <= _rules.MeteorRadius).ToArray();
        foreach (var ship in victims) Hit(ship, _rules.Hull, null);
    }

    public void Deliver()
    {
        foreach (var ship in Ships)
            if (ship.Deliver(Now)) Log("доставка", ship, ship.Position);
    }

    public MatchResult Finish(Guid id)
    {
        var rows = Ships.Select(s => new PlayerResult(s.Player, s.Team, s.Kills, s.Deaths)).ToArray();
        return new(id, rows.Where(p => p.Team == 1).Sum(p => p.Deaths),
            rows.Where(p => p.Team == 0).Sum(p => p.Deaths), Array.AsReadOnly(rows));
    }
}
