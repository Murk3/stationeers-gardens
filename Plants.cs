using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using ThingImport;
using Trading;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// What the data files cannot say about the Gardens plants: their place on the Hydroponics Trader's list (a mod may not
    /// redefine a trader), their longer times under Plants and Nutrition, and the component that changes their shape.
    /// </summary>
    internal static class GardenPlants
    {
        public const string SweetPotato = "ItemGardenSweetPotato";
        public const string Banana = "ItemGardenBanana";
        public const string Nasturtium = "ItemGardenNasturtium";
        public const string Lemon = "ItemGardenLemon";
        public const string Bamboo = "ItemGardenBamboo";

        // The mesh of each growth stage in the order of plants.xml; a plant seeds with its mature shape.
        private static readonly Dictionary<string, (string Stem, string[] Stages)> Drawn = new Dictionary<string, (string, string[])>
        {
            { SweetPotato, ("Art/Plants/SweetPotato/SweetPotatoStage", new[] { "00", "01", "02", "03", "04", "Dead" }) },
            { Banana, ("Art/Plants/DwarfBanana/BananaStage", new[] { "00", "01", "02", "03", "04", "05", "06", "Dead" }) },
            { Nasturtium, ("Art/Plants/Nasturtium/NasturtiumStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Bamboo, ("Art/Plants/ClumpingBamboo/BambooStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Lemon, ("Art/Plants/DwarfLemon/LemonStage", new[] { "00", "01", "02", "03", "04", "05", "06", "06", "Dead" }) },
        };

        // Stage numbers as the plant counts them: one more than the order in plants.xml.
        private const int BananaCrown = 4;
        private const int BambooTall = 4;

        private static bool _timed;

        public static void Apply()
        {
            try
            {
                var potato = Prefab.Find<Plant>(SweetPotato);
                var banana = Prefab.Find<Plant>(Banana);
                var nasturtium = Prefab.Find<Plant>(Nasturtium);
                var lemon = Prefab.Find<Plant>(Lemon);
                var bamboo = Prefab.Find<Plant>(Bamboo);
                if (potato == null || banana == null || nasturtium == null || lemon == null || bamboo == null) return; // not loaded yet
                Shape(potato);
                Shape(banana);
                Shape(nasturtium);
                Shape(lemon);
                Shape(bamboo);
                Screen.HoldCanes(bamboo);
                PlantsAndNutrition(potato, banana, nasturtium, lemon, bamboo);
                Sell("SeedBag_GardenSweetPotato", "SellDataGardenSweetPotatoPack");
                Sell("SeedBag_GardenBanana", "SellDataGardenBananaPack");
                Sell("SeedBag_GardenNasturtium", "SellDataGardenNasturtiumPack");
                Sell("SeedBag_GardenLemon", "SellDataGardenLemonPack");
                Sell("SeedBag_GardenBamboo", "SellDataGardenBambooPack");
            }
            catch (Exception e) { Plugin.Log.LogError($"[Gardens] Plants not set up: {e}"); }
        }

        private static void Shape(Plant plant)
        {
            if (plant.GetComponent<PlantShape>() == null) plant.gameObject.AddComponent<PlantShape>();
            if (PlantShape.Meshes.ContainsKey(plant.PrefabHash)) return;
            var meshes = new Dictionary<(int Stage, bool Cramped, int Sides), Mesh>();
            var drawn = Drawn[plant.PrefabName];
            for (int i = 0; i < drawn.Stages.Length; i++)
            {
                int stage = i + 1;
                Forms(meshes, stage, false, drawn.Stem + drawn.Stages[i]);
                // under a low ceiling: the banana's crown (where it is held), the bamboo from where it would outgrow the room
                if (plant.PrefabName == Banana && stage == BananaCrown || plant.PrefabName == Bamboo && stage >= BambooTall && drawn.Stages[i] != "Dead")
                    Forms(meshes, stage, true, drawn.Stem + "02Low");
                if (GrowsTall(plant) && drawn.Stages[i] == "Dead") Forms(meshes, stage, true, drawn.Stem + "DeadLow");
                // the trailing plants run along the ground from the stage that would start to hang
                if (Trails(plant) && stage >= 3) Forms(meshes, stage, true, drawn.Stem + drawn.Stages[i] + "Ground");
            }
            PlantShape.Meshes[plant.PrefabHash] = meshes;
            Plugin.Log.LogInfo($"[Gardens] {plant.PrefabName}: {plant.GrowthStates.Count} stages, {meshes.Count} alternative shape(s).");
        }

        public static bool Trails(Plant plant) => plant.PrefabName == SweetPotato || plant.PrefabName == Nasturtium;

        public static bool GrowsTall(Plant plant) => plant.PrefabName == Banana || plant.PrefabName == Bamboo;

        /// <summary>A shape's open form (the stage's own mesh when not cramped), and its wall and corner forms where drawn.</summary>
        private static void Forms(Dictionary<(int, bool, int), Mesh> meshes, int stage, bool cramped, string stem)
        {
            var suffixes = new[] { "", "Wall", "Corner" };
            for (int sides = cramped ? 0 : 1; sides < suffixes.Length; sides++)
            {
                var mesh = StreamingAssetLoader.LoadMesh(new MeshReference { Path = stem + suffixes[sides] + ".obj" }, 1f);
                if (mesh != null) meshes[(stage, cramped, sides)] = mesh;
                else if (sides == 0) Plugin.Log.LogWarning($"[Gardens] {stem}.obj not found.");
            }
        }

        /// <summary>Plants and Nutrition only retimes the plants it lists, so ours are retimed here the same way.</summary>
        private static void PlantsAndNutrition(Plant potato, Plant banana, Plant nasturtium, Plant lemon, Plant bamboo)
        {
            var config = Types.Find("PlantsnNutritionRebalance.Scripts.ConfigFile");
            if (config == null || _timed) return;
            float multiplier = 1f;
            var value = AccessTools.Field(config, "PlantGrowthTimeMultiplier")?.GetValue(null);
            if (value is float f && f > 0f) multiplier = f;
            Retime(potato, multiplier, 1, 3000, 3000, 3000, 3000);
            Retime(banana, multiplier, 1, 3000, 4500, 5100, 5100, 6300, 4800);
            Retime(nasturtium, multiplier, 1, 1800, 1800, 1800, 1800, 1800);
            Retime(lemon, multiplier, 1, 7500, 7500, 7500, 3200, 3200, 3200, 3200);
            Retime(bamboo, multiplier, 1, 1400, 1400, 1400, 1800, 1800);
            bamboo.LifeRequirementsId = "LifeRequirementsItemGardenBambooPnN";
            banana.LifeRequirementsId = "LifeRequirementsItemGardenBananaPnN";
            nasturtium.LifeRequirementsId = "LifeRequirementsItemGardenNasturtiumPnN";
            lemon.LifeRequirementsId = "LifeRequirementsItemGardenLemonPnN";
            _timed = true;
            Plugin.Log.LogInfo($"[Gardens] Plants and Nutrition times used (x{multiplier}).");
        }

        private static void Retime(Plant plant, float multiplier, params int[] seconds)
        {
            for (int i = 1; i < seconds.Length && i < plant.GrowthStates.Count; i++)
                plant.GrowthStates[i].Length = seconds[i] * multiplier;
        }

        private static void Sell(string bag, string nameKey)
        {
            var trader = TraderData.AllTraderData.Find(t => t.Id == "HydroponicsTrader");
            if (trader == null || trader.SellData.Exists(s => s.SellingItem?.PrefabName == bag)) return;
            // the price of the potato seed pack, three to a pack as that is
            var xml = $"<Sell Value=\"50\" DebugId=\"{bag}\"><Name Key=\"{nameKey}\"/><Stock Min=\"1\" Max=\"1\"/><Item Id=\"{bag}\"><Quantity Value=\"3\"/></Item></Sell>";
            var sell = (SellData)new XmlSerializer(typeof(SellData), new XmlRootAttribute("Sell")).Deserialize(new StringReader(xml));
            sell.Initialize(null);
            trader.SellData.Add(sell);
            Plugin.Log.LogInfo($"[Gardens] {bag} added to the Hydroponics Trader.");
        }
    }

    /// <summary>
    /// A banana under a low ceiling stops at a leafy crown of 1.7 m and never flowers. A sweet potato without a metre of
    /// space below runs along the ground instead of hanging. Beside a wall or in a corner either takes a form that keeps clear.
    /// </summary>
    public class PlantShape : MonoBehaviour
    {
        internal static readonly Dictionary<int, Dictionary<(int Stage, bool Cramped, int Sides), Mesh>> Meshes =
            new Dictionary<int, Dictionary<(int Stage, bool Cramped, int Sides), Mesh>>();

        // In turning order, each a quarter turn on from the last. The wall forms are drawn for a wall on the first,
        // the corner forms for walls on the first two.
        private static readonly Vector3[] Around = { Vector3.left, Vector3.forward, Vector3.right, Vector3.back };

        /// <summary>For the growth tick, which may run off the main thread.</summary>
        internal static readonly System.Collections.Concurrent.ConcurrentDictionary<Plant, PlantShape> ByPlant =
            new System.Collections.Concurrent.ConcurrentDictionary<Plant, PlantShape>();

        /// <summary>Read by the growth tick, which may run off the main thread.</summary>
        internal volatile bool Held;

        private readonly Dictionary<int, Mesh> _own = new Dictionary<int, Mesh>();
        private readonly Dictionary<int, Quaternion> _turn = new Dictionary<int, Quaternion>();
        private Plant _plant;
        private float _next;

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            if (_plant == null) { _plant = GetComponent<Plant>(); if (_plant != null) ByPlant[_plant] = this; }
            if (_plant == null || _plant.IsCursor || _plant.ReferenceId == 0L || !Meshes.TryGetValue(_plant.PrefabHash, out var others)) return;

            var holder = _plant.ParentSlot?.Parent;
            bool cramped = false;
            if (holder != null)
            {
                if (GardenPlants.GrowsTall(_plant)) cramped = Solid(Vector3.up, 0.3f, 2.2f, holder);
                else if (GardenPlants.Trails(_plant)) cramped = holder.PrefabName == Content.BedName || Solid(Vector3.down, 0f, 1.05f, holder);
            }
            Held = cramped && _plant.PrefabName == GardenPlants.Banana && _plant.Stage == 4;

            // Walls, frames and the ground beside the plant: which form, and how far round it is turned.
            int sides = 0, turns = 0;
            if (holder != null)
            {
                var walled = new bool[4];
                for (int i = 0; i < 4; i++) walled[i] = Solid(Around[i], 0f, 0.45f, holder, 0.15f);
                for (int i = 0; i < 4 && sides < 2; i++)
                    if (walled[i] && walled[(i + 1) % 4]) { sides = 2; turns = i; }
                    else if (walled[i] && sides == 0) { sides = 1; turns = i; }
            }

            for (int stage = 1; stage < _plant.GrowthStates.Count; stage++)
            {
                var visual = _plant.GrowthStates[stage].Visualizer;
                var filter = visual != null ? visual.GetComponent<MeshFilter>() : null;
                if (filter == null) continue;
                if (!_own.ContainsKey(stage)) { _own[stage] = filter.sharedMesh; _turn[stage] = filter.transform.localRotation; }

                bool low = cramped && others.ContainsKey((stage, true, 0));
                Mesh want = low ? others[(stage, true, 0)] : _own[stage];
                bool turned = sides > 0 && others.ContainsKey((stage, low, sides));
                if (turned) want = others[(stage, low, sides)];

                if (filter.sharedMesh != want) filter.sharedMesh = want;
                if (turned) filter.transform.rotation = Quaternion.Euler(0f, 90f * turns, 0f);
                else filter.transform.localRotation = _turn[stage];
            }
        }

        private void OnDestroy()
        {
            if ((object)_plant != null) ByPlant.TryRemove(_plant, out _);
        }

        /// <summary>Whether a floor, ceiling, frame or the ground lies that way, past whatever holds the plant.</summary>
        private bool Solid(Vector3 direction, float from, float length, Thing holder, float height = 0f)
        {
            var origin = _plant.transform.position + Vector3.up * height + direction * from;
            foreach (var hit in Physics.RaycastAll(origin, direction, length, ~0, QueryTriggerInteraction.Ignore))
            {
                var thing = hit.collider.GetComponentInParent<Thing>();
                if (thing == null || (thing != holder && thing is LargeStructure)) return true;
            }
            return false;
        }
    }

    /// <summary>A held banana's stage clock is wound back, so it grows no further until there is headroom.</summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.OnLifeTick))]
    internal static class HeldGrowthPatch
    {
        private static readonly System.Reflection.FieldInfo StageTime = AccessTools.Field(typeof(Plant), "_stageTime");

        private static void Postfix(Plant __instance)
        {
            var shape = __instance.PrefabName == GardenPlants.Banana ? PlantShapeOf(__instance) : null;
            if (shape != null && shape.Held) StageTime.SetValue(__instance, 0f);
        }

        // Unity's component lookup is main thread only, so the shapes are kept by plant.
        private static PlantShape PlantShapeOf(Plant plant) => PlantShape.ByPlant.TryGetValue(plant, out var s) ? s : null;
    }
}
