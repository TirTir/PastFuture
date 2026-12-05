using System;

namespace PastFuture.Domain.Items
{
    /// <summary>
    /// Mass of an item in whole grams (ADR-583). Whole grams so that the Domain compares and stores masses exactly; the
    /// physics engine's float kilograms are converted once, when the item is declared. GDD 5.1 names weight as a limit of
    /// AB_009; the item's mass is a property of the item, not of the scene that shows it.
    /// </summary>
    public readonly struct ItemMass : IEquatable<ItemMass>, IComparable<ItemMass>
    {
        public ItemMass(long grams)
        {
            if (grams <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(grams), grams, "Mass must be positive.");
            }

            Grams = grams;
        }

        public long Grams { get; }

        public double Kilograms => Grams / 1000.0;

        /// <summary>Rounds to the nearest gram (at least 1 g).</summary>
        public static ItemMass FromKilograms(double kilograms)
        {
            if (double.IsNaN(kilograms) || double.IsInfinity(kilograms) || kilograms <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(kilograms), kilograms, "Mass must be a positive finite number.");
            }

            var grams = Math.Round(kilograms * 1000.0, MidpointRounding.AwayFromZero);
            if (grams > long.MaxValue / 2)
            {
                throw new ArgumentOutOfRangeException(nameof(kilograms), kilograms, "Mass is too large.");
            }

            return new ItemMass(Math.Max(1L, (long)grams));
        }

        public bool Equals(ItemMass other) => Grams == other.Grams;

        public override bool Equals(object obj) => obj is ItemMass other && Equals(other);

        public override int GetHashCode() => Grams.GetHashCode();

        public int CompareTo(ItemMass other) => Grams.CompareTo(other.Grams);

        public static bool operator ==(ItemMass left, ItemMass right) => left.Equals(right);

        public static bool operator !=(ItemMass left, ItemMass right) => !left.Equals(right);

        public static bool operator >(ItemMass left, ItemMass right) => left.Grams > right.Grams;

        public static bool operator <(ItemMass left, ItemMass right) => left.Grams < right.Grams;

        public override string ToString() => $"{Kilograms:0.###} kg";
    }
}
