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
        public const string Ivy = "ItemGardenIvy";
        public const string Lavender = "ItemGardenLavender";
        public const string Maple = "ItemGardenMaple";
        public const string Hydrangea = "ItemGardenHydrangea";
        public const string Petunia = "ItemGardenPetunia";
        public const string Sunflower = "ItemGardenSunflower";
        public const string Poppy = "ItemGardenPoppy";
        public const string Rose = "ItemGardenRose"; // colour from its genes; a test version until the user has calibrated it
        public const string Chilli = "ItemGardenChilli"; // fruit colour, shape, size and heat from its genes; built at run time from a bush and fruit meshes
        public const string Lichen = "ItemGardenLichen"; // decorative; bleaches in polluted air; colour and reaction from its genes
        public const string Basil = "ItemGardenBasil";
        public const string Samphire = "ItemGardenSamphire";
        public const string PassionFruit = "ItemGardenPassionFruit";
        public const string WaterLily = "ItemGardenWaterLily";

        /// <summary>The later flowers, and the seconds each of their timed stages takes.</summary>
        private static readonly (string Plant, int Seconds)[] Flowers = { (Hydrangea, 1800), (Petunia, 1800), (Sunflower, 1800), (Basil, 900), (Samphire, 900), (PassionFruit, 1800), (WaterLily, 900), (Poppy, 900), (Rose, 2400), (Chilli, 2700), (Lichen, 5400) };

        // The mesh of each growth stage in the order of plants.xml; a plant seeds with its mature shape.
        private static readonly Dictionary<string, (string Stem, string[] Stages)> Drawn = new Dictionary<string, (string, string[])>
        {
            { SweetPotato, ("Art/Plants/SweetPotato/SweetPotatoStage", new[] { "00", "01", "02", "03", "04", "Dead" }) },
            { Banana, ("Art/Plants/DwarfBanana/BananaStage", new[] { "00", "01", "02", "03", "04", "05", "06", "Dead" }) },
            { Nasturtium, ("Art/Plants/Nasturtium/NasturtiumStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Ivy, ("Art/Plants/Ivy/IvyStage", new[] { "00", "01", "02", "03", "04", "Dead" }) },
            { Lavender, ("Art/Plants/Lavender/LavenderStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Maple, ("Art/Plants/JapaneseMapleNew/MapleStage", new[] { "00", "01", "02", "03", "04", "05", "05Seed", "05", "05Seed", "05", "05Seed", "Dead" }) },
            { Hydrangea, ("Art/Plants/Hydrangea/HydrangeaStage", new[] { "00", "01", "02", "03", "04", "04", "04Purple", "04Purple", "04Blue", "04Blue", "Dead" }) },
            { Petunia, ("Art/Plants/Petunia/PetuniaStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Sunflower, ("Art/Plants/Sunflower/SunflowerStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Poppy, ("Art/Plants/PoppyNew/PoppyStage", new[] { "00", "01", "02", "03", "04", "04Seed", "Dead" }) },
            { Rose, ("Art/Plants/Rose/RoseStage", new[] { "00", "01", "02", "03", "04", "04Seed", "Dead" }) },
            { Chilli, ("Art/Plants/Chilli/ChilliStage", new[] { "00", "01", "02", "03", "04", "04", "04", "Dead" }) },
            { Lichen, ("Art/Plants/Lichen/LichenStage", new[] { "00", "01", "02", "03", "03", "03", "Dead" }) },
            { Basil, ("Art/Plants/Basil/BasilStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Samphire, ("Art/Plants/Samphire/SamphireStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { PassionFruit, ("Art/Plants/PassionFruit/PassionFruitStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { WaterLily, ("Art/Plants/WaterLily/WaterLilyStage", new[] { "00", "01", "02", "03", "04", "Dead" }) },
            { Bamboo, ("Art/Plants/ClumpingBamboo/BambooStage", new[] { "00", "01", "02", "03", "04", "04", "Dead" }) },
            { Lemon, ("Art/Plants/DwarfLemon/LemonStage", new[] { "00", "01", "02", "03", "04", "05", "06", "06", "Dead" }) },
        };

        // Stage numbers as the plant counts them: one more than the order in plants.xml.
        private const int BananaCrown = 4;
        private const int BambooTall = 4;
        private const int MapleSmall = 3; // the tallest a maple gets under a low ceiling; drawn by MapleStage02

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
                var ivy = Prefab.Find<Plant>(Ivy);
                var lavender = Prefab.Find<Plant>(Lavender);
                var maple = Prefab.Find<Plant>(Maple);
                if (lavender == null || maple == null || ivy == null || potato == null || banana == null || nasturtium == null || lemon == null || bamboo == null) return; // not loaded yet
                Shape(potato);
                Shape(banana);
                Shape(nasturtium);
                Shape(lemon);
                Shape(bamboo);
                Shape(ivy);
                Shape(lavender);
                Shape(maple);
                var flowers = new List<Plant>();
                foreach (var (name, _) in Flowers)
                {
                    var flower = Prefab.Find<Plant>(name);
                    if (flower == null) return;
                    flowers.Add(flower);
                    Shape(flower);
                    Sell("SeedBag_Garden" + name.Substring("ItemGarden".Length), "SellDataGarden" + name.Substring("ItemGarden".Length) + "Pack");
                }
                RetimeFlowers(flowers);
                Screen.HoldCanes(bamboo);
                PlantsAndNutrition(potato, banana, nasturtium, lemon, bamboo, ivy, lavender, maple);
                Sell("SeedBag_GardenSweetPotato", "SellDataGardenSweetPotatoPack");
                Sell("SeedBag_GardenBanana", "SellDataGardenBananaPack");
                Sell("SeedBag_GardenNasturtium", "SellDataGardenNasturtiumPack");
                Sell("SeedBag_GardenLemon", "SellDataGardenLemonPack");
                Sell("SeedBag_GardenBamboo", "SellDataGardenBambooPack");
                Sell("SeedBag_GardenIvy", "SellDataGardenIvyPack");
                Sell("SeedBag_GardenLavender", "SellDataGardenLavenderPack");
                Sell("SeedBag_GardenMaple", "SellDataGardenMaplePack");
            }
            catch (Exception e) { Plugin.Log.LogError($"[Gardens] Plants not set up: {e}"); }
        }

        private static void Shape(Plant plant)
        {
            Art.PlantPreview(plant);
            if (plant.GetComponent<PlantShape>() == null) plant.gameObject.AddComponent<PlantShape>();
            if (plant.PrefabName == Rose && plant.GetComponent<RoseColour>() == null) plant.gameObject.AddComponent<RoseColour>();
            if (plant.PrefabName == Poppy && plant.GetComponent<PoppyColour>() == null) plant.gameObject.AddComponent<PoppyColour>();
            if (plant.PrefabName == Chilli && plant.GetComponent<ChilliPlant>() == null) plant.gameObject.AddComponent<ChilliPlant>();
            if (plant.PrefabName == Maple && plant.GetComponent<MapleColour>() == null) plant.gameObject.AddComponent<MapleColour>();
            if (plant.PrefabName == Lichen && plant.GetComponent<LichenPlant>() == null) plant.gameObject.AddComponent<LichenPlant>();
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
                if (plant.PrefabName == Maple && stage > MapleSmall && drawn.Stages[i] != "Dead")
                    Forms(meshes, stage, true, drawn.Stem + "02");
                // beside a bamboo screen a passion vine climbs it, from the stage that would start to
                if (plant.PrefabName == PassionFruit && stage >= 3)
                    Forms(meshes, stage, true, drawn.Stem + (drawn.Stages[i] == "Dead" ? "DeadClimb" : drawn.Stages[i] + "Climb"));
                // ivy beside a screen climbs too; its "Ground" shapes already hold the mound's key, so these have their own
                if (plant.PrefabName == Ivy && stage >= 3)
                    Forms(meshes, stage, true, drawn.Stem + (drawn.Stages[i] == "Dead" ? "DeadClimb" : drawn.Stages[i] + "Climb"), PlantShape.Climbing);
                if (GrowsTall(plant) && drawn.Stages[i] == "Dead") Forms(meshes, stage, true, drawn.Stem + "DeadLow");
                // the trailing plants run along the ground from the stage that would start to hang
                if (Trails(plant) && stage >= 3) Forms(meshes, stage, true, drawn.Stem + drawn.Stages[i] + "Ground");
            }
            PlantShape.Meshes[plant.PrefabHash] = meshes;
            if (plant.PrefabName == Maple || plant.PrefabName == Lemon || plant.PrefabName == Hydrangea || plant.PrefabName == PassionFruit || plant.PrefabName == Rose) CutOut(plant);
            Plugin.Log.LogInfo($"[Gardens] {plant.PrefabName}: {plant.GrowthStates.Count} stages, {meshes.Count} alternative shape(s).");
        }

        /// <summary>
        /// The maple's and lemon's leaves and the hydrangea's flowers are drawn on flat cards and cut out by the texture's transparency. The imported plants share a
        /// solid material, so its stages get a copy that leaves out the see-through parts.
        /// </summary>
        private static void CutOut(Plant plant)
        {
            Material cut = null;
            foreach (var stage in plant.GrowthStates)
            {
                var renderer = stage.Visualizer != null ? stage.Visualizer.GetComponent<MeshRenderer>() : null;
                if (renderer == null || renderer.sharedMaterial == null) continue;
                if (cut == null)
                {
                    var solid = renderer.sharedMaterial;
                    cut = new Material(solid) { name = "GardenLeaves" };
                    if (!cut.HasProperty("_Cutoff"))
                    {
                        var shader = Shader.Find("Legacy Shaders/Transparent/Cutout/Diffuse");
                        if (shader != null) cut.shader = shader;
                    }
                    cut.SetFloat("_Mode", 1f);
                    cut.SetFloat("_Cutoff", 0.5f);
                    cut.SetOverrideTag("RenderType", "TransparentCutout");
                    cut.EnableKeyword("_ALPHATEST_ON");
                    cut.renderQueue = 2450;
                    Plugin.Log.LogInfo($"[Gardens] {plant.PrefabName} leaves: {solid.shader.name} cut out with {cut.shader.name} (cutoff {cut.HasProperty("_Cutoff")}).");
                }
                renderer.sharedMaterial = cut;
            }
        }

        public static bool Trails(Plant plant) => plant.PrefabName == SweetPotato || plant.PrefabName == Nasturtium || plant.PrefabName == Ivy || plant.PrefabName == Petunia;

        public static bool GrowsTall(Plant plant) => plant.PrefabName == Banana || plant.PrefabName == Bamboo || plant.PrefabName == Maple;

        /// <summary>The stage a plant under a low ceiling stops at, or none.</summary>
        public static int HeldAt(Plant plant) => plant.PrefabName == Banana ? BananaCrown : plant.PrefabName == Maple ? MapleSmall : -1;

        /// <summary>A shape's open form (the stage's own mesh when not cramped), and its wall and corner forms where drawn.</summary>
        private static void Forms(Dictionary<(int, bool, int), Mesh> meshes, int stage, bool cramped, string stem, int key = 0)
        {
            var suffixes = new[] { "", "Wall", "Corner" };
            for (int sides = cramped ? 0 : 1; sides < (key == 0 ? suffixes.Length : 1); sides++)
            {
                var mesh = StreamingAssetLoader.LoadMesh(new MeshReference { Path = stem + suffixes[sides] + ".obj" }, 1f);
                if (mesh != null) meshes[(stage, cramped, key + sides)] = mesh;
                else if (sides == 0) Plugin.Log.LogWarning($"[Gardens] {stem}.obj not found.");
            }
        }

        /// <summary>Plants and Nutrition only retimes the plants it lists, so ours are retimed here the same way.</summary>
        private static void PlantsAndNutrition(Plant potato, Plant banana, Plant nasturtium, Plant lemon, Plant bamboo, Plant ivy, Plant lavender, Plant maple)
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
            Retime(ivy, multiplier, 1, 1800, 1800, 1800, 1800);
            Retime(lavender, multiplier, 1, 900, 900, 900, 900, 900);
            Retime(maple, multiplier, 1, 2880, 2880, 2880, 2880, 2880);
            // the grown stages of each colour step are timed too (the seeding ones hold for good)
            for (int i = 6; i < maple.GrowthStates.Count - 1; i += 2) maple.GrowthStates[i].Length = 2880 * multiplier;
            Retime(bamboo, multiplier, 1, 1400, 1400, 1400, 1800, 1800);
            bamboo.LifeRequirementsId = "LifeRequirementsItemGardenBambooPnN";
            banana.LifeRequirementsId = "LifeRequirementsItemGardenBananaPnN";
            nasturtium.LifeRequirementsId = "LifeRequirementsItemGardenNasturtiumPnN";
            lemon.LifeRequirementsId = "LifeRequirementsItemGardenLemonPnN";
            _timed = true;
            Plugin.Log.LogInfo($"[Gardens] Plants and Nutrition times used (x{multiplier}).");
        }

        private static bool _flowersTimed;

        private static void RetimeFlowers(List<Plant> flowers)
        {
            var config = Types.Find("PlantsnNutritionRebalance.Scripts.ConfigFile");
            if (config == null || _flowersTimed) return;
            var value = AccessTools.Field(config, "PlantGrowthTimeMultiplier")?.GetValue(null);
            float multiplier = value is float f && f > 0f ? f : 1f;
            for (int i = 0; i < flowers.Count; i++)
            {
                // every drawn, timed stage is the same length; the seeding stages hold for good and are left. Stage 0 is the game's own
                // one-second "seed" stage (the item's model, no shoot), so it is left too.
                var states = flowers[i].GrowthStates;
                for (int stage = 1; stage < states.Count; stage++)
                    if (states[stage].Length > 0f) states[stage].Length = Flowers[i].Seconds * multiplier;
                if (flowers[i].PrefabName == Basil) flowers[i].LifeRequirementsId = "LifeRequirementsItemGardenBasilPnN";
            }
            _flowersTimed = true;
        }

        private static void Retime(Plant plant, float multiplier, params int[] seconds)
        {
            for (int i = 1; i < seconds.Length && i < plant.GrowthStates.Count; i++)
                plant.GrowthStates[i].Length = seconds[i] * multiplier;
        }

        private static int Price(string bag)
        {
            switch (bag.Substring("SeedBag_Garden".Length))
            {
                case "Banana": case "Lemon": return 250;
                case "PassionFruit": case "Maple": case "Rose": return 200;
                case "Chilli": return 250;
                case "Samphire": case "Ivy": case "Bamboo": case "Hydrangea": case "Sunflower": case "Poppy": return 100;
                default: return 50; // sweet potato, nasturtium, basil, lavender, petunia, water lily
            }
        }

        private static void Sell(string bag, string nameKey)
        {
            var trader = TraderData.AllTraderData.Find(t => t.Id == "HydroponicsTrader");
            if (trader == null || trader.SellData.Exists(s => s.SellingItem?.PrefabName == bag)) return;
            // three to a pack, as in the game; the price by what the plant gives
            var xml = $"<Sell Value=\"{Price(bag)}\" DebugId=\"{bag}\"><Name Key=\"{nameKey}\"/><Stock Min=\"1\" Max=\"1\"/><Item Id=\"{bag}\"><Quantity Value=\"3\"/></Item></Sell>";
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

        /// <summary>The key, in place of a wall count, of a climbing shape that is not also the plant's cramped one.</summary>
        internal const int Climbing = 9;

        /// <summary>A passion vine or ivy with a bamboo screen to climb.</summary>
        internal volatile bool OnScreen;
        private readonly Dictionary<int, Vector3> _home = new Dictionary<int, Vector3>();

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
            Held = cramped && _plant.Stage == GardenPlants.HeldAt(_plant);

            // a passion vine on a mound beside a bamboo screen climbs it: turned to it and moved up against it
            bool passion = _plant.PrefabName == GardenPlants.PassionFruit;
            Vector3 toScreen = Vector3.zero;
            int screenTurns = 0;
            float gap = 0f;
            bool ivy = _plant.PrefabName == GardenPlants.Ivy, climber = passion || ivy;
            if (climber && holder != null && holder.PrefabName == Content.BedName)
                for (int i = 0; i < 4 && toScreen == Vector3.zero; i++)
                    if (ScreenWithin(Around[i], 0.8f, out gap)) { toScreen = Around[i]; screenTurns = i; }
            if (climber) OnScreen = toScreen != Vector3.zero;
            if (passion) cramped = OnScreen;

            // Walls, frames and the ground beside the plant: which form, and how far round it is turned.
            int sides = 0, turns = 0;
            if (holder != null)
            {
                var walled = new bool[4];
                // a maple spreads a metre each way and a hydrangea half that, so they look further for a wall
                float reach = _plant.PrefabName == GardenPlants.Maple ? 1f : _plant.PrefabName == GardenPlants.Hydrangea ? 0.6f : 0.45f;
                for (int i = 0; i < 4; i++) walled[i] = !OnScreen && Solid(Around[i], 0f, reach, holder, 0.15f);
                for (int i = 0; i < 4 && sides < 2; i++)
                    if (walled[i] && walled[(i + 1) % 4]) { sides = 2; turns = i; }
                    else if (walled[i] && sides == 0) { sides = 1; turns = i; }
            }

            for (int stage = 1; stage < _plant.GrowthStates.Count; stage++)
            {
                var visual = _plant.GrowthStates[stage].Visualizer;
                var filter = visual != null ? visual.GetComponent<MeshFilter>() : null;
                if (filter == null) continue;
                if (!_own.ContainsKey(stage)) { _own[stage] = filter.sharedMesh; _turn[stage] = filter.transform.localRotation; _home[stage] = filter.transform.localPosition; }

                bool low = cramped && others.ContainsKey((stage, true, 0));
                Mesh want = low ? others[(stage, true, 0)] : _own[stage];
                bool climbing = ivy && OnScreen && others.ContainsKey((stage, true, Climbing));
                if (climbing) want = others[(stage, true, Climbing)];
                else if (passion) climbing = low;
                bool turned = sides > 0 && others.ContainsKey((stage, low, sides));
                if (turned) want = others[(stage, low, sides)];
                // a chilli in fruit: the bush with fruit of its own shape and size on it
                if (_plant.PrefabName == GardenPlants.Chilli && stage >= ChilliPlant.Unripe && stage <= ChilliPlant.Ripe)
                {
                    var chilli = GetComponent<ChilliPlant>();
                    if (chilli != null && chilli.Look.HasValue) want = ChilliMeshes.Compose(want, turned ? sides : 0, chilli.Look.Value) ?? want;
                }

                if (filter.sharedMesh != want) filter.sharedMesh = want;
                if (turned) filter.transform.rotation = Quaternion.Euler(0f, 90f * turns, 0f);
                else filter.transform.localRotation = _turn[stage];
                if (!climber) continue;
                filter.transform.localPosition = _home[stage];
                if (climbing)
                {
                    // the game mirrors a loaded model left to right, so the screen drawn on -X stands on +X: half a turn more
                    filter.transform.rotation = Quaternion.Euler(0f, 90f * screenTurns + 180f, 0f);
                    filter.transform.position += toScreen * (gap - 0.25f); // the climbing shapes are drawn with the screen 0.25 m off
                }
            }
        }

        private void OnDestroy()
        {
            if ((object)_plant != null) ByPlant.TryRemove(_plant, out _);
        }

        private bool ScreenWithin(Vector3 direction, float length, out float distance)
        {
            distance = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(_plant.transform.position + Vector3.up * 0.3f, direction, length, ~0, QueryTriggerInteraction.Ignore))
            {
                var thing = hit.collider.GetComponentInParent<Thing>();
                if (thing != null && thing.PrefabName == Screen.Name) distance = Mathf.Min(distance, hit.distance);
            }
            return distance < float.MaxValue;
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

    /// <summary>A held banana's or maple's stage clock is wound back, so it grows no further until there is headroom.</summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.OnLifeTick))]
    internal static class HeldGrowthPatch
    {
        private static readonly System.Reflection.FieldInfo StageTime = AccessTools.Field(typeof(Plant), "_stageTime");

        private static void Postfix(Plant __instance)
        {
            var shape = GardenPlants.HeldAt(__instance) >= 0 ? PlantShapeOf(__instance) : null;
            if (shape != null && shape.Held) StageTime.SetValue(__instance, 0f);
        }

        // Unity's component lookup is main thread only, so the shapes are kept by plant.
        private static PlantShape PlantShapeOf(Plant plant) => PlantShape.ByPlant.TryGetValue(plant, out var s) ? s : null;
    }
}
