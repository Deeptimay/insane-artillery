using System.Collections.Generic;
using Game.Platform;

namespace Game.Presentation.App
{
    /// <summary>
    /// Decides which device each local human player uses.
    /// </summary>
    /// <remarks>
    /// Rules, in order:
    ///  - One human (the rest CPU or online): any device works, so nobody has to think about it.
    ///  - Several humans: each gets the next device in order (Controller 1, Controller 2, ..., then the
    ///    keyboard), so a controller only works on its own player's turn.
    ///  - More humans than devices: the leftover players share, i.e. any device plays their turn.
    /// </remarks>
    public static class ControllerAssignment
    {
        public const string SharedName = "any controller";

        /// <param name="shareControllers">The players chose to pass one controller around.</param>
        /// <returns>One entry per seat; null for seats that aren't local humans.</returns>
        public static SeatInput[] Assign(IReadOnlyList<SeatKind> seats, IPlayerInputs inputs, bool shareControllers = false)
        {
            var result = new SeatInput[seats.Count];
            var humans = new List<int>();
            for (int seat = 0; seat < seats.Count; seat++)
                if (seats[seat] == SeatKind.LocalHuman) humans.Add(seat);

            bool shareEverything = shareControllers || humans.Count <= 1 || inputs.DeviceCount < 2;
            for (int i = 0; i < humans.Count; i++)
            {
                int seat = humans[i];
                result[seat] = shareEverything || i >= inputs.DeviceCount
                    ? new SeatInput(inputs.Shared, inputs.SharedFeedback, SharedName, isShared: true)
                    : new SeatInput(inputs.GetSource(i), inputs.GetFeedback(i), inputs.GetName(i), isShared: false);
            }

            return result;
        }
    }
}
