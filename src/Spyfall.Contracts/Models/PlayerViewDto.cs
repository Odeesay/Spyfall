using Spyfall.Contracts.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Models
{
    // Anti-Cheat projection
    [GenerateSerializer]
    public record PlayerViewDto(
        [property: Id(0)] string RoomCode,
        [property: Id(1)] GamePhase Phase,
        [property: Id(2)] RoomSettings Settings,
        [property: Id(3)] bool IsSpy,
        [property: Id(4)] string? CurrentLocation,
        [property: Id(5)] string? RoleInLocation,            
        [property: Id(6)] IReadOnlyList<string> PossibleLocations,
        [property: Id(7)] DateTimeOffset? PhaseEndsAtUtc,    
        [property: Id(8)] long? RemainingRoundTimeMs,        
        [property: Id(9)] bool CanAccuse,
        [property: Id(10)] VotingStateDto? ActiveVoting,
        [property: Id(11)] RoundResultDto? LastRoundResult,
        [property: Id(12)] IReadOnlyList<PlayerSummaryDto> Players
    );
}
