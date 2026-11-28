using System.Text.Json;
using SpaceBattle.Demo;
using SpaceBattle.GameCore;
using Xunit;

namespace SpaceBattle.Tests;

public class DemoTests
{
    [Theory]
    [InlineData(0, 0, Order.Supply)]
    [InlineData(1, 3, Order.Forward)]
    [InlineData(1, 4, Order.Fire)]
    public void PilotChoosesOrdersFromActualResources(int ammo, int elapsed, Order expected) =>
        Assert.Equal(expected, Program.Decide(ammo, elapsed));

    [Theory]
    [InlineData(5, 3, "Победила команда А.")]
    [InlineData(0, 1, "Победила команда Б.")]
    [InlineData(2, 2, "Ничья.")]
    public void SummaryReportsWinnerFromScores(int first, int second, string verdict)
    {
        var result = new MatchResult(Guid.NewGuid(), first, second, []);
        Assert.Equal($"Счёт {first} — {second}. {verdict}", Program.Outcome(result));
    }

    [Fact]
    public async Task MainWritesACompleteResultForBothTeams()
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"match-{Guid.NewGuid():N}.json");
        try
        {
            await Program.Main([path]).WaitAsync(TimeSpan.FromSeconds(30));
            var result = JsonSerializer.Deserialize<MatchResult>(await File.ReadAllTextAsync(path))!;
            Assert.NotEqual(Guid.Empty, result.Id);
            Assert.Equal(10, result.Players.Select(p => p.Player).Distinct().Count());
            Assert.Equal(5, result.Players.Count(p => p.Team == 0));
            Assert.Equal(5, result.Players.Count(p => p.Team == 1));
            Assert.Equal(result.FirstScore, result.Players.Where(p => p.Team == 1).Sum(p => p.Deaths));
            Assert.Equal(result.SecondScore, result.Players.Where(p => p.Team == 0).Sum(p => p.Deaths));
        }
        finally { File.Delete(path); }
    }
}
