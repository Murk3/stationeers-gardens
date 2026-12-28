using System.Collections.Concurrent;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// A garden is a refuge: in a room with running water (a fountain or an open nozzle) and at least four living plants, mood behaves as if the
    /// player were clean. Being dirty takes none away, and it comes back at the game's own rate for good hygiene.
    /// </summary>
    internal static class Refuge
    {
        public const int PlantsNeeded = 4;
        // the game's own figures, from Human.CalculateMoodChange
        private const float CleanGain = 0.0016666667f, RoomGain = 0.00083333335f;
        private static readonly int TooltipKey = Animator.StringToHash("GardenRefuge");

        /// <summary>Every placed fountain and open nozzle, noted by its tick on the host and its effect on a player's own machine.</summary>
        public static readonly ConcurrentDictionary<Device, bool> Fountains = new ConcurrentDictionary<Device, bool>();

        public static bool Around(Human human)
        {
            var world = RoomController.World;
            var room = world?.GetRoom(human.Position);
            if (room == null) return false;

            bool water = false;
            foreach (var pair in Fountains)
            {
                var fountain = pair.Key;
                if (fountain == null) { Fountains.TryRemove(fountain, out _); continue; }
                // a structure's own point lies on the floor: look a little above it
                // a nozzle is running while water is coming out of it, and may be mounted any way up
                bool nozzle = fountain.PrefabHash == Nozzle.Hash;
                bool running = nozzle ? fountain.Activate == 1 : Fountain.Running(fountain);
                var above = nozzle ? fountain.ThingTransformPosition + fountain.ThingTransform.up * 0.3f + Vector3.up * 0.1f : fountain.Position + Vector3.up * 0.3f;
                if (running && world.GetRoom(above) == room) { water = true; break; }
            }
            if (!water) return false;

            int plants = 0;
            var all = Plant.AllPlants;
            for (int i = all.Count - 1; i >= 0 && plants < PlantsNeeded; i--)
            {
                if (i >= all.Count) continue; // the list changed under us
                var plant = all[i];
                if (plant == null || !plant.IsPlanted || plant.IsDead) continue;
                if (plant.ParentTray is Thing tray && world.GetRoom(tray.Position + Vector3.up * 0.3f) == room) plants++;
            }
            return plants >= PlantsNeeded;
        }

        [HarmonyPatch(typeof(Human), nameof(Human.CalculateMoodChange))]
        private static class MoodPatch
        {
            private static void Postfix(Human __instance, ref float __result)
            {
                if (__instance.HygieneOk || !Around(__instance)) return;
                __result = CleanGain + (__instance.RoomStateOk() ? RoomGain * Mathf.Lerp(0.1f, 1f, __instance.Hygiene) : 0f);
            }
        }

        [HarmonyPatch(typeof(Human), "AppendMoodTooltip")]
        private static class TooltipPatch
        {
            private static void Postfix(Human __instance, StringBuilder __result)
            {
                if (__result != null && Around(__instance))
                    __result.AppendLine(StringManager.PositiveStatEffector(Localization.GetInterface(TooltipKey)));
            }
        }
    }
}
