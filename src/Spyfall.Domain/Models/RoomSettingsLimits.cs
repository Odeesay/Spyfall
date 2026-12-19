using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Domain.Models
{
    public class RoomSettingsLimits
    {
        public int MinRoundDurationSeconds { get; set; } = 60;
        public int MaxRoundDurationSeconds { get; set; } = 1200;

        public int MinVotingDurationSeconds { get; set; } = 10;
        public int MaxVotingDurationSeconds { get; set; } = 120;

        public int MinSpyCount { get; set; } = 1;
        public int MaxSpyCount { get; set; } = 3;

        public int MinPlayers { get; set; } = 3;
        public int MaxPlayers { get; set; } = 12;

        public int MinAccusationsPerPlayer { get; set; } = 1;
        public int MaxAccusationsPerPlayer { get; set; } = 3;
    }
}
