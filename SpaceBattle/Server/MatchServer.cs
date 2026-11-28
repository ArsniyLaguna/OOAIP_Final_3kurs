namespace SpaceBattle.Server;

public sealed class MatchServer : IDisposable
{
    private readonly GameServices _services = new();
    public GamePool CreatePool() => _services.CreatePool();
    public void Dispose() => _services.Dispose();
}
