namespace SpaceBattle.Infrastructure;

public sealed class Scope(Scope? parent = null)
{
    private readonly Dictionary<string, Func<object>> _factories = new();
    private bool _sealed;

    public void Register<T>(string key, Func<T> factory) where T : notnull
    {
        if (_sealed) throw new InvalidOperationException("Scope уже опубликован.");
        _factories.Add(key, () => factory());
    }

    public void Seal() => _sealed = true;

    internal object Resolve(string key)
    {
        if (_factories.TryGetValue(key, out var factory)) return factory();
        if (parent is not null) return parent.Resolve(key);
        throw new KeyNotFoundException(key);
    }
}

public sealed class IoC : IDisposable
{
    private readonly ThreadLocal<Scope> _current;

    public IoC(Scope root)
    {
        root.Seal();
        _current = new(() => root);
    }

    public Scope Current => _current.Value!;
    public T Resolve<T>(string key) => (T)Current.Resolve(key);
    internal void Set(Scope scope) => _current.Value = scope;
    public void Dispose() => _current.Dispose();
}

public sealed class InSeparateScopeCommand(IoC ioc, Scope scope, ICommand command) : ICommand
{
    public void Execute()
    {
        var previous = ioc.Current;
        ioc.Set(scope);
        try { command.Execute(); }
        finally { ioc.Set(previous); }
    }
}
