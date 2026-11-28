using SpaceBattle.GameCore;
using SpaceBattle.Infrastructure;

namespace SpaceBattle.Server;

internal sealed class GameServices : IDisposable
{
    private readonly Scope _root = new();
    private readonly IoC _ioc;

    internal GameServices()
    {
        _root.Register<Func<ShipState, Heading>>("Movement.Direction", () => ship => ship.Heading);
        _root.Register<IShotDamagePolicy>("Combat.ShotDamage", () => new FixedShotDamagePolicy());
        new RegisterGameCommands(_root, this).Execute();
        _ioc = new IoC(_root);
    }

    internal void Move(Ship ship)
    {
        var direction = _ioc.Resolve<Func<ShipState, Heading>>("Movement.Direction");
        _ioc.Resolve<Arena>("Game.Arena").Move(ship, direction(ship.Snapshot()));
    }

    internal void Fire(Ship ship) => _ioc.Resolve<Arena>("Game.Arena").Fire(ship);
    internal void Supply(Ship ship) => ship.CallCourier(_ioc.Resolve<Arena>("Game.Arena").Now);
    internal GamePool CreatePool() => new(new MatchFactory(_ioc, _root));
    public void Dispose() => _ioc.Dispose();
}
