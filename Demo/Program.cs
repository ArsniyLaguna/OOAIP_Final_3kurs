using System.Text.Json;
using SpaceBattle.GameCore;
using SpaceBattle.Server;

namespace SpaceBattle.Demo;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var resultPath = args.FirstOrDefault() ?? "match-result.json";
        using var server = new MatchServer(TimeSpan.FromMilliseconds(20));
        string[] Roster(string team) => Enumerable.Range(1, 5).Select(i => $"{team}-{i}").ToArray();
        var random = new Random(2026);
        var rules = new Rules();
        var match = await server.StartAsync(Guid.NewGuid(), Roster("А"), Roster("Б"), rules,
            [new Cell(20, 7)], _ => new(random.Next(rules.Width), random.Next(rules.Height)));
        async Task SendOrders(MatchFrame frame)
        {
            var orders = frame.Ships.Select(ship =>
            {
                var order = Decide(ship.Ammo, frame.Elapsed);
                return server.SubmitAsync(match.Id, ship.Player, order, expectedTick: frame.Elapsed);
            });
            // Если вывод отстал от симуляции, сервер отклоняет устаревший ввод.
            await Task.WhenAll(orders);
        }

        await SendOrders(match.Initial);
        await foreach (var frame in match.Frames.ReadAllAsync())
        {
            foreach (var e in frame.Events)
                Console.WriteLine($"{e.Second,3} с  {e.Kind,-12} {e.Player} ({e.At.X}, {e.At.Y})");
            if (frame.Elapsed < rules.Duration) await SendOrders(frame);
        }
        var result = await match.Completion;
        Console.WriteLine(Outcome(result));
        File.WriteAllText(resultPath, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static Order Decide(int ammo, int elapsed) =>
        ammo == 0 ? Order.Supply : elapsed % 3 == 0 ? Order.Forward : Order.Fire;

    public static string Outcome(MatchResult result)
    {
        var outcome = result.Winner switch
        {
            0 => "Победила команда А.",
            1 => "Победила команда Б.",
            _ => "Ничья."
        };
        return $"Счёт {result.FirstScore} — {result.SecondScore}. {outcome}";
    }
}
