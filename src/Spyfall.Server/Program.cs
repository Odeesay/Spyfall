using Spyfall.Server.Hubs;
using Spyfall.Server.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseOrleans(siloBuilder =>
{
    siloBuilder.UseLocalhostClustering();
});

builder.Services.AddSignalR();
builder.Services.AddSingleton<ConnectionTracker>();
builder.Services.AddSingleton<GameRoomObserverService>();

var app = builder.Build();

app.MapPost("/api/rooms", () =>
{
    const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    var code = new string(Enumerable.Range(0, 4)
        .Select(_ => chars[Random.Shared.Next(chars.Length)])
        .ToArray());

    return Results.Ok(new { RoomCode = code });
});

app.MapHub<SpyfallHub>("/hubs/spyfall");

app.Run();