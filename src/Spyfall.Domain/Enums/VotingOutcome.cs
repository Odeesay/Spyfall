using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Domain.Enums
{
    public enum VotingOutcome
    {
        InProgress,
        Guilty,     // All (except suspect) voted "Yes"
        NotGuilty   // At least one voted "against"
    }
}
