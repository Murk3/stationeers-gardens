using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Genetics;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Util;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Objects.Electrical;
using Objects.Pipes;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// Water lilies grow in a fountain's basin: one in the small one, four in the large. The fountain gets a plant slot for
    /// each (and a hidden fertiliser slot the game's planting code expects), and each slot gets a grower of its own that
    /// stands in for a tray: the basin's water, the room's air, sunlight and grow lights. Lilies dislike spray, so one only
    /// grows while the fountain is off or bubbling.
    /// </summary>
    internal sealed class Pond : IGrower
    {
        private readonly Thing _fountain;
        private readonly Slot _plant, _feed;

        private Pond(Thing fountain, Slot plant, Slot feed)
        {
            _fountain = fountain;
            _plant = plant;
            _feed = feed;
        }

        private static Vector3[] Places(Fountain.Shape shape) => shape == Fountain.Large
            ? new[] { new Vector3(0.55f, 0f, 0.55f), new Vector3(-0.55f, 0f, 0.55f), new Vector3(0.55f, 0f, -0.55f), new Vector3(-0.55f, 0f, -0.55f) }
            : new[] { new Vector3(0.19f, 0f, 0.19f) };

        /// <summary>Gives the fountain prefab its slots and their click areas at the water's surface.</summary>
        public static void AddSlots(Structure piece, Fountain.Shape shape, List<Thing> sources)
        {
            var tray = sources.OfType<HydroponicTray>().FirstOrDefault(p => p.PrefabName == "StructurePlanter" || p.PrefabName == "StructureHydroponicsTray")
                       ?? sources.OfType<HydroponicTray>().FirstOrDefault(p => p.Slots != null && p.Slots.Count >= 2);
            if (tray == null || tray.Slots == null || tray.Slots.Count < 2)
            {
                Plugin.Log.LogError("[Gardens] No planter to copy slots from: no water lilies.");
                return;
            }
            foreach (var offset in Places(shape))
            {
                var at = new Vector3(shape.Centre.x + offset.x, FountainArt.FullY, shape.Centre.z + offset.z);
                var holder = new GameObject("GardenLily");
                holder.layer = piece.gameObject.layer;
                holder.transform.SetParent(piece.transform, false);
                holder.transform.localPosition = at;
                var click = holder.AddComponent<BoxCollider>();
                click.center = new Vector3(0f, 0.04f, 0f); // stands proud of the basin's box, or that would take every click
                click.size = new Vector3(0.16f, 0.08f, 0.16f);
                var plant = Copy(tray.Slots[0], holder.transform, click);
                plant.IsInteractable = true;
                var feed = Copy(tray.Slots[1], holder.transform, null);
                feed.IsInteractable = false;
                piece.Slots.Add(plant);
                piece.Slots.Add(feed);
                var action = (InteractableType)Enum.Parse(typeof(InteractableType), "Slot" + (piece.Slots.Count - 1));
                piece.Interactables.RemoveAll(i => i.Action == action);
                piece.Interactables.Add(Sprinkler.State(piece, action, click));
            }
        }

        private static readonly MethodInfo Clone = AccessTools.Method(typeof(object), "MemberwiseClone");
        private static readonly FieldInfo Index = AccessTools.Field(typeof(Slot), "_index");

        private static Slot Copy(Slot from, Transform location, Collider collider)
        {
            var slot = (Slot)Clone.Invoke(from, null);
            slot.Parent = null;
            Index.SetValue(slot, -1);
            slot.Location = location;
            slot.Collider = collider as BoxCollider;
            return slot;
        }

        // one grower for each plant slot of each placed fountain
        private static readonly Dictionary<Slot, Pond> Ponds = new Dictionary<Slot, Pond>();

        public static Pond For(Thing fountain, Slot plant)
        {
            if (fountain == null || plant == null || !Fountain.Is(fountain)) return null;
            lock (Ponds)
            {
                if (Ponds.TryGetValue(plant, out var pond)) return pond;
                int at = fountain.Slots.IndexOf(plant);
                if (at < 0 || at + 1 >= fountain.Slots.Count || plant.Type != Slot.Class.Plant) return null;
                return Ponds[plant] = new Pond(fountain, plant, fountain.Slots[at + 1]);
            }
        }

        public static bool IsLily(DynamicThing thing) =>
            thing is Seed seed ? seed.PlantType != null && seed.PlantType.PrefabName == GardenPlants.WaterLily : thing != null && thing.PrefabName == GardenPlants.WaterLily;

        /// <summary>A fountain throwing water about: a lily in it waits.</summary>
        public bool Spraying => _fountain is Device pump && Fountain.Running(pump) && FountainCentre.Chosen(pump) != FountainCentre.Bubbler;

        public Plant Occupant => _plant.Occupant as Plant;

        // --- what the game asks of whatever a plant grows in ---

        public Atmosphere WaterAtmosphere => _fountain.InternalAtmosphere;
        public Atmosphere BreathingAtmosphere => null; // the room's
        public string CustomName => _fountain.CustomName;
        public List<GrowLight> LinkedGrowLights { get; } = new List<GrowLight>();

        public bool IsLitByGrowLight
        {
            get
            {
                lock (LinkedGrowLights) return LinkedGrowLights.Any(l => (object)l != null && l.OnOff && l.Powered);
            }
        }

        public float CurrentLightExposure
        {
            get
            {
                var plant = Occupant;
                if (plant == null || plant.WorldAtmosphere == null) return 0f;
                float light = IsLitByGrowLight ? 0.8f : 0f;
                if (plant.WorldAtmosphere.HasLight) light += OrbitalSimulation.EarthSolarRatio;
                return light;
            }
        }

        public PlantToFertiliserSlotMapping PlantToFertiliserSlotMapping(InteractableType interactableType) => new PlantToFertiliserSlotMapping(_plant, _feed);

        public string DisplayName => _fountain.DisplayName;
        public long ReferenceId { get => _fountain.ReferenceId; set { } }
        public ushort NetworkUpdateFlags { get => 0; set { } }
        public bool BeingDestroyed { get => _fountain.BeingDestroyed; set { } }
        public void PrintDebugInfo(bool verbose = false) { }
        public void OnAssignedReference() { }
    }

    /// <summary>
    /// On a placed fountain: finds the grow lights that cover its lilies. The game only tells planters about lights, so this
    /// looks for itself every two seconds.
    /// </summary>
    internal class PondLights : MonoBehaviour
    {
        private Thing _self;
        private float _next;

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 2f;
            if (_self == null) _self = GetComponent<Thing>();
            if (_self == null || _self.IsCursor || _self.ReferenceId == 0L) return;
            // the lily rides the water, down to the basin floor when it runs dry; its click area stays put above the basin
            var shape = Fountain.Of(_self);
            float level = Mathf.Lerp(FountainArt.FloorY, FountainArt.FullY, Mathf.Clamp01((float)(Fountain.Held(_self) / shape.Fill)));
            foreach (var slot in _self.Slots)
            {
                if (slot.Type != Slot.Class.Plant || slot.Location == null) continue;
                var here = slot.Location.localPosition;
                slot.Location.localPosition = new Vector3(here.x, level, here.z);
                if (slot.Collider != null) slot.Collider.center = new Vector3(0f, FountainArt.FullY + 0.04f - level, 0f);
                if (slot.Occupant != null) slot.Occupant.ThingTransform.position = slot.Location.position;
            }
            GrowLight[] lights = null;
            foreach (var slot in _self.Slots)
            {
                var pond = Pond.For(_self, slot);
                if (pond == null || pond.Occupant == null) continue;
                if (lights == null) lights = FindObjectsOfType<GrowLight>();
                var at = slot.Location.position;
                lock (pond.LinkedGrowLights)
                {
                    pond.LinkedGrowLights.Clear();
                    foreach (var light in lights)
                    {
                        var box = light.LocalBoxCollider;
                        if (box == null) continue;
                        var local = box.transform.InverseTransformPoint(at) - box.center;
                        var half = box.size / 2f;
                        if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z) pond.LinkedGrowLights.Add(light);
                    }
                }
            }
        }
    }

    /// <summary>The game looks for a tray under a plant each time it breathes: give a lily its pond.</summary>
    [HarmonyPatch(typeof(Plant), "TakePlantBreath")]
    internal static class PondBreathPatch
    {
        private static void Postfix(Plant __instance)
        {
            if (__instance.ParentTray != null) return;
            var pond = Pond.For(__instance.ParentSlot?.Parent, __instance.ParentSlot);
            if (pond != null) __instance.ParentTray = pond;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.OnChildEnterInventory))]
    internal static class PondPlantedPatch
    {
        private static void Postfix(Thing __instance, DynamicThing newChild)
        {
            if (!(newChild is Plant plant) || !Fountain.Is(__instance)) return;
            var pond = Pond.For(__instance, newChild.ParentSlot);
            if (pond != null) plant.Planted(pond);
        }
    }

    /// <summary>The planting, harvesting and clearing a planter offers, on a fountain's lily places: lilies only.</summary>
    [HarmonyPatch(typeof(VolumePump), nameof(VolumePump.InteractWith))]
    internal static class PondInteractPatch
    {
        private static bool Prefix(VolumePump __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!Fountain.Is(__instance)) return true;
            var slot = __instance.Slots.FirstOrDefault(s => s.Action == interactable.Action && s.Type == Slot.Class.Plant);
            var pond = Pond.For(__instance, slot);
            if (pond == null) return true;
            var held = interaction.SourceSlot?.Get();
            if (held is Fertiliser)
            {
                __result = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = "A fountain takes no fertiliser" }.Fail();
                return false;
            }
            if (held is Plant seedling)
            {
                __result = Plant(slot, seedling, doAction);
                return false;
            }
            var result = Objects.Electrical.HydroponicsUtils.HandlePlantInteraction(pond, interactable, interaction, doAction);
            if (result == null) return true;
            __result = result;
            return false;
        }

        // The game's own planting takes its planter to be a Thing, which a pond is not, so lilies are planted here.
        private static Thing.DelayedActionInstance Plant(Slot slot, Plant held, bool doAction)
        {
            var result = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = ActionStrings.Plant };
            if (!Pond.IsLily(held)) { result.ActionMessage = "Only water lilies grow here"; return result.Fail(); }
            if (slot.Occupant != null) { result.ActionMessage = "Something is already growing here"; return result.Fail(); }
            result.ActionSoundHash = Defines.Sounds.PlantingPlant;
            result.AppendStateMessage(GameStrings.AddSeedsToSlot, held.DisplayName);
            if (doAction && GameManager.RunSimulation)
            {
                var genes = GeneCollection.Copy(held.Genes);
                if (held.OnUseItem(1f, slot.Parent))
                {
                    var planted = held is Seed seed ? OnServer.Create<Plant>(seed.PlantType, slot) : OnServer.Create<Plant>(held.SourcePrefab, slot);
                    if (planted != null)
                    {
                        planted.ApplySeedTraits(genes);
                        AudioEvent.Create(planted, Defines.Sounds.PlantingFinished);
                    }
                }
            }
            return result.Succeed();
        }
    }

    /// <summary>A lily's stage clock is wound back while the fountain sprays, and anywhere but in a fountain.</summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.OnLifeTick))]
    internal static class LilyGrowthPatch
    {
        private static readonly FieldInfo StageTime = AccessTools.Field(typeof(Plant), "_stageTime");

        private static void Postfix(Plant __instance)
        {
            if (__instance.PrefabName != GardenPlants.WaterLily || !__instance.IsPlanted || __instance.IsMature) return;
            if (!(__instance.ParentTray is Pond pond) || pond.Spraying) StageTime.SetValue(__instance, 0f);
        }
    }
}
