using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The second building step, as a frame takes its steel sheets: the kit marks the piece out (bare edging), and gravel
    /// added by hand finishes it. The pickaxe digs the gravel back out; the empty formwork comes up with the tool the vanilla piece uses, giving the kit back.
    /// </summary>
    internal static class Fill
    {
        private static readonly MethodInfo Copy = AccessTools.Method(typeof(object), "MemberwiseClone");

        /// <param name="model">the art pass's model for the unfilled stage</param>
        public static void Add(Structure piece, Item gravel, Item dig, int amount, string model)
        {
            var first = piece.BuildStates[0];
            var full = (BuildState)Copy.Invoke(first, null);
            full.Tool = new ToolUse
            {
                ToolEntry = gravel,
                EntryQuantity = amount,
                EntryTime = 2f,
                ToolExit = dig, // the nearest thing to a shovel; the empty formwork keeps the kit's own removal tool
                ExitTime = first.Tool.ExitTime
            };
            first.Tool.EntryQuantity = 1; // one kit marks out one piece

            // The game switches each state's listed colliders off in every other state, so two states cannot share a list.
            foreach (var c in first.Colliders) if (c != null) c.enabled = true;
            first.Colliders = new List<Collider>();
            full.Colliders = new List<Collider>();
            full.Interactables = new List<Interactable>();
            full.RendererInstance = null;
            first.RenderMode = BuildStateRenderMode.OnMyState;
            full.RenderMode = BuildStateRenderMode.OnMyState;

            Art.Formwork(piece, model);

            piece.BuildStates.Add(full);
            Plugin.Log.LogInfo($"[Gardens] {piece.PrefabName}: finished with {amount} x {gravel.PrefabName}; dug out with {dig.PrefabName}; formwork removed with {(first.Tool.ToolExit == null ? "none" : first.Tool.ToolExit.PrefabName)}.");
        }
    }
}
