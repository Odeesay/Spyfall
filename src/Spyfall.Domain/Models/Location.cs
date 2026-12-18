using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Domain.Models
{
    public record Location(
        string Name,
        IReadOnlyList<string> Roles
    );
}
