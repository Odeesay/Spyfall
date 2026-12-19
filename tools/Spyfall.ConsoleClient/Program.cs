using Microsoft.AspNetCore.SignalR.Client;
using Spyfall.Contracts.Enums;
using Spyfall.Contracts.Models;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

Console.Write("Server URL (Enter for http://localhost:5000): ");
var baseUrl = Console.ReadLine()?.Trim();
if (string.IsNullOrWhiteSpace(baseUrl))
    baseUrl = "http://localhost:5000";

Console.Write("Room Code (e.g. TEST): ");
var roomCode = Console.ReadLine()?.Trim().ToUpperInvariant();
if (string.IsNullOrWhiteSpace(roomCode))
    roomCode = "TEST";

Console.Write("Your Name: ");
var playerName = Console.ReadLine()?.Trim();
if (string.IsNullOrWhiteSpace(playerName))
    playerName = "Player";

var playerId = Guid.NewGuid().ToString("N")[..6];
var renderLock = new object();
PlayerViewDto? currentView = null;

var hubUrl = $"{baseUrl.TrimEnd('/')}/hubs/spyfall";

var connection = new HubConnectionBuilder()
    .WithUrl(hubUrl)
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    })
    .WithAutomaticReconnect()
    .Build();

connection.On<PlayerViewDto>("RoomStateUpdated", view =>
{
    lock (renderLock)
    {
        currentView = view;
        RenderView(view, playerId);
    }
});

Console.WriteLine($"1/2 Connecting to {hubUrl}...");
await connection.StartAsync();

Console.WriteLine($"2/2 Connected! Joining room '{roomCode}'...");
var joinResult = await connection.InvokeAsync<RoomActionResult>("JoinRoom", roomCode, playerId, playerName);
if (!joinResult.IsSuccess)
{
    Console.WriteLine($"Failed to join: {joinResult.ErrorMessage}");
    return;
}

while (true)
{
    var input = Console.ReadLine()?.Trim();
    if (string.IsNullOrWhiteSpace(input))
        continue;

    var parts = input.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
    var cmd = parts[0].ToLowerInvariant();
    var arg = parts.Length > 1 ? parts[1].Trim() : string.Empty;

    if (cmd is "exit" or "quit")
    {
        await connection.InvokeAsync("LeaveRoom");
        break;
    }

    RoomActionResult? result = cmd switch
    {
        "start" => await connection.InvokeAsync<RoomActionResult>("StartRound"),
        "end" => await connection.InvokeAsync<RoomActionResult>("EndRound"),
        "accuse" when !string.IsNullOrEmpty(arg) => await connection.InvokeAsync<RoomActionResult>("AccusePlayer", arg),
        "vote" when arg.Equals("yes", StringComparison.OrdinalIgnoreCase) => await connection.InvokeAsync<RoomActionResult>("CastVote", true),
        "vote" when arg.Equals("no", StringComparison.OrdinalIgnoreCase) => await connection.InvokeAsync<RoomActionResult>("CastVote", false),
        "guess" when !string.IsNullOrEmpty(arg) => await connection.InvokeAsync<RoomActionResult>("SpyGuessLocation", arg),
        "set" when !string.IsNullOrEmpty(arg) && currentView is not null =>
    await connection.InvokeAsync<RoomActionResult>("UpdateSettings", ParseSettings(currentView.Settings, arg)),
        _ => null

    };

    if (result is null)
        Console.WriteLine("\nCommands: start | end | accuse <playerId> | vote yes | vote no | guess <Location> | exit");
    else if (!result.IsSuccess)
        Console.WriteLine($"[ERROR] {result.ErrorMessage}");
}

await connection.DisposeAsync();

static RoomSettings ParseSettings(RoomSettings current, string args)
{
    var updated = current;
    foreach (var token in args.Split(' ', StringSplitOptions.RemoveEmptyEntries))
    {
        var kv = token.Split('=', 2);
        if (kv.Length != 2 || !int.TryParse(kv[1], out var val)) continue;

        updated = kv[0].ToLowerInvariant() switch
        {
            "time" or "round" => updated with { RoundDurationSeconds = val },
            "vote" => updated with { VotingDurationSeconds = val },
            "spies" or "spy" => updated with { SpyCount = val },
            "max" => updated with { MaxPlayers = val },
            "acc" => updated with { AccusationsPerPlayer = val },
            _ => updated
        };
    }
    return updated;
}
static void RenderView(PlayerViewDto view, string myId)
{
    Console.Clear();
    Console.WriteLine($"=== SPYFALL | Room: {view.RoomCode} | Phase: {view.Phase} ===");
    Console.WriteLine($"Settings: Round {view.Settings.RoundDurationSeconds}s | Vote {view.Settings.VotingDurationSeconds}s | Spies: {view.Settings.SpyCount} | Max: {view.Settings.MaxPlayers} | Accusations: {view.Settings.AccusationsPerPlayer}");

    if (view.PhaseEndsAtUtc.HasValue)
    {
        var left = view.PhaseEndsAtUtc.Value - DateTimeOffset.UtcNow;
        Console.WriteLine($"Timer: {Math.Max(0, (int)left.TotalSeconds)}s left");
    }
    else if (view.RemainingRoundTimeMs.HasValue)
    {
        Console.WriteLine($"Round Timer PAUSED ({view.RemainingRoundTimeMs.Value / 1000}s remaining)");
    }

    Console.WriteLine();

    if (view.Phase is GamePhase.Playing or GamePhase.Voting)
    {
        if (view.IsSpy)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("YOU ARE THE SPY! Blend in or guess the location.");
            Console.ResetColor();
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"Location: {view.CurrentLocation} | Role: {view.RoleInLocation}");
            Console.ResetColor();
        }

        Console.WriteLine($"Locations: {string.Join(", ", view.PossibleLocations)}");
        Console.WriteLine();
    }

    if (view.ActiveVoting is not null)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"VOTING: {view.ActiveVoting.AccuserId} accused {view.ActiveVoting.SuspectId}");
        Console.WriteLine($"Votes For: {view.ActiveVoting.VotesFor}/{view.ActiveVoting.TotalRequiredVotes} | Against: {view.ActiveVoting.VotesAgainst}");
        Console.ResetColor();
        Console.WriteLine();
    }

    if (view.LastRoundResult is not null)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"ROUND OVER — Winner: {view.LastRoundResult.Winner}");
        Console.WriteLine($"Reason: {view.LastRoundResult.Reason}");
        Console.WriteLine($"Actual Location: {view.LastRoundResult.ActualLocation} | Spy IDs: {string.Join(", ", view.LastRoundResult.SpyIds)}");
        Console.ResetColor();
        Console.WriteLine();
    }

    Console.WriteLine("Players:");
    foreach (var p in view.Players)
    {
        var meTag = p.PlayerId == myId ? " (YOU)" : "";
        var hostTag = p.IsHost ? " [HOST]" : "";
        var statusTag = p.IsConnected ? "" : " [OFFLINE]";
        var votedTag = view.Phase == GamePhase.Voting && p.HasVoted ? " [VOTED]" : "";
        Console.WriteLine($"  [{p.PlayerId}] {p.Name}{meTag}{hostTag}{statusTag}{votedTag} — Score: {p.Score}");
    }

    Console.WriteLine("\nCommands: start | end | accuse <playerId> | vote yes | vote no | guess <Location> | exit");
    Console.Write("> ");
}