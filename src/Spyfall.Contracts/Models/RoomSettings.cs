using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Models
{
    [GenerateSerializer]
    public record RoomSettings(
        [property: Id(0)] int RoundDurationSeconds = 480, // 8 minutes
        [property: Id(1)] int VotingDurationSeconds = 30,
        [property: Id(2)] int SpyCount = 1
    );
}
