using Spyfall.Contracts.Models;
using System;
using Orleans;
using Orleans.Concurrency;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Grains
{
    public interface IGameRoomGrain : IGrainWithStringKey
    {
        // Connection, player lifecycle
        Task<RoomActionResult> JoinAsync(string playerId, string playerName);
        Task LeaveAsync(string playerId);
        Task SetConnectionStatusAsync(string playerId, bool isConnected);

        // SignalR
        Task SubscribeAsync(IGameRoomObserver observer);
        Task UnsubscribeAsync(IGameRoomObserver observer);

        // Room control host only
        Task<RoomActionResult> UpdateSettingsAsync(string hostId, RoomSettings settings);
        Task<RoomActionResult> StartRoundAsync(string hostId);
        Task<RoomActionResult> EndRoundAsync(string hostId);

        // Game actions
        Task<RoomActionResult> AccusePlayerAsync(string accuserId, string suspectId);
        Task<RoomActionResult> CastVoteAsync(string voterId, bool isGuilty);
        Task<RoomActionResult> SpyGuessLocationAsync(string spyId, string locationName);

        // Personal state
        [ReadOnly]
        Task<PlayerViewDto> GetPlayerViewAsync(string playerId);
    }
}
