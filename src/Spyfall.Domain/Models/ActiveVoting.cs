using System;
using System.Collections.Generic;
using System.Text;
using Spyfall.Domain.Enums;

namespace Spyfall.Domain.Models
{
    public class ActiveVoting
    {
        private readonly Dictionary<string, bool> _votes = new();

        public string AccuserId { get; }
        public string SuspectId { get; }
        public int TotalRequiredVotes { get; }

        public int VotesFor => _votes.Values.Count(v => v);
        public int VotesAgainst => _votes.Values.Count(v => !v);

        public ActiveVoting(string accuserId, string suspectId, int totalPlayers)
        {
            AccuserId = accuserId;
            SuspectId = suspectId;
            TotalRequiredVotes = totalPlayers - 1;
            _votes[accuserId] = true;
        }

        public bool HasVoted(string playerId) => _votes.ContainsKey(playerId);

        public VotingOutcome CastVote(string voterId, bool isGuilty)
        {
            if (voterId == SuspectId)
                throw new InvalidOperationException("Підозрюваний не може голосувати за себе.");

            _votes[voterId] = isGuilty;

            // According to classic spy rules: one vote "Against" instantly stops voting
            if (!isGuilty)
                return VotingOutcome.NotGuilty;

            return VotesFor >= TotalRequiredVotes
                ? VotingOutcome.Guilty
                : VotingOutcome.InProgress;
        }
    }
}
