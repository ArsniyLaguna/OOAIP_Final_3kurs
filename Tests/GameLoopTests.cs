using SpaceBattle.Engine;
using SpaceBattle.Infrastructure;
using Xunit;

namespace SpaceBattle.Tests;

public class GameLoopTests
{
    [Fact]
    public void ExecutesCommandsInOrderBeforeTheGameStep()
    {
        var history = new List<string>();
        var loop = new GameLoop(new ActionCommand(() => history.Add("step")));
        loop.Enqueue(new ActionCommand(() => history.Add("first")));
        loop.Enqueue(new ActionCommand(() => history.Add("second")));
        loop.Tick();
        loop.Tick();
        Assert.Equal(new[] { "first", "second", "step", "step" }, history);
    }

    [Fact]
    public void DoesNotExecuteStepWhenACommandFails()
    {
        var steps = 0;
        var loop = new GameLoop(new ActionCommand(() => steps++));
        loop.Enqueue(new ActionCommand(() => throw new InvalidOperationException("failed")));
        Assert.Throws<InvalidOperationException>(loop.Tick);
        Assert.Equal(0, steps);
    }

    [Fact]
    public void CanRunAnotherGameWithoutSpaceBattleObjects()
    {
        var counter = 0;
        var loop = new GameLoop(new ActionCommand(() => counter *= 2));
        loop.Enqueue(new ActionCommand(() => counter += 3));
        loop.Tick();
        Assert.Equal(6, counter);
    }

    [Fact]
    public void RejectsMissingCommands()
    {
        Assert.Throws<ArgumentNullException>(() => new GameLoop(null!));
        var loop = new GameLoop(new ActionCommand(() => { }));
        Assert.Throws<ArgumentNullException>(() => loop.Enqueue(null!));
    }
}
