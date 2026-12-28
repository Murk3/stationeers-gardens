using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// Which big cell a small piece is in. The game takes the cell round the centre of its bounds, and a piece laid on a floor
    /// is exactly on the line between two, where the rounding picks the one under the floor half the time. Ours are asked about
    /// a point inside the piece, nudged up off that line: for a sprinkler also out along its outlet, so that one under a ceiling
    /// is in the room below it.
    /// </summary>
    internal static class Cells
    {
        public static void Settle(Thing thing)
        {
            if (thing == null) return;
            Vector3 inside;
            if (Fountain.Is(thing)) inside = thing.Rotation * thing.Bounds.center;
            else if (thing.PrefabHash == Sprinkler.Hash || thing.PrefabHash == Nozzle.Hash) inside = thing.Rotation * new Vector3(0f, 0.07f, 0f);
            else if (thing.PrefabHash == Content.BedHash) inside = Vector3.zero;
            else return;
            thing.WorldGrid = new WorldGrid(thing.Position + inside + Vector3.up * 0.1f);
        }

        [HarmonyPatch(typeof(SmallGrid), nameof(SmallGrid.OnRegistered))]
        private static class Registered
        {
            private static void Postfix(SmallGrid __instance) => Settle(__instance);
        }

        [HarmonyPatch(typeof(Thing), nameof(Thing.SnapTransform))]
        private static class Snapped
        {
            private static void Postfix(Thing __instance) => Settle(__instance);
        }
    }

    /// <summary>Fountains and ornaments stand upright on a floor: not on a wall, under a ceiling or in mid-air.</summary>
    [HarmonyPatch(typeof(SmallGrid), nameof(SmallGrid.CanConstruct))]
    internal static class StandsOnFloorPatch
    {
        private static void Postfix(SmallGrid __instance, ref CanConstructInfo __result)
        {
            if (!__result.CanConstruct) return;
            var shape = Fountain.Of(__instance);
            if (shape == null && !Ornaments.Is(__instance, out _)) return;
            var at = __instance.ThingTransformPosition;
            var turn = __instance.ThingTransform.rotation;
            bool stands = Vector3.Dot(turn * Vector3.up, Vector3.up) >= 0.99f;
            if (stands)
            {
                if (shape == null) stands = Floor(__instance, at);
                else
                {
                    // under all four corners of the footprint, a little in from the edges
                    float right = shape.Size.x - 0.35f, back = shape.Size.y - 0.35f;
                    stands = Floor(__instance, at + turn * new Vector3(-0.15f, 0f, -0.15f)) && Floor(__instance, at + turn * new Vector3(right, 0f, -0.15f))
                             && Floor(__instance, at + turn * new Vector3(-0.15f, 0f, back)) && Floor(__instance, at + turn * new Vector3(right, 0f, back));
                }
            }
            if (!stands) __result = CanConstructInfo.InvalidPlacement(shape != null ? "A fountain stands upright on a floor" : "An ornament stands upright on a floor");
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>Ground, a frame, a floor panel or gravel just under this point.</summary>
        private static bool Floor(Thing self, Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 0.3f, Vector3.down, Hits, 0.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var thing = Hits[i].collider.GetComponentInParent<Thing>();
                if (thing == null || (thing is Structure && thing != self && !thing.IsCursor)) return true;
            }
            return false;
        }
    }
}
