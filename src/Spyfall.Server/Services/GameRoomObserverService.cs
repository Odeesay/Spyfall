using Microsoft.AspNetCore.SignalR;
using Spyfall.Contracts.Grains;
using Spyfall.Server.Hubs;

namespace Spyfall.Server.Services
{
    public class GameRoomObserverService : IGameRoomObserver
    {
        private readonly IGrainFactory _grainFactory;
        private readonly IHubContext<SpyfallHub> _hubContext;
        private readonly ConnectionTracker _connections;
        private IGameRoomObserver? _observerReference;

        public GameRoomObserverService(
            IGrainFactory grainFactory,
            IHubContext<SpyfallHub> hubContext,
            ConnectionTracker connections)
        {
            _grainFactory = grainFactory;
            _hubContext = hubContext;
            _connections = connections;
        }

        public IGameRoomObserver GetReference()
        {
            return _observerReference ??= _grainFactory.CreateObjectReference<IGameRoomObserver>(this);
        }

        public async Task OnStateChangedAsync(string roomCode)
        {
            var roomConnections = _connections.GetByRoom(roomCode);
            if (roomConnections.Count == 0)
                return;

            var grain = _grainFactory.GetGrain<IGameRoomGrain>(roomCode);

            // Every player gets his own anti-cheat projection
            var tasks = roomConnections.Select(async conn =>
            {
                var view = await grain.GetPlayerViewAsync(conn.PlayerId);
                await _hubContext.Clients
                    .Client(conn.ConnectionId)
                    .SendAsync("RoomStateUpdated", view);
            });

            await Task.WhenAll(tasks);
        }
    }
}
