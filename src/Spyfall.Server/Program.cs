using Microsoft.Extensions.Options;
using Spyfall.Domain.Data;
using Spyfall.Domain.Models;
using Spyfall.Server.Hubs;
using Spyfall.Server.Services;
using System.Text.Json.Serialization;
using Spyfall.Contracts.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseOrleans(siloBuilder =>
{
    siloBuilder.UseLocalhostClustering();
});


builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
})
.AddJsonProtocol(options =>
{
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy
            .SetIsOriginAllowed(_ => true) // later .WithOrigins("https://your-domain.com")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddSingleton<ConnectionTracker>();
builder.Services.AddSingleton<GameRoomObserverService>();
builder.Services.Configure<RoomSettingsLimits>(
    builder.Configuration.GetSection("RoomSettingsLimits"));

var app = builder.Build();

app.UseCors("FrontendPolicy");

// REST

app.MapGet("/api/health", () => Results.Ok(new { Status = "Healthy" }));


app.MapPost("/api/rooms", () =>
{
    const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    var code = new string(Enumerable.Range(0, 4)
        .Select(_ => chars[Random.Shared.Next(chars.Length)])
        .ToArray());

    return Results.Ok(new { RoomCode = code });
});

app.MapGet("/api/rooms/settings", (IOptions<RoomSettingsLimits> limits) =>
    Results.Ok(new
    {
        Defaults = new RoomSettings(),
        Limits = limits.Value
    }));


app.MapGet("/api/locations", () => Results.Ok(DefaultLocations.All));


app.MapHub<SpyfallHub>("/hubs/spyfall");

app.Run();