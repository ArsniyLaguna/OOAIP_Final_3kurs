using System.Threading.Channels;
using SpaceBattle.GameCore;

namespace SpaceBattle.Server;

public enum OrderStatus { Accepted, Duplicate, InactiveMatch, WrongTick }

public sealed record MatchFrame(int Elapsed, IReadOnlyList<ShipState> Ships, IReadOnlyList<GameEvent> Events);

public sealed class RunningMatch
{
    private readonly Channel<MatchFrame> _frames = Channel.CreateUnbounded<MatchFrame>();
    private readonly TaskCompletionSource<MatchResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal RunningMatch(Match match)
    {
        Id = match.Id;
        Initial = new MatchFrame(0, match.Ships, []);
    }

    public Guid Id { get; }
    public MatchFrame Initial { get; }
    public ChannelReader<MatchFrame> Frames => _frames.Reader;
    public Task<MatchResult> Completion => _result.Task;

    internal void Publish(MatchFrame frame) => _frames.Writer.TryWrite(frame);

    internal void Finish(MatchResult result)
    {
        _result.SetResult(result);
        _frames.Writer.Complete();
    }

    internal void Fail(Exception error)
    {
        _result.SetException(error);
        _frames.Writer.Complete(error);
    }

    internal void Cancel()
    {
        _result.SetCanceled();
        _frames.Writer.Complete(new OperationCanceledException("Сервер остановлен."));
    }
}
