using Spyfall.Contracts.Enums;
using Spyfall.Contracts.Grains;
using Spyfall.Contracts.Models;
using Spyfall.Domain.Data;
using Spyfall.Tests.Infrastructure;
using Xunit;

namespace Spyfall.Tests.Grains;

[Collection(ClusterCollection.Name)]
public class RoundGameplayTests
{
    private readonly ClusterFixture _fixture;

    public RoundGameplayTests(ClusterFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task StartRoundAsync_EnforcesAntiCheat_HidesLocationAndRoleFromSpyOnly()
    {
        var (room, spyId, civilianIds, actualLocation) = await CreateStartedRoomAsync();

        var spyView = await room.GetPlayerViewAsync(spyId);
        Assert.Equal(GamePhase.Playing, spyView.Phase);
        Assert.True(spyView.IsSpy);
        Assert.Null(spyView.CurrentLocation);
        Assert.Null(spyView.RoleInLocation);
        Assert.Equal(DefaultLocations.All.Count, spyView.PossibleLocations.Count);

        foreach (var civId in civilianIds)
        {
            var civView = await room.GetPlayerViewAsync(civId);
            Assert.False(civView.IsSpy);
            Assert.Equal(actualLocation, civView.CurrentLocation);
            Assert.False(string.IsNullOrWhiteSpace(civView.RoleInLocation));
        }
    }

    [Fact]
    public async Task AccuseAndVoteNotGuilty_PausesAndResumesTimer_BlocksSecondAccusation()
    {
        var (room, spyId, civilianIds, _) = await CreateStartedRoomAsync();
        var accuser = civilianIds[0];
        var otherVoter = civilianIds[1];

        var accuseResult = await room.AccusePlayerAsync(accuser, spyId);
        Assert.True(accuseResult.IsSuccess);

        var votingView = await room.GetPlayerViewAsync(accuser);
        Assert.Equal(GamePhase.Voting, votingView.Phase);
        Assert.NotNull(votingView.RemainingRoundTimeMs);
        Assert.True(votingView.RemainingRoundTimeMs > 0);
        Assert.NotNull(votingView.ActiveVoting);
        Assert.Equal(spyId, votingView.ActiveVoting!.SuspectId);

        // Suspect cannot vote
        var suspectVote = await room.CastVoteAsync(spyId, isGuilty: false);
        Assert.False(suspectVote.IsSuccess);

        // Other player votes no - the game returns from pause to playing
        var voteNo = await room.CastVoteAsync(otherVoter, isGuilty: false);
        Assert.True(voteNo.IsSuccess);

        var resumedView = await room.GetPlayerViewAsync(accuser);
        Assert.Equal(GamePhase.Playing, resumedView.Phase);
        Assert.Null(resumedView.RemainingRoundTimeMs);
        Assert.NotNull(resumedView.PhaseEndsAtUtc);
        Assert.Null(resumedView.ActiveVoting);
        Assert.False(resumedView.CanAccuse);

        // One more accusion with the same player in this round is restricted
        var secondAccuse = await room.AccusePlayerAsync(accuser, spyId);
        Assert.False(secondAccuse.IsSuccess);

        // Other player still can accuse
        var otherView = await room.GetPlayerViewAsync(otherVoter);
        Assert.True(otherView.CanAccuse);
    }

    [Fact]
    public async Task CastVoteAsync_UnanimousGuiltyOnSpy_CiviliansWinAndScoreOnePointEach()
    {
        var (room, spyId, civilianIds, actualLocation) = await CreateStartedRoomAsync();

        await room.AccusePlayerAsync(civilianIds[0], spyId);
        await room.CastVoteAsync(civilianIds[1], isGuilty: true);

        var view = await room.GetPlayerViewAsync(civilianIds[0]);

        Assert.Equal(GamePhase.RoundOver, view.Phase);
        Assert.NotNull(view.LastRoundResult);
        Assert.Equal(RoundWinner.Civilians, view.LastRoundResult!.Winner);
        Assert.Equal(actualLocation, view.LastRoundResult.ActualLocation);
        Assert.Contains(spyId, view.LastRoundResult.SpyIds);

        Assert.Equal(0, view.Players.Single(p => p.PlayerId == spyId).Score);
        Assert.All(civilianIds, id =>
            Assert.Equal(1, view.Players.Single(p => p.PlayerId == id).Score));
    }

    [Fact]
    public async Task CastVoteAsync_UnanimousGuiltyOnCivilian_SpyWinsAndScoresTwoPoints()
    {
        var (room, spyId, civilianIds, _) = await CreateStartedRoomAsync();

        // civillian accuses other civillian and spy voting yes
        await room.AccusePlayerAsync(civilianIds[0], civilianIds[1]);
        await room.CastVoteAsync(spyId, isGuilty: true);

        var view = await room.GetPlayerViewAsync(spyId);

        Assert.Equal(GamePhase.RoundOver, view.Phase);
        Assert.Equal(RoundWinner.Spy, view.LastRoundResult!.Winner);
        Assert.Equal(2, view.Players.Single(p => p.PlayerId == spyId).Score);
        Assert.All(civilianIds, id =>
            Assert.Equal(0, view.Players.Single(p => p.PlayerId == id).Score));
    }

    [Fact]
    public async Task SpyGuessLocationAsync_CorrectGuessCaseInsensitive_SpyWins()
    {
        var (room, spyId, civilianIds, actualLocation) = await CreateStartedRoomAsync();

        // Civillian cannot guess the location
        var civilianAttempt = await room.SpyGuessLocationAsync(civilianIds[0], actualLocation);
        Assert.False(civilianAttempt.IsSuccess);

        var spyAttempt = await room.SpyGuessLocationAsync(spyId, actualLocation.ToLowerInvariant());
        Assert.True(spyAttempt.IsSuccess);

        var view = await room.GetPlayerViewAsync(spyId);
        Assert.Equal(GamePhase.RoundOver, view.Phase);
        Assert.Equal(RoundWinner.Spy, view.LastRoundResult!.Winner);
        Assert.Equal(2, view.Players.Single(p => p.PlayerId == spyId).Score);
    }

    [Fact]
    public async Task SpyGuessLocationAsync_WrongGuess_CiviliansWin()
    {
        var (room, spyId, civilianIds, actualLocation) = await CreateStartedRoomAsync();
        var wrongLocation = DefaultLocations.All.First(l => l.Name != actualLocation).Name;

        var result = await room.SpyGuessLocationAsync(spyId, wrongLocation);
        Assert.True(result.IsSuccess);

        var view = await room.GetPlayerViewAsync(spyId);
        Assert.Equal(GamePhase.RoundOver, view.Phase);
        Assert.Equal(RoundWinner.Civilians, view.LastRoundResult!.Winner);
        Assert.All(civilianIds, id =>
            Assert.Equal(1, view.Players.Single(p => p.PlayerId == id).Score));
    }

    [Fact]
    public async Task EndRoundAsync_CalledByHost_EndsRoundWithNoWinnerAndZeroPoints()
    {
        var (room, _, _, actualLocation) = await CreateStartedRoomAsync();

        // non host p2 cannot end the round
        var nonHostEnd = await room.EndRoundAsync("p2");
        Assert.False(nonHostEnd.IsSuccess);

        var hostEnd = await room.EndRoundAsync("p1");
        Assert.True(hostEnd.IsSuccess);

        var view = await room.GetPlayerViewAsync("p1");
        Assert.Equal(GamePhase.RoundOver, view.Phase);
        Assert.Equal(RoundWinner.None, view.LastRoundResult!.Winner);
        Assert.Equal(actualLocation, view.LastRoundResult.ActualLocation);
        Assert.All(view.Players, p => Assert.Equal(0, p.Score));
    }

    [Fact]
    public async Task VotingTimer_WhenExpiredWithoutUnanimity_AutomaticallyResumesPlaying()
    {
        var settings = new RoomSettings(RoundDurationSeconds: 60, VotingDurationSeconds: 1, SpyCount: 1);
        var (room, spyId, civilianIds, _) = await CreateStartedRoomAsync(settings);

        await room.AccusePlayerAsync(civilianIds[0], spyId);

        var resumedView = await WaitForPhaseAsync(room, "p1", GamePhase.Playing, timeoutMs: 3500);
        Assert.Equal(GamePhase.Playing, resumedView.Phase);
        Assert.Null(resumedView.ActiveVoting);
    }

    [Fact]
    public async Task RoundTimer_WhenExpired_AutomaticallyEndsRoundWithSpyVictory()
    {
        var settings = new RoomSettings(RoundDurationSeconds: 1, VotingDurationSeconds: 30, SpyCount: 1);
        var (room, spyId, _, _) = await CreateStartedRoomAsync(settings);

        var endView = await WaitForPhaseAsync(room, spyId, GamePhase.RoundOver, timeoutMs: 3500);
        Assert.Equal(GamePhase.RoundOver, endView.Phase);
        Assert.Equal(RoundWinner.Spy, endView.LastRoundResult!.Winner);
        Assert.Equal(2, endView.Players.Single(p => p.PlayerId == spyId).Score);
    }

    private async Task<(IGameRoomGrain Room, string SpyId, List<string> CivilianIds, string ActualLocation)>
        CreateStartedRoomAsync(RoomSettings? settings = null)
    {
        var room = _fixture.CreateRoom();
        var playerIds = new[] { "p1", "p2", "p3" };

        await room.JoinAsync("p1", "Alex");
        await room.JoinAsync("p2", "Bohdan");
        await room.JoinAsync("p3", "Max");

        if (settings is not null)
            await room.UpdateSettingsAsync("p1", settings);

        var startResult = await room.StartRoundAsync("p1");
        Assert.True(startResult.IsSuccess);

        var views = new Dictionary<string, PlayerViewDto>();
        foreach (var id in playerIds)
            views[id] = await room.GetPlayerViewAsync(id);

        var spyId = views.Single(kv => kv.Value.IsSpy).Key;
        var civilianIds = views.Where(kv => !kv.Value.IsSpy).Select(kv => kv.Key).ToList();
        var actualLocation = views[civilianIds[0]].CurrentLocation!;

        return (room, spyId, civilianIds, actualLocation);
    }

    private static async Task<PlayerViewDto> WaitForPhaseAsync(
        IGameRoomGrain room,
        string playerId,
        GamePhase expectedPhase,
        int timeoutMs)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs);
        PlayerViewDto lastView = await room.GetPlayerViewAsync(playerId);

        while (lastView.Phase != expectedPhase && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(50);
            lastView = await room.GetPlayerViewAsync(playerId);
        }

        return lastView;
    }
}