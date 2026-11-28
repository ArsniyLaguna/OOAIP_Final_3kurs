using SpaceBattle.Infrastructure;

namespace SpaceBattle.Engine;

/// <summary>Выполняет накопленные команды по порядку и затем один шаг правил игры.</summary>
public sealed class GameLoop(ICommand step)
{
    private readonly Queue<ICommand> _commands = new();
    private readonly ICommand _step = step ?? throw new ArgumentNullException(nameof(step));

    public void Enqueue(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _commands.Enqueue(command);
    }

    public void Tick()
    {
        while (_commands.TryDequeue(out var command)) command.Execute();
        _step.Execute();
    }
}
