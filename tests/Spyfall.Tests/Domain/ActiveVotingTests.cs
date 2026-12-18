using Spyfall.Domain.Enums;
using Spyfall.Domain.Models;
using Xunit;

namespace Spyfall.Tests.Domain;

public class ActiveVotingTests
{
    [Fact]
    public void Constructor_AutomaticallyCountsAccuserVoteAsGuilty()
    {
        var voting = new ActiveVoting(accuserId: "p1", suspectId: "p2", totalPlayers: 4);

        Assert.Equal(3, voting.TotalRequiredVotes);
        Assert.Equal(1, voting.VotesFor);
        Assert.Equal(0, voting.VotesAgainst);
        Assert.True(voting.HasVoted("p1"));
        Assert.False(voting.HasVoted("p3"));
    }

    [Fact]
    public void CastVote_AllNonSuspectPlayersVoteGuilty_ReturnsGuilty()
    {
        var voting = new ActiveVoting(accuserId: "p1", suspectId: "p2", totalPlayers: 4);

        var firstVote = voting.CastVote("p3", isGuilty: true);
        var finalVote = voting.CastVote("p4", isGuilty: true);

        Assert.Equal(VotingOutcome.InProgress, firstVote);
        Assert.Equal(VotingOutcome.Guilty, finalVote);
        Assert.Equal(3, voting.VotesFor);
    }

    [Fact]
    public void CastVote_SingleNotGuiltyVote_ImmediatelyReturnsNotGuilty()
    {
        var voting = new ActiveVoting(accuserId: "p1", suspectId: "p2", totalPlayers: 4);

        var outcome = voting.CastVote("p3", isGuilty: false);

        Assert.Equal(VotingOutcome.NotGuilty, outcome);
        Assert.Equal(1, voting.VotesAgainst);
    }

    [Fact]
    public void CastVote_SuspectAttemptsToVote_ThrowsInvalidOperationException()
    {
        var voting = new ActiveVoting(accuserId: "p1", suspectId: "p2", totalPlayers: 3);

        Assert.Throws<InvalidOperationException>(() =>
            voting.CastVote("p2", isGuilty: false));
    }
}