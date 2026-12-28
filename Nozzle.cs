using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Objects.Pipes;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The open nozzle, for water features of the player's own building: fitted and fed as the sprinkler is, with the same
    /// dial and the same 50 litre stop, and a screwdriver choosing a bubbler, a jet or a spout. The water falls into the room.
    /// </summary>
    internal static class Nozzle
    {
        public const string Name = "StructureGardenNozzle";
        public const string KitName = "ItemKitGardenNozzle";
        public static readonly int Hash = Animator.StringToHash(Name);
        public static readonly string[] Shapes = { "Bubbler", "Jet (low)", "Jet (full)", "Spout" };

        public static void Register(List<Thing> sources, System.Func<List<Thing>, string, string, Thing> clone)
        {
            var source = sources.FirstOrDefault(p => p != null && p.PrefabName == "ItemLiquidDrain");
            Structure drain = source is Constructor c ? c.BuildStructure
                : source is MultiConstructor m ? m.Constructables.FirstOrDefault(s => s is PassiveLiquidDrain) : null;
            if (!(drain is PassiveLiquidDrain)) return; // the sprinkler has already said so
            var head = clone(sources, drain.PrefabName, Name) as PassiveLiquidDrain;
            var kit = clone(sources, "ItemLiquidDrain", KitName);
            if (head == null || kit == null) return;
            head.contentType = Pipe.ContentType.Liquid;
            if (kit is Constructor single) single.BuildStructure = head;
            else if (kit is MultiConstructor multi) multi.Constructables = new List<Structure> { head };
            if (head.BuildStates != null && head.BuildStates.Count > 0 && head.BuildStates[0].Tool != null && kit is Item item)
                head.BuildStates[0].Tool.ToolEntry = item;

            // Mode is the shape (screwdriver on the nozzle), Button1 the dial, Activate whether water is coming out
            var dial = Box(head, "GardenDial", SprinklerArt.DialCentre, SprinklerArt.DialSize);
            var tip = Box(head, "GardenTip", SprinklerArt.Nozzle, new Vector3(0.1f, 0.09f, 0.1f));
            head.Interactables.RemoveAll(i => i.Action == InteractableType.Mode || i.Action == InteractableType.Activate
                                              || i.Action == InteractableType.Button1);
            head.Interactables.Add(Sprinkler.State(head, InteractableType.Mode, tip));
            head.Interactables.Add(Sprinkler.State(head, InteractableType.Button1, dial));
            head.Interactables.Add(Sprinkler.State(head, InteractableType.Activate, null));
            Art.Sprinkler(head, kit, sources, SprinklerArt.Knob, "Nozzle_Head", "Nozzle_Dial");
            Sprinkler.AddSound(head, sources, SprinklerArt.Nozzle);
            head.gameObject.AddComponent<NozzleEffect>();
            Plugin.Log.LogInfo($"[Gardens] Registered {Name} (from {drain.PrefabName}) and {KitName} ({kit.GetType().Name}).");
        }

        private static Collider Box(Thing head, string name, Vector3 centre, Vector3 size)
        {
            var go = new GameObject(name);
            go.layer = head.gameObject.layer;
            go.transform.SetParent(head.transform, false);
            var box = go.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            return box;
        }

        private static Interactable Find(Thing head, InteractableType action) => head.Interactables.FirstOrDefault(i => i.Action == action);

        public static int Flow(Thing head) => Mathf.Clamp(Find(head, InteractableType.Button1)?.State ?? 0, 0, Sprinkler.LitresPerMinute.Length - 1);

        public static int Shape(Thing head) => Mathf.Clamp(head.InteractMode?.State ?? 0, 0, Shapes.Length - 1);
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.InteractWith))]
    internal static class NozzlePatch
    {
        private static bool Prefix(Thing __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (__instance.PrefabHash != Nozzle.Hash) return true;
            if (interactable.Action == InteractableType.Button1)
            {
                int next = (Nozzle.Flow(__instance) + 1) % Sprinkler.LitresPerMinute.Length;
                __result = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = next == 0 ? "Turn off" : $"Set {Sprinkler.LitresPerMinute[next]} L/min" };
                if (doAction) OnServer.Interact(interactable, next);
                __result = __result.Succeed();
                return false;
            }
            if (interactable.Action == InteractableType.Mode)
            {
                int next = (Nozzle.Shape(__instance) + 1) % Nozzle.Shapes.Length;
                __result = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = Nozzle.Shapes[next] + " (screwdriver)" };
                if (!(interaction.SourceSlot?.Get() is Assets.Scripts.Objects.Items.Screwdriver)) __result = __result.Fail();
                else
                {
                    if (doAction) OnServer.Interact(interactable, next);
                    __result = __result.Succeed();
                }
                return false;
            }
            return true;
        }
    }

    /// <summary>The water of a placed nozzle.</summary>
    public class NozzleEffect : MonoBehaviour
    {
        private static readonly float[] Loudness = { 0f, 0.35f, 0.65f, 1f };
        private Structure _self;
        private ParticleSystem _flow;
        private int _shape = -1;

        private void Update()
        {
            if (_self == null) _self = GetComponent<Structure>();
            if (_self == null || _self.IsCursor || _self.ReferenceId == 0L || GameManager.IsBatchMode) return;
            if (_self is Device device) Refuge.Fountains.TryAdd(device, true);
            bool on = _self.Activate == 1;
            var sound = _self.GetAudioEvent(Sprinkler.SoundHash);
            if (sound != null)
            {
                sound.UpdatePlayState(on);
                if (on) sound.SetVolumeMultiplier(Loudness[Nozzle.Flow(_self)]);
            }

            int shape = Nozzle.Shape(_self);
            if (shape != _shape)
            {
                _shape = shape;
                if (_flow != null) Destroy(_flow.gameObject);
                _flow = null;
            }
            if (_flow == null)
            {
                if (!on) return;
                var mouth = SprinklerArt.Nozzle + Vector3.up * 0.03f; // just clear of the fitting's own collider
                _flow = _shape == 0 ? Flows.Bubble(transform, mouth)
                    : _shape == 3 ? Flows.Spout(transform, mouth, Vector3.left, Flows.FallTime(0.63f)) // away from the dial
                    : Flows.Jet(transform, mouth, _shape == 1);
                Flows.Collide(_flow);
            }
            if (on) Colour();
            if (on && !_flow.isEmitting) _flow.Play();
            else if (!on && _flow.isEmitting) _flow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void OnDestroy()
        {
            if (_self is Device device) Refuge.Fountains.TryRemove(device, out _);
        }

        /// <summary>The colour of whatever is in the pipe, as the sprinkler shows it.</summary>
        private void Colour()
        {
            var pipe = (_self as PassiveLiquidDrain)?.NetworkAtmosphere;
            if (pipe == null || pipe.GasMixture.GetTotalMolesLiquids <= MoleQuantity.Zero) return;
            var colour = Atmosphere.GetLiquidColor(pipe.GasMixture);
            if (float.IsNaN(colour.r + colour.g + colour.b)) return;
            var main = _flow.main;
            main.startColor = SprayEffect.Drop(colour);
        }
    }
}
