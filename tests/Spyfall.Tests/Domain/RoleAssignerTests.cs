using Spyfall.Domain.Data;
using Spyfall.Domain.Models;
using Spyfall.Domain.Services;
using Xunit;

namespace Spyfall.Tests.Domain;

public class RoleAssignerTests
{
    private readonly RoleAssigner _sut = new();

    [Fact]
    public void AssignRoles_ValidInput_AssignsSpyWithoutLocationAndCiviliansWithDistinctRoles()
    {
        var players = new[] { "p1", "p2", "p3", "p4", "p5" };

        var (location, assignments) = _sut.AssignRoles(players, DefaultLocations.All, spyCount: 1);

        Assert.Contains(location, DefaultLocations.All);
        Assert.Equal(5, assignments.Count);

        var spies = assignments.Values.Where(a => a.IsSpy).ToList();
        var civilians = assignments.Values.Where(a => !a.IsSpy).ToList();

        var spy = Assert.Single(spies);
        Assert.Null(spy.LocationName);
        Assert.Null(spy.RoleName);

        Assert.Equal(4, civilians.Count);
        Assert.All(civilians, c =>
        {
            Assert.Equal(location.Name, c.LocationName);
            Assert.Contains(c.RoleName, location.Roles);
        });

        var uniqueRoles = civilians.Select(c => c.RoleName).Distinct().Count();
        Assert.Equal(4, uniqueRoles);
    }

    [Fact]
    public void AssignRoles_MultipleSpies_AssignsRequestedSpyCount()
    {
        var players = new[] { "p1", "p2", "p3", "p4", "p5" };

        var (_, assignments) = _sut.AssignRoles(players, DefaultLocations.All, spyCount: 2);

        Assert.Equal(2, assignments.Values.Count(a => a.IsSpy));
        Assert.Equal(3, assignments.Values.Count(a => !a.IsSpy));
    }

    [Fact]
    public void AssignRoles_MoreCiviliansThanRoles_CyclesRolesCleanly()
    {
        var players = new[] { "p1", "p2", "p3", "p4", "p5" };
        var tinyLocations = new List<Location>
        {
            new("Small Boat", ["Captain", "Sailor"])
        };

        var (_, assignments) = _sut.AssignRoles(players, tinyLocations, spyCount: 1);

        var civilians = assignments.Values.Where(a => !a.IsSpy).ToList();
        Assert.Equal(4, civilians.Count);
        Assert.All(civilians, c => Assert.Contains(c.RoleName, tinyLocations[0].Roles));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AssignRoles_LessThanThreePlayers_ThrowsArgumentException(int playerCount)
    {
        var players = Enumerable.Range(1, playerCount).Select(i => $"p{i}").ToList();

        Assert.Throws<ArgumentException>(() =>
            _sut.AssignRoles(players, DefaultLocations.All, spyCount: 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    public void AssignRoles_InvalidSpyCountForThreePlayers_ThrowsArgumentException(int spyCount)
    {
        var players = new[] { "p1", "p2", "p3" };

        Assert.Throws<ArgumentException>(() =>
            _sut.AssignRoles(players, DefaultLocations.All, spyCount));
    }

    [Fact]
    public void AssignRoles_EmptyLocations_ThrowsArgumentException()
    {
        var players = new[] { "p1", "p2", "p3" };

        Assert.Throws<ArgumentException>(() =>
            _sut.AssignRoles(players, Array.Empty<Location>(), spyCount: 1));
    }
}