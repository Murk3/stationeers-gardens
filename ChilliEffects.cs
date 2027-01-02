using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// What a chilli's heat does (all numbers are DRAFTS for the user to set): the heat is shown on the picked fruit's tooltip, eating it raises
    /// the eater's mood by its heat, and a hot one (heat above a half) makes the eater thirstier for a while, the hotter the thirstier.
    /// </summary>
    internal static class ChilliEffects
    {
        internal const float MoodAtFullHeat = 0.6f;   // mood added, per unit eaten, by a chilli of heat 1
        internal const float ThirstFrom = 0.5f;       // the heat above which a chilli makes the eater thirsty
        internal const float ThirstMostExtra = 1f;    // the extra thirst, as a share of the normal, at heat 1 (1 = doubled)
        internal const float ThirstSeconds = 300f;    // how long it lasts

        /// <summary>The fruit's look from its genes, or null if it is not one of our chillies.</summary>
        internal static ChilliLook? LookOf(object thing)
        {
            var plant = thing as Plant;
            if (plant == null || plant.PrefabName != GardenPlants.Chilli || plant.Genes == null) return null;
            return ChilliColours.From(RoseColour.Values(plant.Genes));
        }

        // Each eater's extra thirst and when it ends, by reference id. The drain runs on the game's life tick, which may be off the main thread.
        private static readonly ConcurrentDictionary<long, (float Extra, long Until)> Burning = new ConcurrentDictionary<long, (float, long)>();
        private static long Now => Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1000);

        private static readonly System.Reflection.MethodInfo SetGenes = AccessTools.PropertySetter(typeof(Plant), nameof(Plant.Genes));

        /// <summary>
        /// The game makes each harvested fruit a mutated copy of its plant's genes, so a fruit near one of the colour steps could differ from the bush it
        /// grew on. A chilli fruit is given its plant's genes exactly; the seeds still mutate, which is how the line is bred.
        /// </summary>
        [HarmonyPatch(typeof(Plant), "InheritTraits")]
        private static class FruitKeepsGenes
        {
            private static void Postfix(Plant __instance, Plant parentPlant)
            {
                if (__instance == null || parentPlant == null || __instance.PrefabName != GardenPlants.Chilli || parentPlant.PrefabName != GardenPlants.Chilli) return;
                var genes = parentPlant.Genes;
                if (genes != null && SetGenes != null) SetGenes.Invoke(__instance, new object[] { genes.Copy() });
            }
        }

        /// <summary>
        /// A harvested fruit is made in the hand or slot first and given its genes after, so the slot's picture was drawn from a gene-less fruit (the
        /// painted red). The slot is drawn again once the harvest, with its genes and any merge into a stack, is done.
        /// </summary>
        [HarmonyPatch(typeof(Plant), "HarvestPlant")]
        private static class HarvestRefresh
        {
            private static void Postfix(Plant __instance, Slot sourceSlot)
            {
                if (__instance == null || __instance.PrefabName != GardenPlants.Chilli || sourceSlot == null) return;
                sourceSlot.RefreshSlotDisplay();
            }
        }

        [HarmonyPatch(typeof(Human), nameof(Human.OnConsumeFood))]
        private static class Eaten
        {
            private static void Postfix(Human __instance, float eatAmount, INutrition food)
            {
                if (!GameManager.RunSimulation) return;
                var look = LookOf(food);
                if (look == null) return;
                __instance.Mood += MoodAtFullHeat * look.Value.Heat * eatAmount;
                if (look.Value.Heat > ThirstFrom)
                {
                    float extra = ThirstMostExtra * (look.Value.Heat - ThirstFrom) / (1f - ThirstFrom);
                    Burning[__instance.ReferenceId] = (extra, Now + (long)(ThirstSeconds * 1000f));
                    Plugin.Log.LogInfo($"[Gardens] A {look.Value.HeatName} chilli (heat {look.Value.Heat:0.00}) was eaten: mood up {MoodAtFullHeat * look.Value.Heat * eatAmount:0.000}, extra thirst x{1f + extra:0.00} for {ThirstSeconds:0} s.");
                }
            }
        }

        [HarmonyPatch(typeof(Human), "LifeDehydrate")]
        private static class Thirst
        {
            private static void Prefix(Human __instance, out float __state) => __state = __instance.Hydration;

            private static void Postfix(Human __instance, float __state)
            {
                if (Burning.IsEmpty) return;
                if (!Burning.TryGetValue(__instance.ReferenceId, out var burn)) return;
                if (Now > burn.Until) { Burning.TryRemove(__instance.ReferenceId, out _); return; }
                float lost = __state - __instance.Hydration;
                if (lost > 0f) __instance.Hydration -= lost * burn.Extra;
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.GetExtendedText))]
        private static class Tooltip
        {
            private static void Postfix(Item __instance, StringBuilder __result)
            {
                var look = LookOf(__instance);
                if (look == null || __result == null) return;
                float heat = look.Value.Heat;
                string key = heat < 0.02f ? "GardenChilliNone" : heat < 0.25f ? "GardenChilliMild" : heat < 0.5f ? "GardenChilliMedium" : heat < 0.75f ? "GardenChilliHot" : "GardenChilliExtreme";
                string name = Localization.GetInterface(Animator.StringToHash(key));
                int units = ChilliColours.Scoville(heat);
                if (units > 0) name = string.Format(Localization.GetInterface(Animator.StringToHash("GardenChilliScoville")), name, units.ToString("N0"));
                __result.AppendLine(string.Format(Localization.GetInterface(Animator.StringToHash("GardenChilliHeat")), name));
            }
        }
    }
}
