using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Enums
{
    public enum GamePhase
    {
        Lobby = 0,
        Playing = 1,
        Voting = 2,       
        FinalVoting = 3,  
        RoundOver = 4
    }
}
