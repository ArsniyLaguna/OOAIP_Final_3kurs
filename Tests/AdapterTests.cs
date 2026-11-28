using SpaceBattle.GameCore;
using SpaceBattle.Infrastructure;
using SpaceBattle.Server;
using Xunit;

namespace SpaceBattle.Tests;

public class AdapterTests
{
    private sealed class Pilot : IMovable, IRotatable, IWeapon, ISupplyRequester
    {
        public List<Order> Calls { get; } = [];
        public void MoveForward() => Calls.Add(Order.Forward);
        public void TurnRight() => Calls.Add(Order.TurnRight);
        public void Shoot() => Calls.Add(Order.Fire);
        public void RequestDelivery() => Calls.Add(Order.Supply);
    }

    [Fact]
    public void GeneratedCommandsDispatchToTheirDeclaredRoles()
    {
        var pilot = new Pilot();
        ICommand[] commands = [new FireCommand(pilot), new RotateCommand(pilot),
            new SupplyCommand(pilot), new MoveCommand(pilot)];
        new MacroCommand(commands).Execute();
        Assert.Equal(new[] { Order.Fire, Order.TurnRight, Order.Supply, Order.Forward }, pilot.Calls);
    }

    [Fact]
    public void GeneratedFactoriesBindCommandsToTheSelectedShipAndArena()
    {
        using var server = new MatchServer();
        var game = server.CreatePool().Start(Guid.NewGuid(), ["A"], ["B"],
            new Rules { TeamSize = 1, Width = 19, Height = 7, Duration = 4 });
        game.Submit("A", Order.TurnRight);
        game.Submit("B", Order.Supply);
        game.Tick();
        var first = game.Ships[0];
        var second = game.Ships[1];
        Assert.Equal(Heading.South, first.Heading);
        Assert.Null(first.DeliveryAt);
        Assert.Equal(6L, second.DeliveryAt);
        game.Submit("A", Order.Forward);
        game.Submit("B", Order.Fire);
        var events = game.Tick();
        Assert.Equal(first.Position.Step(Heading.South), game.Ships[0].Position);
        Assert.Equal(second.Ammo - 1, game.Ships[1].Ammo);
        Assert.Contains(events, e => e.Kind == "выстрел" && e.Player == "B");
    }
}
