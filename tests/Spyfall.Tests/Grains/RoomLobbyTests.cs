using Spyfall.Contracts.Enums;
using Spyfall.Contracts.Grains;
using Spyfall.Tests.Infrastructure;
using Xunit;

namespace Spyfall.Tests.Grains;

[Collection(ClusterCollection.Name)]
public class RoomLobbyTests
{
    private readonly ClusterFixture _fixture;

    public RoomLobbyTests(ClusterFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task JoinAsync_FirstPlayerBecomesHost_NextPlayersDoNot()
    {
        var room = _fixture.CreateRoom();

        Assert.True((await room.JoinAsync("p1", "Alex")).IsSuccess);
        Assert.True((await room.JoinAsync("p2", "Bohdan")).IsSuccess);

        var view = await room.GetPlayerViewAsync("p1");

        Assert.Equal(GamePhase.Lobby, view.Phase);
        Assert.Equal(2, view.Players.Count);
        Assert.True(view.Players.Single(p => p.PlayerId == "p1").IsHost);
        Assert.False(view.Players.Single(p => p.PlayerId == "p2").IsHost);
    }

    [Fact]
    public async Task JoinAsync_BlankName_ReturnsFailure()
    {
        var room = _fixture.CreateRoom();

        var result = await room.JoinAsync("p1", "   ");

        Assert.False(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task StartRoundAsync_NonHostOrTooFewPlayers_ReturnsFailure()
    {
        var room = _fixture.CreateRoom();
        await room.JoinAsync("p1", "Alex");
        await room.JoinAsync("p2", "Bohdan");

        // less that 3 players
        var tooFewResult = await room.StartRoundAsync("p1");
        Assert.False(tooFewResult.IsSuccess);

        await room.JoinAsync("p3", "Max");

        // non host start attempt
        var nonHostResult = await room.StartRoundAsync("p2");
        Assert.False(nonHostResult.IsSuccess);
    }

    [Fact]
    public async Task JoinAsync_DuringActiveRound_BlocksNewPlayersAndReconnectsExisting()
    {
        var room = _fixture.CreateRoom();
        await room.JoinAsync("p1", "Alex");
        await room.JoinAsync("p2", "Bohdan");
        await room.JoinAsync("p3", "Max");
        await room.StartRoundAsync("p1");

        // p2 disconnect and returns
        await room.SetConnectionStatusAsync("p2", isConnected: false);
        var reconnectResult = await room.JoinAsync("p2", "Bohdan");
        Assert.True(reconnectResult.IsSuccess);

        var view = await room.GetPlayerViewAsync("p2");
        Assert.True(view.Players.Single(p => p.PlayerId == "p2").IsConnected);

        // new player p4 cannot joing during active round
        var strangerResult = await room.JoinAsync("p4", "Stranger");
        Assert.False(strangerResult.IsSuccess);
    }

    [Fact]
    public async Task LeaveAsync_HostLeaves_TransfersHostToNextConnectedPlayer()
    {
        var room = _fixture.CreateRoom();
        await room.JoinAsync("p1", "Alex");
        await room.JoinAsync("p2", "Bohdan");
        await room.JoinAsync("p3", "Max");

        await room.SetConnectionStatusAsync("p2", isConnected: false);
        await room.LeaveAsync("p1");

        var view = await room.GetPlayerViewAsync("p3");
        Assert.Equal(2, view.Players.Count);
        Assert.True(view.Players.Single(p => p.PlayerId == "p3").IsHost);
    }

    [Fact]
    public async Task LeaveAsync_AllPlayersLeaveDuringRound_ResetsAndFreesRoom()
    {
        var roomCode = $"FREE{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        var room = _fixture.CreateRoom(roomCode);

        await room.JoinAsync("p1", "Alex");
        await room.JoinAsync("p2", "Bohdan");
        await room.JoinAsync("p3", "Max");
        await room.StartRoundAsync("p1");

        await room.LeaveAsync("p1");
        await room.LeaveAsync("p2");
        await room.LeaveAsync("p3");

        var freshRoom = _fixture.CreateRoom(roomCode);
        var joinResult = await freshRoom.JoinAsync("p9", "NewHost");

        Assert.True(joinResult.IsSuccess);
        var view = await freshRoom.GetPlayerViewAsync("p9");
        Assert.Equal(GamePhase.Lobby, view.Phase);
        var singlePlayer = Assert.Single(view.Players);
        Assert.Equal("p9", singlePlayer.PlayerId);
        Assert.True(singlePlayer.IsHost);
    }

    [Fact]
    public async Task SetConnectionStatusAsync_AllPlayersDisconnect_ResetsAndFreesRoom()
    {
        var roomCode = $"DISC{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        var room = _fixture.CreateRoom(roomCode);

        await room.JoinAsync("p1", "Alex");
        await room.JoinAsync("p2", "Bohdan");
        await room.JoinAsync("p3", "Max");
        await room.StartRoundAsync("p1");

        await room.SetConnectionStatusAsync("p1", false);
        await room.SetConnectionStatusAsync("p2", false);
        await room.SetConnectionStatusAsync("p3", false);

        var freshRoom = _fixture.CreateRoom(roomCode);
        await freshRoom.JoinAsync("p9", "NewHost");
        var view = await freshRoom.GetPlayerViewAsync("p9");

        Assert.Equal(GamePhase.Lobby, view.Phase);
        Assert.Single(view.Players);
    }

    [Fact]
    public async Task SubscribeAsync_OnRoomChange_PushesNotificationToObserver()
    {
        var roomCode = $"OBS{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        var room = _fixture.CreateRoom(roomCode);

        var observer = new TestRoomObserver();
        var observerRef = _fixture.Cluster.GrainFactory.CreateObjectReference<IGameRoomObserver>(observer);

        await room.SubscribeAsync(observerRef);
        await room.JoinAsync("p1", "Alex");

        var notifiedRoom = await observer.WaitForNotificationAsync();
        Assert.Equal(roomCode, notifiedRoom);
    }

    [Fact]
    public async Task UpdateSettingsAsync_EnforcesMaxPlayersAndTwoSpiesStartRequirement()
    {
        var room = _fixture.CreateRoom();
        await room.JoinAsync("p1", "Host");

        // Host alone in the lobby sets 2 spies and a max limit of 5 players
        var settings = new Spyfall.Contracts.Models.RoomSettings(
            RoundDurationSeconds: 300,
            VotingDurationSeconds: 20,
            SpyCount: 2,
            MaxPlayers: 5,
            AccusationsPerPlayer: 2);

        Assert.True((await room.UpdateSettingsAsync("p1", settings)).IsSuccess);

        await room.JoinAsync("p2", "P2");
        await room.JoinAsync("p3", "P3");
        await room.JoinAsync("p4", "P4");

        // With 4 players and 2 spies, starting must be blocked (requires at least 5)
        var earlyStart = await room.StartRoundAsync("p1");
        Assert.False(earlyStart.IsSuccess);

        // 5th player joins successfully, 6th is rejected due to MaxPlayers = 5
        Assert.True((await room.JoinAsync("p5", "P5")).IsSuccess);
        Assert.False((await room.JoinAsync("p6", "P6")).IsSuccess);

        // Now the round starts with 2 spies
        Assert.True((await room.StartRoundAsync("p1")).IsSuccess);
    }
}