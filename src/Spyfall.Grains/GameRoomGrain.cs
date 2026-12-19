using Microsoft.Extensions.Options;
using Orleans;
using Spyfall.Contracts.Enums;
using Spyfall.Contracts.Grains;
using Spyfall.Contracts.Models;
using Spyfall.Domain.Data;
using Spyfall.Domain.Enums;
using Spyfall.Domain.Models;
using Spyfall.Domain.Services;
using Spyfall.Grains.Models;

namespace Spyfall.Grains;

public class GameRoomGrain : Grain, IGameRoomGrain
{
    private readonly RoleAssigner _roleAssigner = new();
    private readonly RoomSettingsValidator _settingsValidator;
    private readonly Dictionary<string, PlayerState> _players = new();
    private readonly HashSet<IGameRoomObserver> _observers = new();

    private RoomSettings _settings = new();
    private GamePhase _phase = GamePhase.Lobby;

    // Active round state
    private Location? _currentLocation;
    private Dictionary<string, PlayerRoleAssignment> _assignments = new();
    private ActiveVoting? _activeVoting;
    private RoundResultDto? _lastRoundResult;

    // Phase timer and pause
    private IGrainTimer? _phaseTimer;
    private DateTimeOffset? _phaseEndsAtUtc;
    private TimeSpan? _pausedRemainingRoundTime;

    public GameRoomGrain(IOptions<RoomSettingsLimits> limits)
    {
        _settingsValidator = new RoomSettingsValidator(limits.Value);
    }
    public async Task<RoomActionResult> JoinAsync(string playerId, string playerName)
    {
        if (string.IsNullOrWhiteSpace(playerName))
            return RoomActionResult.Fail("Player name cannot be empty.");

        if (_players.TryGetValue(playerId, out var existing))
        {
            existing.Name = playerName.Trim();
            existing.IsConnected = true;
            await NotifyStateChangedAsync();
            return RoomActionResult.Ok();
        }

        if (_phase != GamePhase.Lobby && _phase != GamePhase.RoundOver)
            return RoomActionResult.Fail("Cannot join during an active round.");

        if (_players.Count >= _settings.MaxPlayers)
            return RoomActionResult.Fail("The room is full.");

        _players[playerId] = new PlayerState
        {
            PlayerId = playerId,
            Name = playerName.Trim(),
            IsHost = _players.Count == 0
        };

        await NotifyStateChangedAsync();
        return RoomActionResult.Ok();
    }

    public async Task LeaveAsync(string playerId)
    {
        if (!_players.Remove(playerId, out var removed))
            return;

        if (_players.Count == 0 || _players.Values.All(p => !p.IsConnected))
        {
            ResetAndDeactivateRoom();
            return;
        }

        if (removed.IsHost)
        {
            var nextHost = _players.Values.FirstOrDefault(p => p.IsConnected)
                           ?? _players.Values.First();
            nextHost.IsHost = true;
        }

        await NotifyStateChangedAsync();
    }

    public async Task SetConnectionStatusAsync(string playerId, bool isConnected)
    {
        if (!_players.TryGetValue(playerId, out var player))
            return;

        player.IsConnected = isConnected;

        if (_players.Values.All(p => !p.IsConnected))
        {
            ResetAndDeactivateRoom();
            return;
        }

        await NotifyStateChangedAsync();
    }

    public async Task<RoomActionResult> EndRoundAsync(string hostId)
    {
        if (!IsHost(hostId))
            return RoomActionResult.Fail("Only the host can end the round.");

        if (_phase is not (GamePhase.Playing or GamePhase.Voting))
            return RoomActionResult.Fail("There is no active round to end.");

        await EndRoundAsync(RoundWinner.None, "The round was ended early by the host.");
        return RoomActionResult.Ok();
    }

    private void ResetAndDeactivateRoom()
    {
        StopPhaseTimer();
        _players.Clear();
        _observers.Clear();
        _assignments.Clear();
        _currentLocation = null;
        _activeVoting = null;
        _lastRoundResult = null;
        _pausedRemainingRoundTime = null;
        _phase = GamePhase.Lobby;
        _settings = new();

        this.DeactivateOnIdle();
    }

    public Task SubscribeAsync(IGameRoomObserver observer)
    {
        _observers.Add(observer);
        return Task.CompletedTask;
    }

    public Task UnsubscribeAsync(IGameRoomObserver observer)
    {
        _observers.Remove(observer);
        return Task.CompletedTask;
    }

    public async Task<RoomActionResult> UpdateSettingsAsync(string hostId, RoomSettings settings)
    {
        if (!IsHost(hostId))
            return RoomActionResult.Fail("Only the host can change the settings.");

        if (_phase != GamePhase.Lobby && _phase != GamePhase.RoundOver)
            return RoomActionResult.Fail("Settings can only be modified in the lobby.");

        if (settings is null)
            return RoomActionResult.Fail("Settings cannot be null.");

        var validationError = _settingsValidator.ValidateLobbySettings(
            settings.RoundDurationSeconds,
            settings.VotingDurationSeconds,
            settings.SpyCount,
            settings.MaxPlayers,
            settings.AccusationsPerPlayer,
            _players.Count);

        if (validationError is not null)
            return RoomActionResult.Fail(validationError);

        _settings = settings;
        await NotifyStateChangedAsync();
        return RoomActionResult.Ok();
    }

    public async Task<RoomActionResult> StartRoundAsync(string hostId)
    {
        if (!IsHost(hostId))
            return RoomActionResult.Fail("Only the host can start the round.");

        if (_phase is GamePhase.Playing or GamePhase.Voting)
            return RoomActionResult.Fail("A round is already in progress. End it first.");

        var startError = _settingsValidator.ValidateRoundStart(_players.Count, _settings.SpyCount);
        if (startError is not null)
            return RoomActionResult.Fail(startError);

        var (location, assignments) = _roleAssigner.AssignRoles(
            _players.Keys.ToList(),
            DefaultLocations.All,
            _settings.SpyCount);

        _currentLocation = location;
        _assignments = assignments;
        _activeVoting = null;
        _lastRoundResult = null;
        _pausedRemainingRoundTime = null;

        foreach (var player in _players.Values)
            player.AccusationsUsed = 0;

        _phase = GamePhase.Playing;
        StartPhaseTimer(TimeSpan.FromSeconds(_settings.RoundDurationSeconds));

        await NotifyStateChangedAsync();
        return RoomActionResult.Ok();
    }

    public async Task<RoomActionResult> AccusePlayerAsync(string accuserId, string suspectId)
    {
        if (_phase != GamePhase.Playing)
            return RoomActionResult.Fail("You can only accuse a player during the playing phase.");

        if (!_players.TryGetValue(accuserId, out var accuser) || !_players.ContainsKey(suspectId))
            return RoomActionResult.Fail("Player not found.");

        if (accuserId == suspectId)
            return RoomActionResult.Fail("You cannot accuse yourself.");

        if (accuser.AccusationsUsed >= _settings.AccusationsPerPlayer)
            return RoomActionResult.Fail("You have already used all your accusations in this round.");

        var remaining = _phaseEndsAtUtc.HasValue
            ? _phaseEndsAtUtc.Value - DateTimeOffset.UtcNow
            : TimeSpan.Zero;
        _pausedRemainingRoundTime = remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;

        accuser.AccusationsUsed++;
        _activeVoting = new ActiveVoting(accuserId, suspectId, _players.Count);
        _phase = GamePhase.Voting;

        StartPhaseTimer(TimeSpan.FromSeconds(_settings.VotingDurationSeconds));
        await NotifyStateChangedAsync();
        return RoomActionResult.Ok();
    }

    public async Task<RoomActionResult> CastVoteAsync(string voterId, bool isGuilty)
    {
        if (_phase != GamePhase.Voting || _activeVoting is null)
            return RoomActionResult.Fail("There is no active vote right now.");

        if (!_players.ContainsKey(voterId))
            return RoomActionResult.Fail("Player not found.");

        if (voterId == _activeVoting.SuspectId)
            return RoomActionResult.Fail("The suspect cannot vote.");

        var outcome = _activeVoting.CastVote(voterId, isGuilty);

        if (outcome == VotingOutcome.Guilty)
        {
            var suspectIsSpy = _assignments[_activeVoting.SuspectId].IsSpy;
            var winner = suspectIsSpy ? RoundWinner.Civilians : RoundWinner.Spy;
            var reason = suspectIsSpy
                ? "Civilians caught the spy!"
                : "Civilians accused the wrong player!";

            await EndRoundAsync(winner, reason);
        }
        else if (outcome == VotingOutcome.NotGuilty)
        {
            // Return to playing phase and resume timer from pause
            ResumePlayingPhase();
            await NotifyStateChangedAsync();
        }
        else
        {
            await NotifyStateChangedAsync();
        }

        return RoomActionResult.Ok();
    }

    public async Task<RoomActionResult> SpyGuessLocationAsync(string spyId, string locationName)
    {
        if (_phase != GamePhase.Playing && _phase != GamePhase.Voting)
            return RoomActionResult.Fail("Cannot guess the location right now.");

        if (!_assignments.TryGetValue(spyId, out var assignment) || !assignment.IsSpy)
            return RoomActionResult.Fail("Only the spy can guess the location.");

        var isCorrect = string.Equals(_currentLocation?.Name, locationName, StringComparison.OrdinalIgnoreCase);
        var winner = isCorrect ? RoundWinner.Spy : RoundWinner.Civilians;
        var reason = isCorrect
            ? $"The spy correctly guessed the location: {_currentLocation?.Name}!"
            : $"The spy guessed wrong ({locationName}).";

        await EndRoundAsync(winner, reason, locationName);
        return RoomActionResult.Ok();
    }

    public Task<PlayerViewDto> GetPlayerViewAsync(string playerId)
    {
        _assignments.TryGetValue(playerId, out var assignment);
        var isSpy = assignment?.IsSpy ?? false;

        var votingDto = _activeVoting is null
            ? null
            : new VotingStateDto(
                _activeVoting.AccuserId,
                _activeVoting.SuspectId,
                _activeVoting.VotesFor,
                _activeVoting.VotesAgainst,
                _activeVoting.TotalRequiredVotes);

        var playersDto = _players.Values
            .Select(p => new PlayerSummaryDto(
                p.PlayerId,
                p.Name,
                p.IsHost,
                p.IsConnected,
                p.Score,
                _activeVoting?.HasVoted(p.PlayerId) ?? false))
            .ToList();

        var canAccuse = _phase == GamePhase.Playing
            && _players.TryGetValue(playerId, out var me)
            && me.AccusationsUsed < _settings.AccusationsPerPlayer;

        var view = new PlayerViewDto(
            RoomCode: this.GetPrimaryKeyString(),
            Phase: _phase,
            Settings: _settings,
            IsSpy: isSpy,
            CurrentLocation: isSpy ? null : assignment?.LocationName,
            RoleInLocation: isSpy ? null : assignment?.RoleName,
            PossibleLocations: DefaultLocations.All.Select(l => l.Name).ToList(),
            PhaseEndsAtUtc: _phaseEndsAtUtc,
            RemainingRoundTimeMs: _pausedRemainingRoundTime is not null
                ? (long)_pausedRemainingRoundTime.Value.TotalMilliseconds
                : null,
            CanAccuse: canAccuse,
            ActiveVoting: votingDto,
            LastRoundResult: _lastRoundResult,
            Players: playersDto);

        return Task.FromResult(view);
    }

    private void StartPhaseTimer(TimeSpan duration)
    {
        StopPhaseTimer();
        _phaseEndsAtUtc = DateTimeOffset.UtcNow.Add(duration);
        _phaseTimer = this.RegisterGrainTimer(
            OnPhaseTimeoutAsync,
            duration,
            Timeout.InfiniteTimeSpan);
    }

    private void StopPhaseTimer()
    {
        _phaseTimer?.Dispose();
        _phaseTimer = null;
        _phaseEndsAtUtc = null;
    }

    private void ResumePlayingPhase()
    {
        _activeVoting = null;
        _phase = GamePhase.Playing;
        var resumeTime = _pausedRemainingRoundTime ?? TimeSpan.FromSeconds(30);
        _pausedRemainingRoundTime = null;
        StartPhaseTimer(resumeTime);
    }

    private async Task OnPhaseTimeoutAsync(CancellationToken ct)
    {
        StopPhaseTimer();

        if (_phase == GamePhase.Voting)
        {
            ResumePlayingPhase();
            await NotifyStateChangedAsync();
        }
        else if (_phase == GamePhase.Playing)
        {
            await EndRoundAsync(RoundWinner.Spy, "Time is up! The spy remained undetected.");
        }
    }

    private async Task EndRoundAsync(RoundWinner winner, string reason, string? spyGuessedLocation = null)
    {
        StopPhaseTimer();
        _activeVoting = null;
        _pausedRemainingRoundTime = null;
        _phase = GamePhase.RoundOver;

        var spyIds = _assignments.Values.Where(a => a.IsSpy).Select(a => a.PlayerId).ToList();

        // Award points
        foreach (var (playerId, assignment) in _assignments)
        {
            if (!_players.TryGetValue(playerId, out var player)) continue;

            if (winner == RoundWinner.Spy && assignment.IsSpy)
                player.Score += 2;
            else if (winner == RoundWinner.Civilians && !assignment.IsSpy)
                player.Score += 1;
        }

        _lastRoundResult = new RoundResultDto(
            Winner: winner,
            Reason: reason,
            ActualLocation: _currentLocation?.Name ?? string.Empty,
            SpyIds: spyIds,
            SpyGuessedLocation: spyGuessedLocation);

        await NotifyStateChangedAsync();
    }

    private async Task NotifyStateChangedAsync()
    {
        var roomCode = this.GetPrimaryKeyString();
        var deadObservers = new List<IGameRoomObserver>();

        foreach (var observer in _observers)
        {
            try
            {
                await observer.OnStateChangedAsync(roomCode);
            }
            catch
            {
                deadObservers.Add(observer);
            }
        }

        foreach (var dead in deadObservers)
            _observers.Remove(dead);
    }

    private bool IsHost(string playerId) =>
        _players.TryGetValue(playerId, out var player) && player.IsHost;
}