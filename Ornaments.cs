using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// Garden ornaments: ten shapes, chosen with the mouse wheel, from two kits. The plain kit's start in the game's grey
    /// paint and can be sprayed; the gaze kit's wear its metallic silver paint, polished to mirror what is
    /// round them, and cannot. They are copies of a small table,
    /// which has no behaviour of its own. Each stands on one small grid cell; the tall ones on two, one above the other.
    /// </summary>
    internal static class Ornaments
    {
        public const string KitName = "ItemKitGardenOrnament";
        public const string GazeKitName = "ItemKitGardenGazeOrnament";
        private const string Prefix = "StructureGardenOrnament";
        private const string GazePrefix = "StructureGardenGaze";

        // shape and cells high
        private static readonly (string Shape, int Cells)[] Shapes =
        {
            ("BallSmall", 1), ("BallMedium", 1), ("BallLarge", 1), ("Dodecahedron", 1),
            ("Faceted", 1), ("Cube", 1), ("Cubes", 2), ("Frames", 2), ("Ring", 2), ("Monolith", 2),
        };

        private static readonly Dictionary<int, int> CellsHigh = new Dictionary<int, int>();

        public static bool Is(Thing thing, out int cells)
        {
            cells = 0;
            return thing != null && CellsHigh.TryGetValue(thing.PrefabHash, out cells);
        }

        public static void Register(List<Thing> sources, Func<List<Thing>, string, string, Thing> clone)
        {
            var donorKit = sources.OfType<MultiConstructor>().FirstOrDefault(p => p.PrefabName == "ItemKitTables");
            var donor = donorKit?.Constructables.FirstOrDefault(s => s != null && s.PrefabName.Contains("Single"))
                        ?? donorKit?.Constructables.FirstOrDefault(s => s != null);
            if (donor == null)
            {
                Plugin.Log.LogError("[Gardens] No table kit to build the ornaments from.");
                return;
            }
            var grey = GameManager.GetColorSwatch("ColorGray")?.Normal;
            var silver = (sources.FirstOrDefault(p => p != null && p.PrefabName == "ItemSprayCanMetallicSilver") as SprayCan)?.PaintMaterial;
            if (grey == null)
            {
                Plugin.Log.LogError("[Gardens] The game's grey paint was not found: no ornaments.");
                return;
            }
            Register(sources, clone, donorKit, donor, KitName, Prefix, grey, true);
            if (silver != null) Register(sources, clone, donorKit, donor, GazeKitName, GazePrefix, Mirror(silver), false);
            else Plugin.Log.LogError("[Gardens] The game's metallic silver paint was not found: no gaze ornaments.");
        }

        /// <summary>The metallic silver paint, polished smooth enough to show what it reflects (see Reflection.cs).</summary>
        private static Material Mirror(Material silver)
        {
            var sheen = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "GardenSheen" };
            sheen.SetPixels32(Enumerable.Repeat(new Color32(250, 250, 250, 245), 16).ToArray()); // metallic in red, smoothness in alpha
            sheen.Apply();
            var material = new Material(silver) { name = "GardenPolishedSilver" };
            material.SetTexture("_MetallicGlossMap", sheen);
            material.SetFloat("_Metallic", 1f);
            material.SetFloat("_Glossiness", 0.95f);
            material.SetFloat("_GlossMapScale", 1f);
            material.EnableKeyword("_METALLICGLOSSMAP");
            return material;
        }

        private static void Register(List<Thing> sources, Func<List<Thing>, string, string, Thing> clone, MultiConstructor donorKit, Structure donor,
            string kitName, string prefix, Material look, bool paintable)
        {
            var kit = clone(sources, donorKit.PrefabName, kitName) as MultiConstructor;
            if (kit == null) return;
            var built = new List<Structure>();
            foreach (var shape in Shapes)
            {
                if (!Art.HasStructureModel("Ornament_" + shape.Shape)) continue;
                var piece = clone(sources, donor.PrefabName, prefix + shape.Shape) as Structure;
                if (piece == null) continue;
                Art.Ornament(piece, "Ornament_" + shape.Shape, look);
                piece.PaintableMaterial = paintable ? look : null;
                if (piece.BuildStates != null && piece.BuildStates.Count > 0 && piece.BuildStates[0].Tool != null)
                {
                    piece.BuildStates[0].Tool.ToolEntry = kit;
                    piece.BuildStates[0].Tool.EntryQuantity = 1;
                }
                if (!paintable) piece.gameObject.AddComponent<GazeReflection>();
                CellsHigh[piece.PrefabHash] = shape.Cells;
                built.Add(piece);
            }
            if (built.Count == 0)
            {
                Plugin.Log.LogError($"[Gardens] No ornament models: {kitName} is not offered.");
                sources.Remove(kit);
                return;
            }
            kit.Constructables = built;
            kit.PaintableMaterial = null; // a placed piece takes its kit's colour if the kit has one: ours start as built
            Art.Kit(kit, sources);
            Plugin.Log.LogInfo($"[Gardens] Registered {kitName} with {built.Count} shapes (from {donor.PrefabName}, {donor.BuildStates?.Count ?? 0} build stage(s)).");
        }
    }

    /// <summary>The game rebuilds a prefab's cells from its drawn shape after registration: one column, one or two cells high.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CachePrefabBounds))]
    internal static class OrnamentCellsPatch
    {
        private static void Postfix(Structure __instance)
        {
            if (!Ornaments.Is(__instance, out int high)) return;
            __instance.Bounds = new Bounds(Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f));
            __instance.GridBounds = new GridBounds(__instance);
            var first = __instance.GridBounds._gridsSmall[0];
            var cells = new Grid3[high];
            for (int i = 0; i < high; i++)
            {
                var cell = new Grid3(0f, i * 5f, 0f);
                cell += first;
                cells[i] = cell;
            }
            __instance.GridBounds._gridsSmall = cells;
        }
    }
}
