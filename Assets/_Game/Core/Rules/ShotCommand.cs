using System;

namespace Game.Core.Rules
{
    /// <summary>
    /// A player's decision during a turn: a shot, or (when <see cref="DriveColumns"/> isn't zero) a short drive
    /// before shooting. This is the only thing that travels over the network: every machine applies the same
    /// commands to the same seeded simulation and gets the same result.
    /// </summary>
    /// <remarks>
    /// Drives share the shot's message so the two can never arrive out of order on another machine.
    /// </remarks>
    /// <remarks>
    /// Plain ints only, so the command is trivially small to serialise and can't carry float drift.
    /// </remarks>
    public readonly struct ShotCommand : IEquatable<ShotCommand>
    {
        public const int MinAngleDegrees = 0;
        public const int MaxAngleDegrees = 180;
        public const int MinPower = 0;
        public const int MaxPower = 100;

        /// <summary>Longest single drive command, in terrain columns. Holding the stick sends several.</summary>
        public const int MaxDriveColumns = 32;

        /// <summary>Which turn this command belongs to; stale or replayed commands are rejected.</summary>
        public readonly int TurnNumber;

        /// <summary>0 = fire right, 90 = straight up, 180 = fire left.</summary>
        public readonly int AngleDegrees;

        public readonly int Power;

        /// <summary>Unused until weapons exist; carried now so the network format won't need to change.</summary>
        public readonly int WeaponId;

        /// <summary>0 for a shot. Otherwise a drive: columns to move, negative = left, positive = right.</summary>
        public readonly int DriveColumns;

        public ShotCommand(int turnNumber, int angleDegrees, int power, int weaponId, int driveColumns = 0)
        {
            TurnNumber = turnNumber;
            AngleDegrees = angleDegrees;
            Power = power;
            WeaponId = weaponId;
            DriveColumns = driveColumns;
        }

        /// <summary>A drive order: angle, power and weapon are unused.</summary>
        public static ShotCommand Drive(int turnNumber, int columns) => new ShotCommand(turnNumber, 0, 0, 0, columns);

        public bool IsDrive => DriveColumns != 0;

        /// <summary>
        /// Range check only. A command arriving from the network can't be trusted to be in range, so the
        /// simulation checks this instead of clamping silently.
        /// </summary>
        public bool IsInRange => IsDrive
            ? DriveColumns >= -MaxDriveColumns && DriveColumns <= MaxDriveColumns
            : AngleDegrees >= MinAngleDegrees && AngleDegrees <= MaxAngleDegrees &&
            Power >= MinPower && Power <= MaxPower &&
            WeaponId >= 0;

        public bool Equals(ShotCommand other) =>
            TurnNumber == other.TurnNumber && AngleDegrees == other.AngleDegrees &&
            Power == other.Power && WeaponId == other.WeaponId && DriveColumns == other.DriveColumns;

        public override bool Equals(object obj) => obj is ShotCommand other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = TurnNumber;
                hash = hash * 31 + AngleDegrees;
                hash = hash * 31 + Power;
                hash = hash * 31 + WeaponId;
                hash = hash * 31 + DriveColumns;
                return hash;
            }
        }

        public override string ToString() => IsDrive
            ? $"Turn {TurnNumber}: drive {DriveColumns} columns"
            : $"Turn {TurnNumber}: angle {AngleDegrees}, power {Power}, weapon {WeaponId}";
    }
}
