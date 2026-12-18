using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Models
{
    [GenerateSerializer]
    public record VotingStateDto(
        [property: Id(0)] string AccuserId,
        [property: Id(1)] string SuspectId,
        [property: Id(2)] int VotesFor,
        [property: Id(3)] int VotesAgainst,
        [property: Id(4)] int TotalRequiredVotes
    );
}
