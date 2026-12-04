namespace PastFuture.Domain.Entities
{
    public enum EntityIdRange
    {
        None = 0,

        /// <summary>Fixed people, facilities and objects whose ID is set by content (16-2).</summary>
        ContentFixed = 1,

        /// <summary>Fixed IDs of generated test scenes and fixtures (ADR-573). Never content.</summary>
        TestFixture = 2,

        /// <summary>Entities created during a loop, handed out by that loop's <c>IdAllocator</c> (16-2).</summary>
        Dynamic = 3,
    }

    /// <summary>
    /// Numeric bands of <see cref="EntityId"/> (ADR-018 title "고정/동적 Entity ID 범위", values from ADR-577).
    /// A dynamic ID is unique only within its loop; across loops the same value may name a different
    /// entity, so references that outlive a loop use <see cref="LoopEntityRef"/>.
    /// </summary>
    public static class EntityIdRanges
    {
        public const long ContentFixedMin = 1;
        public const long ContentFixedMax = 899_999;
        public const long TestFixtureMin = 900_000;
        public const long TestFixtureMax = 999_999;
        public const long DynamicMin = 1_000_000;

        public static EntityIdRange Classify(EntityId id)
        {
            if (!id.IsValid)
            {
                return EntityIdRange.None;
            }

            if (id.Value <= ContentFixedMax)
            {
                return EntityIdRange.ContentFixed;
            }

            return id.Value <= TestFixtureMax ? EntityIdRange.TestFixture : EntityIdRange.Dynamic;
        }
    }
}
