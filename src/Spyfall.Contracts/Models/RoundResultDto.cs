using Spyfall.Contracts.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Models
{
    [GenerateSerializer]
    public record RoundResultDto(
        [property: Id(0)] RoundWinner Winner,
        [property: Id(1)] string Reason,
        [property: Id(2)] string ActualLocation,
        [property: Id(3)] IReadOnlyList<string> SpyIds,
        [property: Id(4)] string? SpyGuessedLocation = null
    );
}
