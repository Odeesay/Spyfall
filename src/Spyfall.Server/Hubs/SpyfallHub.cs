using Microsoft.AspNetCore.SignalR;
using Polly;
using Spyfall.Contracts.Grains;
using Spyfall.Contracts.Models;
using Spyfall.Server.Services;

namespace Spyfall.Server.Hubs
{
    public class SpyfallHub : Hub
    {
        private readonly IGrainFactory _grainFactory;
        private readonly ConnectionTracker _connections;
        private readonly GameRoomObserverService _observerService;

        public SpyfallHub(
            IGrainFactory grainFactory,
            ConnectionTracker connections,
            GameRoomObserverService observerService)
        {
            _grainFactory = grainFactory;
            _connections = connections;
            _observerService = observerService;
        }

        public async Task<RoomActionResult> JoinRoom(string roomCode, string playerId, string playerName)
        {
            roomCode = roomCode.Trim().ToUpperInvariant();
            var grain = _grainFactory.GetGrain<IGameRoomGrain>(roomCode);

            await grain.SubscribeAsync(_observerService.GetReference());

            _connections.AddOrUpdate(Context.ConnectionId, roomCode, playerId);

            var result = await grain.JoinAsync(playerId, playerName);
            if (!result.IsSuccess)
                _connections.Remove(Context.ConnectionId);

            return result;
        }

        public async Task LeaveRoom()
        {
            var conn = _connections.Remove(Context.ConnectionId);
            if (conn is null) return;

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            await grain.LeaveAsync(conn.PlayerId);
        }

        public async Task<RoomActionResult> UpdateSettings(RoomSettings settings)
        {
            var conn = _connections.Get(Context.ConnectionId);
            if (conn is null) return RoomActionResult.Fail("You are not in a room.");

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            return await grain.UpdateSettingsAsync(conn.PlayerId, settings);
        }

        public async Task<RoomActionResult> StartRound()
        {
            var conn = _connections.Get(Context.ConnectionId);
            if (conn is null) return RoomActionResult.Fail("You are not in a room.");

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            return await grain.StartRoundAsync(conn.PlayerId);
        }

        public async Task<RoomActionResult> EndRound()
        {
            var conn = _connections.Get(Context.ConnectionId);
            if (conn is null) return RoomActionResult.Fail("You are not in a room.");

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            return await grain.EndRoundAsync(conn.PlayerId);
        }

        public async Task<RoomActionResult> AccusePlayer(string suspectId)
        {
            var conn = _connections.Get(Context.ConnectionId);
            if (conn is null) return RoomActionResult.Fail("You are not in a room.");

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            return await grain.AccusePlayerAsync(conn.PlayerId, suspectId);
        }

        public async Task<RoomActionResult> CastVote(bool isGuilty)
        {
            var conn = _connections.Get(Context.ConnectionId);
            if (conn is null) return RoomActionResult.Fail("You are not in a room.");

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            return await grain.CastVoteAsync(conn.PlayerId, isGuilty);
        }

        public async Task<RoomActionResult> SpyGuessLocation(string locationName)
        {
            var conn = _connections.Get(Context.ConnectionId);
            if (conn is null) return RoomActionResult.Fail("You are not in a room.");

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            return await grain.SpyGuessLocationAsync(conn.PlayerId, locationName);
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var conn = _connections.Remove(Context.ConnectionId);
            if (conn is not null)
            {
                var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
                await grain.SetConnectionStatusAsync(conn.PlayerId, isConnected: false);
            }

            await base.OnDisconnectedAsync(exception);
        }

        public async Task<PlayerViewDto?> GetMyState()
        {
            var conn = _connections.Get(Context.ConnectionId);
            if (conn is null) return null;

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(conn.RoomCode);
            return await grain.GetPlayerViewAsync(conn.PlayerId);
        }
    }
}
