namespace SpaceBattle.GameCore;

public readonly record struct Cell(int X, int Y)
{
    public Cell Step(Heading direction) => direction switch
    {
        Heading.East => new(X + 1, Y),
        Heading.South => new(X, Y + 1),
        Heading.West => new(X - 1, Y),
        Heading.North => new(X, Y - 1),
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    internal bool Outside(Rules r) => X < 0 || Y < 0 || X >= r.Width || Y >= r.Height;
}

public enum Heading { East, South, West, North }
public enum Order { Forward, TurnRight, Fire, Supply }

public sealed record Rules
{
    public int Duration { get; init; } = 120;
    public int TeamSize { get; init; } = 5;
    public int Width { get; init; } = 41;
    public int Height { get; init; } = 15;
    public int Hull { get; init; } = 100;
    public int Fuel { get; init; } = 100;
    public int Ammo { get; init; } = 10;
    public int FuelPerMove { get; init; } = 2;
    public int ShotDamage { get; init; } = 100;
    public int ShotSpeed { get; init; } = 12;
    public int ShotLifetime { get; init; } = 8;
    public int FireInterval { get; init; } = 1;
    public int DeliveryDelay { get; init; } = 6;
    public int DeliveryCooldown { get; init; } = 20;
    public int SupplyFuel { get; init; } = 25;
    public int SupplyAmmo { get; init; } = 5;
    public int MeteorInterval { get; init; } = 10;
    public int MeteorRadius { get; init; } = 1;

    internal void Validate()
    {
        int[] positive = [Duration, TeamSize, Width, Height, Hull, Fuel, Ammo, FuelPerMove,
            ShotDamage, ShotSpeed, ShotLifetime, FireInterval, DeliveryDelay, DeliveryCooldown, MeteorInterval];
        if (positive.Any(n => n < 1) || Width < 5 || Height < TeamSize || MeteorRadius < 0
            || SupplyFuel < 0 || SupplyAmmo < 0) throw new ArgumentOutOfRangeException(nameof(Rules));
    }
}
