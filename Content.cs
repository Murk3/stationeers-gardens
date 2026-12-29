using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// Test content: the planting mound (a copy of the vanilla Planter with no pipe connections; its water comes from the
    /// grid cell it stands in, see Bed.cs) and flat gravel for floors (a copy of composite cladding), with their kits.
    /// Each kit is printed in the Autolathe (GameData/autolathe.xml); the piece is then filled with Regolith's gravel (Fill.cs).
    /// </summary>
    internal static class Content
    {
        public const string BedName = "StructureGardenBed";
        public const string BedKitName = "ItemKitGardenBed";

        public const string GravelName = "StructureGardenGravel";
        public const string GravelKitName = "ItemKitGardenGravel";

        private const string RegolithGravel = "ItemRegolithGravel";
        private const int FlatGravel = 25, MoundGravel = 15;

        public static readonly int BedHash = Animator.StringToHash(BedName);

        private static GameObject _holder;

        public static void Register()
        {
            Timing.Start();
            var sources = WorldManager.Instance.SourcePrefabs;
            if (sources.Any(p => p != null && (p.PrefabName == BedName || p.PrefabName == Sprinkler.Name))) return;

            _holder = new GameObject("~GardensPrefabs");
            _holder.SetActive(false); // inactive parent: clones never run Awake
            UnityEngine.Object.DontDestroyOnLoad(_holder);
            Timing.Mark("holder");

            Sprinkler.Register(sources, (list, from, to) => Clone<Thing>(list, from, to)); // needs no gravel
            Nozzle.Register(sources, (list, from, to) => Clone<Thing>(list, from, to));
            Timing.Mark("sprinkler art");
            Fountain.Register(sources, (list, from, to) => Clone<Thing>(list, from, to));
            Timing.Mark("fountain");
            Screen.Register(sources, (list, from, to) => Clone<Thing>(list, from, to)); // needs no gravel either
            Timing.Mark("screen");
            Ornaments.Register(sources, (list, from, to) => Clone<Thing>(list, from, to));
            Timing.Mark("ornaments");
            PoppyFlower.Register(sources, (list, from, to) => Clone<Stackable>(list, from, to));

            if (!RegolithLink.Installed)
            {
                Plugin.Log.LogInfo("[Gardens] Regolith is not installed: no gravel pieces.");
                return;
            }
            var loose = sources.FirstOrDefault(p => p != null && p.PrefabName == RegolithGravel) as Item;
            if (loose == null)
            {
                Plugin.Log.LogError($"[Gardens] Regolith is installed but {RegolithGravel} is not there: no gravel pieces.");
                return;
            }
            var dig = sources.FirstOrDefault(p => p != null && p.PrefabName == "ItemPickaxe") as Item;
            if (dig == null)
            {
                Plugin.Log.LogError("[Gardens] ItemPickaxe not found: no gravel pieces.");
                return;
            }
            RegisterGravel(sources, loose, dig);
            Timing.Mark("gravel kit art");

            var bed = Clone<HydroponicTray>(sources, "StructurePlanter", BedName);
            var kit = Clone<Thing>(sources, "ItemKitPlanter", BedKitName);
            Timing.Mark("bed copies");
            if (bed == null || kit == null) return;

            bed.OpenEnds.Clear();
            if (Art.Dress(bed, "Gravel_Mound", BedName)) MoveSlots(bed);
            Timing.Mark("bed model and textures");
            bed.gameObject.AddComponent<BedSeat>();
            // the game drops shadows from anything with as little surface as a mound
            AccessTools.Field(typeof(Structure), "alwaysCastShadows").SetValue(bed, true);

            if (kit is MultiConstructor multi) multi.Constructables = new List<Structure> { bed };
            else if (kit is Constructor single) single.BuildStructure = bed;
            else { Plugin.Log.LogError($"[Gardens] {BedKitName} is a {kit.GetType().Name}, not a kit: it will not place the bed."); return; }

            // Building and deconstructing hand out our kit, not the vanilla Planter's.
            if (bed.BuildStates != null && bed.BuildStates.Count > 0 && bed.BuildStates[0].Tool != null && kit is Item item)
                bed.BuildStates[0].Tool.ToolEntry = item;
            Fill.Add(bed, loose, dig, MoundGravel, "Gravel_Mound_Frame");
            Timing.Mark("bed formwork");

            Art.Kit(kit, sources);
            Plugin.Log.LogInfo($"[Gardens] Registered {BedName} ({bed.GetType().Name}) and {BedKitName} ({kit.GetType().Name}).");
            Timing.Mark("bed kit art");
            RegolithLink.Arm(); // colour the gravel now and again whenever a world loads
            Timing.Mark("stone colour");
        }

        // The art pass's positions on the mound, in the bed's own frame.
        private static readonly Vector3 PlantSlot = new Vector3(0f, 0.130f, 0f);
        private static readonly Vector3 FertiliserSlot = new Vector3(0f, 0.087f, 0f);

        /// <summary>Drop both slots, and the click areas that sit on them, from the planter's rim to the mound.</summary>
        private static void MoveSlots(HydroponicTray bed)
        {
            var targets = new[] { PlantSlot, FertiliserSlot };
            var root = bed.transform;
            var nodes = bed.GetComponentsInChildren<Transform>(true).Where(t => t != root).ToList();
            var moves = new Dictionary<Transform, Vector3>();
            for (int i = 0; i < targets.Length && i < bed.Slots.Count; i++)
            {
                var at = bed.Slots[i].Location;
                if (at == null) continue;
                var old = root.InverseTransformPoint(at.position);
                var by = targets[i] - old;
                moves[at] = by;
                foreach (var node in nodes)
                    if (node.GetComponent<Collider>() != null && (root.InverseTransformPoint(node.position) - old).sqrMagnitude < 0.0001f)
                        moves[node] = by;
            }
            var goal = moves.ToDictionary(m => m.Key, m => m.Key.position + root.TransformVector(m.Value));
            foreach (var g in goal.OrderBy(g => g.Key.GetComponentsInParent<Transform>(true).Length)) g.Key.position = g.Value; // parents first
        }

        private static void RegisterGravel(List<Thing> sources, Item loose, Item dig)
        {
            var gravel = Clone<Structure>(sources, "StructureCompositeCladdingPanel", GravelName);
            var kit = Clone<MultiConstructor>(sources, "ItemKitCompositeCladding", GravelKitName);
            if (gravel == null || kit == null) return;
            Timing.Mark("gravel copies");
            kit.Constructables = new List<Structure> { gravel };
            if (gravel.BuildStates != null && gravel.BuildStates.Count > 0 && gravel.BuildStates[0].Tool != null)
                gravel.BuildStates[0].Tool.ToolEntry = kit;
            Art.Dress(gravel, "Gravel_Panel", GravelName);
            Timing.Mark("gravel model and textures");
            gravel.gameObject.AddComponent<GravelPanel>();
            Art.Edge(gravel, kit, sources);
            Timing.Mark("gravel edge");
            Fill.Add(gravel, loose, dig, FlatGravel, "Gravel_Panel_Frame");
            Timing.Mark("gravel formwork");
            Art.Kit(kit, sources);
            Plugin.Log.LogInfo($"[Gardens] Registered {GravelName} ({gravel.GetType().Name}) and {GravelKitName}.");
        }

        private static T Clone<T>(List<Thing> sources, string from, string to) where T : Thing
        {
            var src = sources.FirstOrDefault(p => p != null && p.PrefabName == from);
            if (src == null)
            {
                Plugin.Log.LogError($"[Gardens] Cannot copy {from}: prefab not found.");
                return null;
            }
            var go = UnityEngine.Object.Instantiate(src.gameObject, _holder.transform);
            go.name = to;
            var thing = go.GetComponent<T>();
            if (thing == null)
            {
                Plugin.Log.LogError($"[Gardens] {from} is a {src.GetType().Name}, not a {typeof(T).Name}.");
                UnityEngine.Object.Destroy(go);
                return null;
            }
            thing.PrefabName = to;
            thing.PrefabHash = Animator.StringToHash(to);
            sources.Add(thing);
            return thing;
        }
    }

    [HarmonyPatch(typeof(Prefab), nameof(Prefab.LoadAll))]
    internal static class PrefabLoadAllPatch
    {
        [HarmonyPriority(Priority.Last)] // after Regolith has made its gravel
        private static void Prefix()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { Content.Register(); }
            catch (Exception e) { Plugin.Log.LogError("[Gardens] Registering content failed: " + e); }
            var content = clock.ElapsedMilliseconds;
            GardenPlants.Apply();
            Plugin.Log.LogInfo($"[Gardens] Startup work: content {content} ms, plants {clock.ElapsedMilliseconds - content} ms.");
            Plugin.Log.LogInfo($"[Gardens] Setup by part: {Timing.Report()}.");
        }
    }
}
