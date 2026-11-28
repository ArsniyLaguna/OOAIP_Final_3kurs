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
        Register("Command.Move", Move);
        Register("Command.Fire", Fire);
        Register("Command.Rotate", ship => ship.Rotate());
        Register("Command.Supply", Supply);
        _ioc = new IoC(_root);
    }

    private void Register(string key, Action<Ship> action) =>
        _root.Register<Func<Ship, ICommand>>(key, () => ship => new ActionCommand(() => action(ship)));

    private void Move(Ship ship)
    {
        var direction = _ioc.Resolve<Func<ShipState, Heading>>("Movement.Direction");
        _ioc.Resolve<Arena>("Game.Arena").Move(ship, direction(ship.Snapshot()));
    }

    private void Fire(Ship ship) => _ioc.Resolve<Arena>("Game.Arena").Fire(ship);
    private void Supply(Ship ship) => ship.CallCourier(_ioc.Resolve<Arena>("Game.Arena").Now);
    internal GamePool CreatePool() => new(new MatchFactory(_ioc, _root));
    public void Dispose() => _ioc.Dispose();
}
