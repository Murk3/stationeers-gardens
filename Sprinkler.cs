using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Sound;
using Assets.Scripts.Util;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Objects.Pipes;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The sprinkler is a copy of the passive liquid drain that lets its pipe out at a set rate, turned by a dial (off, 1, 5 or
    /// 20 litres a minute), and holds off while its own column of grid cells already has 5 litres lying in it.
    /// </summary>
    internal static class Sprinkler
    {
        public const string Name = "StructureGardenSprinkler";
        public const string KitName = "ItemKitGardenSprinkler";

        public static readonly int Hash = Animator.StringToHash(Name);
        public static readonly float[] LitresPerMinute = { 0f, 1f, 5f, 20f };
        private const double HoldLitres = 50.0;
        // once full it waits for this level before starting again, or it would flicker on and off a tick at a time
        private const double RestartLitres = 40.0;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PassiveLiquidDrain, System.Runtime.CompilerServices.StrongBox<bool>> Full =
            new System.Runtime.CompilerServices.ConditionalWeakTable<PassiveLiquidDrain, System.Runtime.CompilerServices.StrongBox<bool>>();
        private const int Storeys = 4;

        public static void Register(List<Thing> sources, System.Func<List<Thing>, string, string, Thing> clone)
        {
            var source = sources.FirstOrDefault(p => p != null && p.PrefabName == "ItemLiquidDrain");
            Structure drain = source is Constructor c ? c.BuildStructure
                : source is MultiConstructor m ? m.Constructables.FirstOrDefault(s => s is PassiveLiquidDrain) : null;
            if (!(drain is PassiveLiquidDrain))
            {
                Plugin.Log.LogError($"[Gardens] ItemLiquidDrain does not build a passive liquid drain ({drain?.GetType().Name}): no sprinkler.");
                return;
            }
            var head = clone(sources, drain.PrefabName, Name) as PassiveLiquidDrain;
            var kit = clone(sources, "ItemLiquidDrain", KitName);
            if (head == null || kit == null) return;
            Plugin.Log.LogInfo($"[Gardens] {drain.PrefabName} fits {head.contentType} pipe; the sprinkler is set to fit liquid pipe.");
            head.contentType = Pipe.ContentType.Liquid; // any liquid pipe, plain or insulated
            if (kit is Constructor single) single.BuildStructure = head;
            else if (kit is MultiConstructor multi) multi.Constructables = new List<Structure> { head };
            if (head.BuildStates != null && head.BuildStates.Count > 0 && head.BuildStates[0].Tool != null && kit is Item item)
                head.BuildStates[0].Tool.ToolEntry = item;

            Timing.Mark("sprinkler copies");

            // The dial: its position is the saved, networked "Mode" state. "Activate" says whether water is coming out.
            var dial = new GameObject("GardenDial");
            dial.layer = head.gameObject.layer;
            dial.transform.SetParent(head.transform, false);
            var box = dial.AddComponent<BoxCollider>();
            box.center = SprinklerArt.DialCentre;
            box.size = SprinklerArt.DialSize;
            head.Interactables.RemoveAll(i => i.Action == InteractableType.Mode || i.Action == InteractableType.Activate);
            head.Interactables.Add(State(head, InteractableType.Mode, box));
            head.Interactables.Add(State(head, InteractableType.Activate, null));
            Art.Sprinkler(head, kit, sources, SprinklerArt.Knob);
            Timing.Mark("sprinkler model");
            AddSound(head, sources, SprinklerArt.Nozzle);
            Timing.Mark("sprinkler sound");
            head.gameObject.AddComponent<SprayEffect>();
            Plugin.Log.LogInfo($"[Gardens] Registered {Name} (from {drain.PrefabName}, animator {head.GetComponentInChildren<Animator>(true) != null}) and {KitName} ({kit.GetType().Name}).");
        }

        public static readonly int SoundHash = Animator.StringToHash("GardenSpraySound");

        /// <summary>The vanilla shower's running loop, on the head's own source so it muffles behind walls and in vacuum as the game's sounds do.</summary>
        internal static void AddSound(Structure head, List<Thing> sources, Vector3 at)
        {
            foreach (var thing in sources)
            {
                if (thing == null || thing.AudioEvents == null) continue;
                var loop = thing.AudioEvents.FirstOrDefault(e => e?.ClipsData?.Clips != null && e.ClipsData.Clips.Any(c => c != null && c.name == "Shower_Loop"));
                if (loop == null || loop.Channel < 0 || loop.Channel >= thing.AudioSources.Count) continue;
                var theirs = thing.AudioSources[loop.Channel];
                if (theirs?.AudioSource == null) continue;

                var holder = new GameObject("GardenSound");
                holder.layer = head.gameObject.layer;
                holder.transform.SetParent(head.transform, false);
                holder.transform.localPosition = at;
                var from = theirs.AudioSource;
                var to = holder.AddComponent<AudioSource>();
                to.playOnAwake = false;
                to.outputAudioMixerGroup = from.outputAudioMixerGroup;
                to.volume = from.volume;
                to.pitch = from.pitch;
                to.priority = from.priority;
                to.spatialBlend = from.spatialBlend;
                to.dopplerLevel = from.dopplerLevel;
                to.spread = from.spread;
                to.minDistance = from.minDistance;
                to.maxDistance = from.maxDistance;
                to.rolloffMode = from.rolloffMode;
                if (from.rolloffMode == AudioRolloffMode.Custom)
                    to.SetCustomCurve(AudioSourceCurveType.CustomRolloff, from.GetCustomCurve(AudioSourceCurveType.CustomRolloff));

                head.AudioSources.Add(new GameAudioSource(to)
                {
                    Name = "GardenSound", SpatialCurve = theirs.SpatialCurve, ReverbCurve = theirs.ReverbCurve, OcclusionType = theirs.OcclusionType,
                    LocalMixerGroupHash = theirs.LocalMixerGroupHash, ExternalMixerGroupHash = theirs.ExternalMixerGroupHash,
                    VacuumMixerGroupHash = theirs.VacuumMixerGroupHash, OccludedMixerGroupHash = theirs.OccludedMixerGroupHash,
                    SourceVolume = theirs.SourceVolume, SourcePitch = theirs.SourcePitch
                });
                head.AudioEvents.Add(new GameAudioEvent
                {
                    Name = "GardenSpraySound", NameHash = SoundHash, Channel = head.AudioSources.Count - 1, ClipsData = loop.ClipsData, Parent = head
                });
                Plugin.Log.LogInfo($"[Gardens] Spray sound: {thing.PrefabName}'s loop (looping {loop.ClipsData.Looping}).");
                return;
            }
            Plugin.Log.LogWarning("[Gardens] No prefab plays Shower_Loop: the sprinkler is silent.");
        }

        internal static Interactable State(Thing owner, InteractableType action, Collider collider) => new Interactable
        {
            Parent = owner, Action = action, Collider = collider, JoinInProgressSync = true,
            StringKey = action.ToString(), StringHash = Animator.StringToHash(action.ToString())
        };

        public static int Setting(Thing head) => Mathf.Clamp(head.InteractMode?.State ?? 0, 0, LitresPerMinute.Length - 1);

        /// <summary>Litres, as the tablet shows them (a room shows liquid many times its pipe volume), lying in the sprinkler's cell and the open cells straight below it, where its water falls.</summary>
        private static double Lying(Structure head)
        {
            var cell = AtmosphericsController.World?.GetAtmosphereLocal(head.WorldGrid);
            double litres = 0;
            for (int i = 0; i < Storeys && cell != null; i++)
            {
                litres += cell.TotalVolumeLiquids.ToDouble();
                Atmosphere below = null;
                var open = cell.OpenNeighbors;
                for (int n = 0; n < open.Count; n++)
                    if (open[n].y < cell.WorldGrid.Value.y) below = AtmosphericsController.World.GetAtmosphereLocal(new WorldGrid(open[n]));
                cell = below;
            }
            return litres;
        }

        public static void Tick(PassiveLiquidDrain head, int setting)
        {
            var pipe = head.NetworkAtmosphere;
            float rate = LitresPerMinute[setting];
            var full = Full.GetOrCreateValue(head);
            double lying = Lying(head);
            full.Value = lying >= HoldLitres || (full.Value && lying >= RestartLitres);
            bool spray = rate > 0f && pipe != null && pipe.GasMixture.GetTotalMolesLiquids > MoleQuantity.Zero
                         && head.HasOpenGrid && !full.Value;
            if (spray)
            {
                var litres = new VolumeLitres(rate / 60f * GameManager.GameTickSpeedSeconds);
                var to = AtmosphericsController.World.CloneGlobalAtmosphere(head.WorldGrid, 0L);
                AtmosphereHelper.DrainLiquids(pipe, to, RocketMath.Min(litres, pipe.TotalVolumeLiquids));
            }
            var shown = head.InteractActivate;
            if (shown != null && shown.State != (spray ? 1 : 0)) OnServer.Interact(shown, spray ? 1 : 0);
        }
    }

    [HarmonyPatch(typeof(PassiveLiquidDrain), nameof(PassiveLiquidDrain.OnAtmosphericTick))]
    internal static class SprinklerTickPatch
    {
        private static bool Prefix(PassiveLiquidDrain __instance)
        {
            if (__instance.PrefabHash == Nozzle.Hash)
            {
                Refuge.Fountains.TryAdd(__instance, true);
                Sprinkler.Tick(__instance, Nozzle.Flow(__instance));
            }
            else if (__instance.PrefabHash == Sprinkler.Hash) Sprinkler.Tick(__instance, Sprinkler.Setting(__instance));
            else return true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.InteractWith))]
    internal static class SprinklerDialPatch
    {
        private static bool Prefix(Thing __instance, Interactable interactable, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (__instance.PrefabHash != Sprinkler.Hash || interactable.Action != InteractableType.Mode) return true;
            int next = (Sprinkler.Setting(__instance) + 1) % Sprinkler.LitresPerMinute.Length;
            __result = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = next == 0 ? "Turn off" : $"Set {Sprinkler.LitresPerMinute[next]} L/min" };
            if (doAction) OnServer.Interact(interactable, next);
            __result = __result.Succeed();
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveLiquidDrain), nameof(PassiveLiquidDrain.GetExtendedText))]
    internal static class SprinklerTextPatch
    {
        private static void Postfix(PassiveLiquidDrain __instance, ref StringBuilder __result)
        {
            bool nozzle = __instance.PrefabHash == Nozzle.Hash;
            if (!nozzle && __instance.PrefabHash != Sprinkler.Hash) return;
            if (nozzle) __result.AppendLine(Nozzle.Shapes[Nozzle.Shape(__instance)]);
            int setting = nozzle ? Nozzle.Flow(__instance) : Sprinkler.Setting(__instance);
            __result.AppendLine(setting == 0 ? "Off" : $"{Sprinkler.LitresPerMinute[setting]} L/min{(__instance.Activate == 1 ? ", spraying" : ", waiting")}");
        }
    }

    /// <summary>Drops thrown from the nozzle while liquid is coming out, in the colour of whatever is in the pipe.</summary>
    public class SprayEffect : MonoBehaviour
    {
        private static Material _material;
        /// <summary>How solid a drop is, for the sprinkler and the fountain's bubbler.</summary>
        internal const float DropAlpha = 0.7f;

        /// <summary>Drops catch the light: half way from the liquid's colour to white, or they vanish against the water.</summary>
        internal static Color Drop(Color liquid)
        {
            var colour = Color.Lerp(liquid, Color.white, 0.5f);
            colour.a = DropAlpha;
            return colour;
        }
        private Structure _self;
        private ParticleSystem _drops;
        private Transform _knob;

        private void Update()
        {
            if (_self == null) _self = GetComponent<Structure>();
            if (_self == null || _self.IsCursor || _self.ReferenceId == 0L) return;
            if (_knob == null) _knob = transform.Find(Art.KnobName);
            if (_knob != null) _knob.localRotation = Quaternion.Euler(SprinklerArt.KnobAngles[Sprinkler.Setting(_self)], 0f, 0f);
            bool on = _self.Activate == 1;
            int setting = Sprinkler.Setting(_self);
            Sound(on, setting);
            if (_drops == null)
            {
                if (!on) return;
                _drops = Make();
                Colour();
            }
            if (on) Colour();
            if (on) Strength(setting);
            if (on && !_drops.isEmitting) _drops.Play();
            else if (!on && _drops.isEmitting) _drops.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private static readonly float[] Loudness = { 0f, 0.35f, 0.65f, 1f };

        private void Sound(bool on, int setting)
        {
            var sound = _self.GetAudioEvent(Sprinkler.SoundHash);
            if (sound == null) return;
            sound.UpdatePlayState(on);
            if (on) sound.SetVolumeMultiplier(Loudness[setting]);
        }

        /// <summary>A higher setting throws more drops, further.</summary>
        private void Strength(int setting)
        {
            if (setting <= 0) return;
            var emission = _drops.emission;
            emission.rateOverTime = Drops[setting];
            var main = _drops.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f * Reach[setting], 2.2f * Reach[setting]);
        }

        private static readonly float[] Drops = { 0f, 90f, 260f, 650f };
        private static readonly float[] Reach = { 0f, 0.6f, 1f, 1.4f };

        /// <summary>The game's own liquid colour (the gas framework adds its liquids to it), so acid does not look like water.</summary>
        private void Colour()
        {
            var pipe = (_self as PassiveLiquidDrain)?.NetworkAtmosphere;
            if (pipe == null || pipe.GasMixture.GetTotalMolesLiquids <= MoleQuantity.Zero) return;
            var colour = Atmosphere.GetLiquidColor(pipe.GasMixture);
            if (float.IsNaN(colour.r + colour.g + colour.b)) return;
            var main = _drops.main;
            main.startColor = Drop(colour);
        }

        private ParticleSystem Make()
        {
            var go = new GameObject("GardenSpray");
            go.transform.SetParent(transform, false);
            // just clear of the sprinkler's own collider, or every drop would end as it starts
            go.transform.localPosition = SprinklerArt.Nozzle + SprinklerArt.SprayDirection * 0.03f;
            go.transform.localRotation = Quaternion.LookRotation(SprinklerArt.SprayDirection);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.startColor = new Color(0.8f, 0.9f, 1f, DropAlpha);
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 900;
            var emission = system.emission;
            emission.rateOverTime = 260f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.02f;

            // a drop ends where it meets something solid: a wall, a floor, a mound
            var collision = system.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.lifetimeLoss = 1f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var material = Droplets();
            if (material != null) renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2.2f;
            return system;
        }

        /// <summary>The game's own particle shader (borrowed from one of its effects) with our droplet on it.</summary>
        internal static Material Droplets()
        {
            if (_material != null) return _material;
            // one that blends: the game's cutoff particle shader draws every drop solid, like ink
            var shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended") ?? Shader.Find("Particles/Alpha Blended") ?? Shader.Find("Sprites/Default");
            if (shader == null) { Plugin.Log.LogWarning("[Gardens] No blending shader for the spray."); return null; }
            _material = new Material(shader);
            var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Sprinkler", "droplet.png");
            if (File.Exists(path))
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                ImageConversion.LoadImage(texture, File.ReadAllBytes(path));
                _material.mainTexture = texture;
            }
            Plugin.Log.LogInfo($"[Gardens] Spray uses shader {_material.shader.name}.");
            return _material;
        }
    }

    /// <summary>The raised head reaches past its cell: it still claims only the pipe's own.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CachePrefabBounds))]
    internal static class SprinklerCellPatch
    {
        private static void Postfix(Structure __instance)
        {
            if (__instance.PrefabHash != Sprinkler.Hash && __instance.PrefabHash != Nozzle.Hash) return;
            __instance.Bounds = new Bounds(Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f));
            __instance.GridBounds = new GridBounds(__instance);
            // as the drain's own, the centre is up in the head (which cell it is in: see Cells)
            __instance.Bounds.center = new Vector3(0f, 0.07f, 0f);
        }
    }

    /// <summary>Where the art pass put the dial and the nozzle, in the head's own frame.</summary>
    internal static class SprinklerArt
    {
        // the head stands this far up on a short riser, so that a floor laid round the pipe does not cover its dial
        public const float Riser = 0.13f;
        public static readonly Vector3 Knob = new Vector3(0.136f, 0.075f + Riser, 0f);
        /// <summary>The knob's turn about its axis for off, 1, 5 and 20 litres, pointing at the marks on the housing.</summary>
        public static readonly float[] KnobAngles = { -60f, -20f, 20f, 60f };
        // The click area reaches just past the head's own box (x 0.166), or the box would take every click.
        public static readonly Vector3 DialCentre = new Vector3(0.158f, 0.075f + Riser, 0f);
        public static readonly Vector3 DialSize = new Vector3(0.046f, 0.1f, 0.1f);
        public static readonly Vector3 Nozzle = new Vector3(0f, 0.25f + Riser, 0f);
        public static readonly Vector3 SprayDirection = Vector3.up;
    }
}
