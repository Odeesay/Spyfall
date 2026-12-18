using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Grains.Models
{
    public class PlayerState
    {
        public required string PlayerId { get; init; }
        public required string Name { get; set; }
        public bool IsHost { get; set; }
        public bool IsConnected { get; set; } = true;
        public int Score { get; set; }
        public bool HasUsedAccusation { get; set; }
    }
}
