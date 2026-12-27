using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The build outline of our pieces is the piece's own box. (The copied planter and cladding marked out their vanilla
    /// grid cells, far taller than a mound.)
    /// </summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CachePrefabBounds))]
    internal static class OutlinePatch
    {
        private static void Postfix(Structure __instance)
        {
            Bounds box;
            if (__instance.PrefabName == Content.BedName) box = new Bounds(new Vector3(0f, 0.07f, 0f), new Vector3(0.5f, 0.14f, 0.5f));
            else if (__instance.PrefabName == Content.GravelName) box = new Bounds(new Vector3(0f, 0f, 0.065f), new Vector3(2f, 2f, 0.13f));
            else return;
            __instance.Bounds = box; // the grid cells were worked out before this and are left as they were
            __instance.SelectionDisplay = SelectionHighlightMethod.Bounds;
        }
    }

    /// <summary>A mound over flat gravel is lifted onto it once built, so show the ghost and its outline lifted too.
    /// Only the picture moves: the position that gets built is still the grid's.</summary>
    [HarmonyPatch(typeof(InventoryManager), "PlacementMode")]
    internal static class LiftedGhostPatch
    {
        private static void Postfix()
        {
            var cursor = InventoryManager.ConstructionCursor;
            if (cursor == null || cursor.PrefabName != Content.BedName) return;
            var lift = GravelPanel.Under(cursor.ThingTransformPosition) ? Vector3.up * GravelPanel.Thickness : Vector3.zero;
            if (cursor.Wireframe != null) cursor.Wireframe.transform.localPosition = cursor.ThingTransform.InverseTransformVector(lift);
            var outline = CursorManager.CursorSelectionTransform;
            if (outline != null) outline.position = cursor.ThingTransformPosition + cursor.ThingTransform.rotation * cursor.Bounds.center + lift;
        }
    }
}
