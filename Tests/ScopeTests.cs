using SpaceBattle.Infrastructure;
using Xunit;

namespace SpaceBattle.Tests;

public class ScopeTests
{
    [Fact]
    public void MacroRunsEveryStepInDeclaredOrder()
    {
        List<int> seen = [];
        new MacroCommand([new ActionCommand(() => seen.Add(2)), new ActionCommand(() => seen.Add(1))]).Execute();
        Assert.Equal(new[] { 2, 1 }, seen);
    }

    [Fact]
    public void MacroSnapshotsItsStepsAndStopsAtFirstError()
    {
        List<int> seen = [];
        var steps = new List<ICommand> {
            new ActionCommand(() => seen.Add(1)),
            new ActionCommand(() => throw new FormatException()),
            new ActionCommand(() => seen.Add(3))
        };
        var command = new MacroCommand(steps);
        steps.Clear();
        Assert.Throws<FormatException>(command.Execute);
        Assert.Equal(new[] { 1 }, seen);
    }

    [Fact]
    public void LocalRegistrationShadowsParentAndFailureRestoresBothScopes()
    {
        var root = new Scope();
        root.Register("rule", () => 1);
        root.Register("common", () => 3);
        using var ioc = new IoC(root);
        Assert.Throws<InvalidOperationException>(() => root.Register("new", () => 2));
        var game = new Scope(root);
        game.Register("rule", () => 2);
        Assert.Throws<ArgumentException>(() => game.Register("rule", () => 4));
        var nested = new Scope(game);
        new InSeparateScopeCommand(ioc, game, new ActionCommand(() =>
        {
            Assert.Equal(2, ioc.Resolve<int>("rule"));
            Assert.Equal(3, ioc.Resolve<int>("common"));
            var fail = new InSeparateScopeCommand(ioc, nested, new ActionCommand(() =>
                ioc.Resolve<int>("missing")));
            Assert.Throws<KeyNotFoundException>(fail.Execute);
            Assert.Same(game, ioc.Current);
        })).Execute();
        Assert.Equal(1, ioc.Resolve<int>("rule"));
    }

    [Fact]
    public void EachPhysicalThreadStartsInRoot()
    {
        var root = new Scope();
        using var ioc = new IoC(root);
        Scope? observed = null;
        new InSeparateScopeCommand(ioc, new Scope(root), new ActionCommand(() =>
        {
            var thread = new Thread(() => observed = ioc.Current);
            thread.Start();
            thread.Join();
        })).Execute();
        Assert.Same(root, observed);
    }
}
