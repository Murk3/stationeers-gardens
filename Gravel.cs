using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>On every flat gravel panel, so a bed can tell whether one lies under it.</summary>
    public class GravelPanel : MonoBehaviour
    {
        public const float Thickness = 0.130f;

        private static readonly List<Structure> All = new List<Structure>();
        private Structure _self;

        public static string Describe(Vector3 at)
        {
            var near = new List<string>();
            foreach (var p in All)
                if (p != null && (p.ThingTransformPosition - at).sqrMagnitude < 9f)
                    near.Add($"{p.ThingTransformPosition:F3} state {p.CurrentBuildStateIndex}");
            return near.Count == 0 ? $"none near ({All.Count} known)" : string.Join("; ", near);
        }

        private void Start()
        {
            _self = GetComponent<Structure>();
            if (_self != null && !_self.IsCursor) All.Add(_self);
        }

        private void OnDestroy() => All.Remove(_self);

        /// <summary>Is there a filled panel on the floor under the point <paramref name="floor"/>?</summary>
        public static bool Under(Vector3 floor) => Under(floor, true);

        public static bool Under(Vector3 floor, bool filled)
        {
            foreach (var panel in All)
            {
                if (panel == null || panel.ReferenceId == 0L || (filled && !panel.IsStructureCompleted)) continue; // formwork is not gravel yet
                var d = floor - panel.ThingTransformPosition; // the panel's origin is the middle of the floor face it lies on
                if (Mathf.Abs(d.y) < 0.2f && Mathf.Abs(d.x) <= 1.001f && Mathf.Abs(d.z) <= 1.001f) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// A planting mound standing on flat gravel is lifted by the gravel's thickness, so it is not half buried. The whole bed
    /// moves (mound, plant, click areas); it stays in the same grid cell. Checked once a second, so laying or removing the
    /// gravel afterwards, and loading a save, all come out the same.
    /// </summary>
    public class BedSeat : MonoBehaviour
    {
        private static readonly FieldInfo Matrix = AccessTools.Field(typeof(Structure), "_matrix4X4");
        private Structure _self;
        private float _next;

        /// <summary>
        /// The planter's click boxes lie over the whole mound, and the game will not build or dig through one. So only the
        /// planting box stays, and only on a filled mound while no pickaxe is in hand. (The second slot's box and the pipe's
        /// do nothing here: the plant box handles fertiliser too, and there is no pipe.)
        /// </summary>
        private void ClickAreas()
        {
            var held = InventoryManager.ActiveHandSlot?.Get();
            bool plant = _self.IsStructureCompleted && !(held != null && held.PrefabName == "ItemPickaxe");
            foreach (var c in GetComponentsInChildren<Collider>(true))
            {
                if (!c.isTrigger) continue;
                bool planting = false;
                if (_self.Interactables != null)
                    foreach (var i in _self.Interactables)
                        if (i.Collider == c && i.Action == InteractableType.Slot1) planting = true;
                c.enabled = planting && plant;
            }
        }

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.25f;
            if (_self == null) _self = GetComponent<Structure>();
            if (_self == null || _self.IsCursor || _self.ReferenceId == 0L) return;

            ClickAreas();

            var position = _self.ThingTransformPosition;
            if (Vector3.Dot(_self.ThingTransform.up, Vector3.up) < 0.99f) return; // only an upright bed
            float floor = Mathf.Round(position.y / 0.5f) * 0.5f; // the small grid's own height, whether already lifted or not
            var at = new Vector3(position.x, floor, position.z);
            float want = floor + (GravelPanel.Under(at) ? GravelPanel.Thickness : 0f);
            if (Mathf.Abs(position.y - want) < 0.005f) return;

            var moved = new Vector3(position.x, want, position.z);
            _self.ThingTransformPosition = moved;
            _self.Position = moved;
            Matrix?.SetValue(_self, Matrix4x4.TRS(moved, _self.ThingTransform.rotation, Vector3.one));
        }
    }

    /// <summary>A planting mound can only be placed on flat gravel. (The mound is a small-grid piece, whose own check this is.)</summary>
    [HarmonyPatch(typeof(SmallGrid), nameof(SmallGrid.CanConstruct))]
    internal static class MoundOnGravelPatch
    {
        private static Vector3 _told;

        private static void Postfix(SmallGrid __instance, ref CanConstructInfo __result)
        {
            if (!__result.CanConstruct || __instance.PrefabName != Content.BedName) return;
            var at = __instance.ThingTransformPosition;
            if (Vector3.Dot(__instance.ThingTransform.up, Vector3.up) >= 0.99f && GravelPanel.Under(at)) return;
            __result = CanConstructInfo.InvalidPlacement(GravelPanel.Under(at, false)
                ? "Fill the flat gravel before building a mound on it"
                : "A planting mound can only be placed on flat gravel");
            if ((at - _told).sqrMagnitude < 0.01f) return; // once per spot, for the log
            _told = at;
            Plugin.Log.LogInfo($"[Gardens] Mound refused at {at:F3}; flat gravel: {GravelPanel.Describe(at)}");
        }
    }

    /// <summary>Flat gravel is for floors only.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CanConstruct))]
    internal static class GravelFloorOnlyPatch
    {
        private static void Postfix(Structure __instance, ref CanConstructInfo __result)
        {
            if (!__result.CanConstruct || __instance.PrefabName != Content.GravelName) return;
            // cladding faces away from the surface it is laid on: on a floor, that is straight up
            if (Vector3.Dot(__instance.ThingTransform.forward, Vector3.up) < 0.99f)
                __result = CanConstructInfo.InvalidPlacement("Gravel can only be laid on a floor");
        }
    }
}
