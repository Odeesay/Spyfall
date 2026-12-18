using Spyfall.Domain.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Domain.Services
{
    public class RoleAssigner
    {
        public (Location Location, Dictionary<string, PlayerRoleAssignment> Assignments) AssignRoles(
            IReadOnlyList<string> playerIds,
            IReadOnlyList<Location> locations,
            int spyCount = 1)
        {
            if (playerIds.Count < 3)
                throw new ArgumentException("The game requires minimum 3 players.");

            if (spyCount < 1 || spyCount >= playerIds.Count)
                throw new ArgumentException("Incorect quantity of spies.");

            if (locations.Count == 0)
                throw new ArgumentException("Location list is empty.");

            var location = locations[Random.Shared.Next(locations.Count)];

            var shuffledPlayers = playerIds.OrderBy(_ => Random.Shared.Next()).ToList();
            var spyIds = shuffledPlayers.Take(spyCount).ToHashSet();

            var shuffledRoles = location.Roles.OrderBy(_ => Random.Shared.Next()).ToList();

            var assignments = new Dictionary<string, PlayerRoleAssignment>();
            var roleIndex = 0;

            foreach (var playerId in shuffledPlayers)
            {
                if (spyIds.Contains(playerId))
                {
                    assignments[playerId] = new PlayerRoleAssignment(
                        PlayerId: playerId,
                        IsSpy: true,
                        LocationName: null,
                        RoleName: null
                    );
                }
                else
                {
                    var role = shuffledRoles[roleIndex % shuffledRoles.Count];
                    roleIndex++;

                    assignments[playerId] = new PlayerRoleAssignment(
                        PlayerId: playerId,
                        IsSpy: false,
                        LocationName: location.Name,
                        RoleName: role
                    );
                }
            }

            return (location, assignments);
        }
    }
}
