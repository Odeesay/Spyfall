using System.Threading.Channels;
using Spyfall.Contracts.Grains;

namespace Spyfall.Tests.Infrastructure;

public sealed class TestRoomObserver : IGameRoomObserver
{
    private readonly Channel<string> _notifications = Channel.CreateUnbounded<string>();

    public Task OnStateChangedAsync(string roomCode)
    {
        _notifications.Writer.TryWrite(roomCode);
        return Task.CompletedTask;
    }

    public async Task<string> WaitForNotificationAsync(int timeoutMs = 2000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        return await _notifications.Reader.ReadAsync(cts.Token);
    }
}