using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>
    /// The picked poppy: a plain stackable item with no use yet. A poppy in seed gives its seeds and then three of these;
    /// the plant keeps one count, so the last three picks are the flowers and nothing extra needs saving.
    /// </summary>
    internal static class PoppyFlower
    {
        public const string Name = "ItemGardenPoppyFlower";
        public const int PerPlant = 3;

        private static Thing _flower;
        private static Thing _seeds;

        public static void Register(List<Thing> sources, Func<List<Thing>, string, string, Stackable> clone)
        {
            // a plain stack with no behaviour of its own, so nothing comes with the copy
            // (ItemElectronicParts is an empty subclass of Stackable, so an exact type test would reject it)
            var source = sources.Where(p => p != null && (p.GetType() == typeof(Stackable) || p is ItemElectronicParts))
                .OrderByDescending(p => p is ItemElectronicParts).FirstOrDefault();
            if (source == null)
            {
                Plugin.Log.LogError("[Gardens] No plain stackable item to copy: poppies give seeds only.");
                return;
            }
            var flower = clone(sources, source.PrefabName, Name);
            if (flower == null) return;
            flower.MaxQuantity = 20;
            flower.SetQuantity(1);
            flower.CreatedReagentMixture = new Reagents.ReagentMixture(); // nothing to recycle out of a flower
            Art.Kit(flower, sources);
            _flower = flower;
            Plugin.Log.LogInfo($"[Gardens] Registered {Name} (copied from {source.PrefabName}).");
        }

        /// <summary>Hand out flowers while three or fewer picks are left, seeds before that.</summary>
        public static void Offer(Plant plant)
        {
            if (_flower == null || plant.PrefabName != GardenPlants.Poppy || plant.FruitObject == null) return;
            if (plant.FruitObject != _flower) _seeds = plant.FruitObject;
            var left = plant.HarvestQuantity;
            var next = left > 0 && left <= PerPlant ? _flower : _seeds;
            if (next != null) plant.FruitObject = next;
        }

        public static bool Ready => _flower != null;
    }

    /// <summary>Every change of the count, from picking, loading or the network, passes through here.</summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.HarvestQuantity), MethodType.Setter)]
    internal static class PoppyPickPatch
    {
        private static void Postfix(Plant __instance) => PoppyFlower.Offer(__instance);
    }
}
