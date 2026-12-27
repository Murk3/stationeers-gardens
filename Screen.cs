using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>
    /// A bamboo screen, mounted as wall cladding is: a kit puts up an empty frame, four canes added by hand fill it. It
    /// lets air through, filled or not.
    /// </summary>
    internal static class Screen
    {
        public const string Name = "StructureGardenScreen";
        public const string KitName = "ItemKitGardenScreen";
        private const int Canes = 4;

        public static void Register(List<Thing> sources, Func<List<Thing>, string, string, Thing> clone)
        {
            var screen = clone(sources, "StructureCompositeCladdingPanel", Name) as Structure;
            var kit = clone(sources, "ItemKitCompositeCladding", KitName) as MultiConstructor;
            if (screen == null || kit == null) return;
            var first = screen.BuildStates != null && screen.BuildStates.Count > 0 ? screen.BuildStates[0] : null;
            if (first?.Tool == null)
            {
                Plugin.Log.LogError($"[Gardens] {Name}: the cladding it copies has no build step.");
                return;
            }
            kit.Constructables = new List<Structure> { screen };
            first.Tool.ToolEntry = kit;
            Art.Screen(screen);
            // the canes are a plant, which does not exist until the data files are read: HoldCanes puts them in then
            Fill.Add(screen, kit, first.Tool.ToolExit, Canes, "Screen_Panel_Frame");
            foreach (var state in screen.BuildStates)
            {
                state.BlockAir = false;
                state.AlwaysBlockAir = false;
            }
            screen.PaintableMaterial = null; // it is bamboo
            AccessTools.Field(typeof(Structure), "alwaysCastShadows").SetValue(screen, true);
            Art.Kit(kit, sources);
            Plugin.Log.LogInfo($"[Gardens] Registered {Name} and {KitName}.");
        }

        public static void HoldCanes(Item cane)
        {
            var screen = Prefab.Find<Structure>(Name);
            if (screen == null || screen.BuildStates.Count < 2 || screen.BuildStates[1].Tool.ToolEntry == cane) return;
            screen.BuildStates[1].Tool.ToolEntry = cane;
            Plugin.Log.LogInfo($"[Gardens] {Name}: filled with {Canes} x {cane.PrefabName}.");
        }
    }
}
