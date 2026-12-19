using Spyfall.Domain.Services;
using Xunit;

namespace Spyfall.Tests.Domain;

public class RoomSettingsValidatorTests
{
    private readonly RoomSettingsValidator _sut = new();

    [Fact]
    public void ValidateLobbySettings_ValidSettingsEvenWithSinglePlayerInLobby_ReturnsNull()
    {
        var error = _sut.ValidateLobbySettings(
            roundDurationSeconds: 600,
            votingDurationSeconds: 45,
            spyCount: 2,
            maxPlayers: 8,
            accusationsPerPlayer: 2,
            currentPlayersCount: 1);

        Assert.Null(error);
    }

    [Theory]
    [InlineData(59, 30, 1, 8, 1, 1)]   // Round too short
    [InlineData(1201, 30, 1, 8, 1, 1)] // Round too long
    [InlineData(480, 9, 1, 8, 1, 1)]   // Voting too short
    [InlineData(480, 121, 1, 8, 1, 1)] // Voting too long
    [InlineData(480, 30, 0, 8, 1, 1)]  // 0 spies
    [InlineData(480, 30, 4, 10, 1, 1)] // Too many spies
    [InlineData(480, 30, 2, 4, 1, 1)]  // 2 spies require MaxPlayers >= 5
    [InlineData(480, 30, 1, 4, 1, 5)]  // MaxPlayers < currentPlayersCount
    [InlineData(480, 30, 1, 8, 0, 1)]  // 0 accusations
    public void ValidateLobbySettings_InvalidValues_ReturnsErrorMessage(
        int roundSec, int voteSec, int spies, int maxPlayers, int accusations, int currentPlayers)
    {
        var error = _sut.ValidateLobbySettings(roundSec, voteSec, spies, maxPlayers, accusations, currentPlayers);

        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData(4, 2, false)]
    [InlineData(5, 2, true)]
    [InlineData(6, 3, false)]
    [InlineData(7, 3, true)]
    public void ValidateRoundStart_EnforcesCiviliansOutnumberSpies(int playersCount, int spyCount, bool expectedValid)
    {
        var error = _sut.ValidateRoundStart(playersCount, spyCount);

        Assert.Equal(expectedValid, error is null);
    }
}