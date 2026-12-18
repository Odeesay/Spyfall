using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Models
{
    [GenerateSerializer]
    public record PlayerSummaryDto(
        [property: Id(0)] string PlayerId,
        [property: Id(1)] string Name,
        [property: Id(2)] bool IsHost,
        [property: Id(3)] bool IsConnected,
        [property: Id(4)] int Score,
        [property: Id(5)] bool HasVoted
    );
}
