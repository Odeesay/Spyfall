using Spyfall.Domain.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Spyfall.Domain.Data
{
    public static class DefaultLocations
    {
        public static IReadOnlyList<Location> All { get; } =
        [
            new("Submarine", ["Captain", "Cook", "Radio Operator", "Mechanic", "Navigator", "Sonar Technician"]),
            new("Hospital", ["Surgeon", "Nurse", "Patient", "Intern", "Anesthesiologist", "Security Guard"]),
            new("Space Station", ["Commander", "Engineer", "Space Tourist", "Doctor", "Pilot", "Scientist"]),
            new("Bank", ["Manager", "Teller", "Security Guard", "Customer", "Armored Car Driver", "Loan Officer"]),
            new("Pirate Ship", ["Captain", "Boatswain", "Cook", "Cabin Boy", "Cannoneer", "Prisoner"]),
            new("Movie Studio", ["Director", "Actor", "Cameraman", "Stuntman", "Makeup Artist", "Screenwriter"]),
            new("Embassy", ["Ambassador", "Diplomat", "Security Guard", "Translator", "Tourist", "Secretary"]),
            new("Airplane", ["Pilot", "Flight Attendant", "Passenger", "Air Marshal", "Co-Pilot", "Mechanic"])
        ];
    }
}
