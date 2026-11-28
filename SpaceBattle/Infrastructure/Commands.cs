namespace SpaceBattle.Infrastructure;

// Контракт и последовательный MacroCommand адаптированы из SpaceBattle.Lib (863ffa9).
public interface ICommand
{
    void Execute();
}

public sealed class MacroCommand(IEnumerable<ICommand> steps) : ICommand
{
    private readonly ICommand[] _steps = steps.ToArray();

    public void Execute()
    {
        foreach (var step in _steps) step.Execute();
    }
}

public sealed class ActionCommand(Action action) : ICommand
{
    public void Execute() => action();
}
