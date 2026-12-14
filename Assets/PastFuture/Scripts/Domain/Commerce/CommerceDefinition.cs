using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Commerce
{
    /// <summary>One item the shop sells (ADR-606). The item is an actual item of the world from the start.</summary>
    public sealed class ProductDefinition
    {
        public ProductDefinition(EntityId item, string name, ItemMass mass, long price)
        {
            if (!item.IsValid || string.IsNullOrEmpty(name) || mass.Grams <= 0 || price <= 0)
                throw new ArgumentException("A product needs an item, a name, a mass and a positive price.");
            Item = item; Name = name; Mass = mass; Price = price;
        }
        public EntityId Item { get; }
        public string Name { get; }
        public ItemMass Mass { get; }
        public long Price { get; }
    }

    /// <summary>
    /// Immutable definition of a loop's one test shop (ADR-606): its keeper (an NPC, attending only while doing the post
    /// step of its routine), the one job and the products. Money is whole won. Every value is content, not a game rule.
    /// </summary>
    public sealed class CommerceDefinition
    {
        public CommerceDefinition(EntityId keeper, int postStep, WorldPosition workplace, float workRadius, float reach,
            GameDuration workDuration, long wage, long openingPlayerBalance, long openingShopBalance, IEnumerable<ProductDefinition> products)
        {
            if (!keeper.IsValid || postStep < 0 || !(workRadius > 0) || !(reach > 0) || workDuration == GameDuration.Zero
                || wage <= 0 || openingPlayerBalance < 0 || openingShopBalance < 0)
                throw new ArgumentException("Invalid shop definition.");
            var list = new List<ProductDefinition>(products ?? Array.Empty<ProductDefinition>());
            var items = new HashSet<EntityId>();
            foreach (var product in list)
                if (product == null || !items.Add(product.Item)) throw new ArgumentException("Products must be distinct items.", nameof(products));
            list.Sort((a, b) => a.Item.CompareTo(b.Item));
            Keeper = keeper; PostStep = postStep; Workplace = workplace; WorkRadius = workRadius; Reach = reach;
            WorkDuration = workDuration; Wage = wage; OpeningPlayerBalance = openingPlayerBalance;
            OpeningShopBalance = openingShopBalance; Products = list.AsReadOnly();
        }
        public EntityId Keeper { get; }
        public int PostStep { get; }
        public WorldPosition Workplace { get; }
        public float WorkRadius { get; }
        public float Reach { get; }
        public GameDuration WorkDuration { get; }
        public long Wage { get; }
        public long OpeningPlayerBalance { get; }
        public long OpeningShopBalance { get; }
        public IReadOnlyList<ProductDefinition> Products { get; }

        public ProductDefinition FindProduct(EntityId item)
        {
            foreach (var product in Products) if (product.Item == item) return product;
            return null;
        }
    }
}
