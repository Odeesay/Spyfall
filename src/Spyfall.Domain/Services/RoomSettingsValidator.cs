using Spyfall.Domain.Models;

namespace Spyfall.Domain.Services;

public class RoomSettingsValidator
{
    private readonly RoomSettingsLimits _limits;

    public RoomSettingsValidator(RoomSettingsLimits? limits = null)
    {
        _limits = limits ?? new RoomSettingsLimits();
    }

    public string? ValidateLobbySettings(
        int roundDurationSeconds,
        int votingDurationSeconds,
        int spyCount,
        int maxPlayers,
        int accusationsPerPlayer,
        int currentPlayersCount)
    {
        if (roundDurationSeconds < _limits.MinRoundDurationSeconds ||
            roundDurationSeconds > _limits.MaxRoundDurationSeconds)
        {
            return $"Round duration must be between {_limits.MinRoundDurationSeconds} and {_limits.MaxRoundDurationSeconds} seconds.";
        }

        if (votingDurationSeconds < _limits.MinVotingDurationSeconds ||
            votingDurationSeconds > _limits.MaxVotingDurationSeconds)
        {
            return $"Voting duration must be between {_limits.MinVotingDurationSeconds} and {_limits.MaxVotingDurationSeconds} seconds.";
        }

        if (maxPlayers < _limits.MinPlayers || maxPlayers > _limits.MaxPlayers)
        {
            return $"Max players must be between {_limits.MinPlayers} and {_limits.MaxPlayers}.";
        }

        if (maxPlayers < currentPlayersCount)
        {
            return $"Max players ({maxPlayers}) cannot be less than the current players in the room ({currentPlayersCount}).";
        }

        if (spyCount < _limits.MinSpyCount || spyCount > _limits.MaxSpyCount)
        {
            return $"Spy count must be between {_limits.MinSpyCount} and {_limits.MaxSpyCount}.";
        }

        var minPlayersForSpies = GetMinPlayersForSpyCount(spyCount);
        if (maxPlayers < minPlayersForSpies)
        {
            return $"{spyCount} spies require MaxPlayers to be at least {minPlayersForSpies} so civilians outnumber spies.";
        }

        if (accusationsPerPlayer < _limits.MinAccusationsPerPlayer ||
            accusationsPerPlayer > _limits.MaxAccusationsPerPlayer)
        {
            return $"Accusations per player must be between {_limits.MinAccusationsPerPlayer} and {_limits.MaxAccusationsPerPlayer}.";
        }

        return null;
    }

    public string? ValidateRoundStart(int currentPlayersCount, int spyCount)
    {
        if (currentPlayersCount < _limits.MinPlayers)
        {
            return $"The game requires at least {_limits.MinPlayers} players.";
        }

        var minPlayersForSpies = GetMinPlayersForSpyCount(spyCount);
        if (currentPlayersCount < minPlayersForSpies)
        {
            return $"At least {minPlayersForSpies} players are required to start a round with {spyCount} spies.";
        }

        return null;
    }

    public static int GetMinPlayersForSpyCount(int spyCount) => (spyCount * 2) + 1;
}