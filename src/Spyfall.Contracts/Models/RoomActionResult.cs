using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Contracts.Models
{
    [GenerateSerializer]
    public record RoomActionResult(
        [property: Id(0)] bool IsSuccess,
        [property: Id(1)] string? ErrorMessage = null
    )
    {
        public static RoomActionResult Ok() => new(true);
        public static RoomActionResult Fail(string error) => new(false, error);
    }
}
