using System.Collections.Concurrent;

namespace Spyfall.Server.Services
{
    public record PlayerConnection(string ConnectionId, string RoomCode, string PlayerId);

    public class ConnectionTracker
    {
        private readonly ConcurrentDictionary<string, PlayerConnection> _connections = new();

        public void AddOrUpdate(string connectionId, string roomCode, string playerId)
        {
            _connections[connectionId] = new PlayerConnection(connectionId, roomCode, playerId);
        }

        public PlayerConnection? Get(string connectionId)
        {
            return _connections.TryGetValue(connectionId, out var conn) ? conn : null;
        }

        public PlayerConnection? Remove(string connectionId)
        {
            return _connections.TryRemove(connectionId, out var conn) ? conn : null;
        }

        public IReadOnlyList<PlayerConnection> GetByRoom(string roomCode)
        {
            return _connections.Values
                .Where(c => c.RoomCode == roomCode)
                .ToList();
        }
    }
}
