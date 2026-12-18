using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Domain.Models
{
    public record PlayerRoleAssignment(
        string PlayerId,
        bool IsSpy,
        string? LocationName,
        string? RoleName
    );
}
