namespace SpaceBattle.GameCore;

/// <summary>Определяет урон вражеской торпеды при попадании.</summary>
public interface IShotDamagePolicy
{
    int Calculate(ShipState attacker, ShipState target, int baseDamage);
}

public sealed class FixedShotDamagePolicy : IShotDamagePolicy
{
    public int Calculate(ShipState attacker, ShipState target, int baseDamage) => baseDamage;
}
