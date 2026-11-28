namespace SpaceBattle.GameCore;

public sealed record ShipState(string Player, int Team, Cell Spawn, Cell Position, Heading Heading,
    int Hull, int Fuel, int Ammo, int Kills, int Deaths, long? DeliveryAt);

public sealed class Ship
{
    private readonly Rules _rules;
    internal Ship(string player, int team, Cell spawn, Rules rules)
    {
        Player = player;
        Team = team;
        Spawn = spawn;
        _rules = rules;
        Respawn();
    }

    public string Player { get; }
    public int Team { get; }
    public Cell Spawn { get; }
    public Cell Position { get; internal set; }
    public Heading Heading { get; private set; }
    public int Hull { get; private set; }
    public int Fuel { get; private set; }
    public int Ammo { get; private set; }
    public int Kills { get; private set; }
    public int Deaths { get; private set; }
    public long? DeliveryAt { get; private set; }
    private long _nextSupply;
    private long _nextShot;

    internal ShipState Snapshot() => new(Player, Team, Spawn, Position, Heading, Hull, Fuel, Ammo, Kills, Deaths, DeliveryAt);

    private void Respawn()
    {
        Position = Spawn;
        Heading = Team == 0 ? Heading.East : Heading.West;
        Hull = _rules.Hull;
        Fuel = _rules.Fuel / 2;
        Ammo = _rules.Ammo / 2;
        _nextShot = 0;
    }

    internal void Rotate() => Heading = (Heading)(((int)Heading + 1) % 4);

    internal bool SpendMoveFuel()
    {
        if (Fuel < _rules.FuelPerMove) return false;
        Fuel -= _rules.FuelPerMove;
        return true;
    }

    internal bool TryFire(int now)
    {
        if (Ammo == 0 || now < _nextShot) return false;
        Ammo--;
        _nextShot = (long)now + _rules.FireInterval;
        return true;
    }

    internal void CallCourier(int now)
    {
        if (DeliveryAt == null && now >= _nextSupply) DeliveryAt = (long)now + _rules.DeliveryDelay;
    }

    internal bool Deliver(int now)
    {
        if (DeliveryAt != now) return false;
        Fuel = (int)Math.Min(_rules.Fuel, (long)Fuel + _rules.SupplyFuel);
        Ammo = (int)Math.Min(_rules.Ammo, (long)Ammo + _rules.SupplyAmmo);
        CloseDelivery(now);
        return true;
    }

    private void CloseDelivery(int now)
    {
        DeliveryAt = null;
        _nextSupply = (long)now + _rules.DeliveryCooldown;
    }

    internal bool Damage(int amount, Ship? attacker, int now)
    {
        Hull = Math.Max(0, Hull - amount);
        if (Hull > 0) return false;
        Deaths++;
        if (attacker != null) attacker.Kills++;
        if (DeliveryAt.HasValue) CloseDelivery(now);
        Respawn();
        return true;
    }
}
