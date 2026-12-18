using Orleans.TestingHost;
using Spyfall.Contracts.Grains;
using Spyfall.Grains;
using Xunit;

namespace Spyfall.Tests.Infrastructure;

public sealed class ClusterFixture : IAsyncLifetime
{
    public TestCluster Cluster { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _ = typeof(GameRoomGrain).Assembly;

        var builder = new TestClusterBuilder();
        builder.Options.InitialSilosCount = 1;

        Cluster = builder.Build();
        await Cluster.DeployAsync();
    }

    public async Task DisposeAsync()
    {
        await Cluster.StopAllSilosAsync();
        Cluster.Dispose();
    }

    public IGameRoomGrain CreateRoom(string? roomCode = null)
    {
        var code = roomCode ?? Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        return Cluster.GrainFactory.GetGrain<IGameRoomGrain>(code);
    }
}