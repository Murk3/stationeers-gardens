using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Sound;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Objects.Pipes;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The small garden fountain: a 1 x 1 m basin holding its own water, filled from a liquid pipe, with a 10 W pump
    /// working a bubbler. It is a copy of the vanilla liquid volume pump (for its power, switch and pipe inlet) with an
    /// internal tank. The basin is open: its headspace mixes with the room, so the game's own evaporation applies.
    /// </summary>
    internal static class Fountain
    {
        public const string Name = "StructureGardenFountain";
        public const string KitName = "ItemKitGardenFountain";

        public const string LargeName = "StructureGardenFountainLarge";
        private const double FillPerTick = 1.0; // pipe litres a tick
        private const int KitsForLarge = 3;

        /// <summary>A solid part a fountain is built with, chosen on the mousewheel with its shape.</summary>
        internal enum Extra { None, Bowls, Spout }

        /// <summary>
        /// What differs between the fountains. All keep the pump, inlet and cable port in the same corner cell; the curved
        /// all have their button on top of the pump housing. Positions are in the fountain's own frame, floor level.
        /// </summary>
        internal sealed class Shape
        {
            public string Name, Basin, Stones, Water, Bowls;
            public Extra Fitted;
            public Vector3 Middle;              // where the nozzle stands and the water is drawn from
            public Vector3 StonesShift;         // the square fountains' stones, moved to this one's middle
            public Vector2 Size;                // the footprint in metres, x and z
            public double Fill, Tank, Needs;    // litres
            public float Watts, Area, Inside;   // Inside: how wide the water's rings may spread
            public int Kits;
            public Vector3 Button;
            public Vector2[] Outline;           // the water's edge about the middle; null for a square
            public Vector3[] Lilies;            // about the middle
            public float LowerRim, LowerHeight, UpperRim, UpperHeight, Finial; // the tiered bowls
            public float WallSide = 1f;         // which way along z the back edge and the spout's wall lie
            public float Back => WallSide > 0f ? Size.y - 0.25f - Middle.z : Middle.z + 0.25f; // from the middle to it
        }

        private static readonly Vector3 SquareButton = FountainArt.Button;
        private static readonly Vector3[] OneLily = { new Vector3(0.19f, 0f, 0.19f) };
        private static readonly Vector3[] FourLilies = { new Vector3(0.55f, 0f, 0.55f), new Vector3(-0.55f, 0f, 0.55f), new Vector3(0.55f, 0f, -0.55f), new Vector3(-0.55f, 0f, -0.55f) };
        private static readonly Vector3[] RoundOneLily = { new Vector3(0.14f, 0f, 0.14f) };
        private static readonly Vector3[] RoundFourLilies = { new Vector3(0.4f, 0f, 0.4f), new Vector3(-0.4f, 0f, 0.4f), new Vector3(0.4f, 0f, -0.4f), new Vector3(-0.4f, 0f, -0.4f) };

        // a size's pump and bowls, at a given area of water; depth is the same in all of them, so litres go with area
        private static Shape Sized(bool large, string name, string basin, string water, float area, double fill) => new Shape
        {
            Name = name, Basin = basin, Water = water, Area = area, Fill = fill, Tank = fill * 1.25, Needs = fill * 0.2,
            Stones = large ? "Fountain_Large_Bubbler" : "Fountain_Bubbler", Bowls = large ? "Fountain_Large_Bowls" : "Fountain_Bowls",
            Middle = large ? new Vector3(0.5f, 0f, 0.5f) : new Vector3(0.25f, 0f, 0.25f), Size = large ? new Vector2(1.5f, 1.5f) : new Vector2(1f, 1f), // the cells claimed: the large basins run into the walls past them
            Watts = large ? 80f : 10f, Kits = large ? KitsForLarge : 1, Button = SquareButton, Lilies = large ? FourLilies : OneLily,
            LowerRim = large ? 0.34f : 0.18f, LowerHeight = large ? 0.55f : 0.46f, UpperRim = large ? 0.20f : 0.10f,
            UpperHeight = large ? 0.82f : 0.62f, Finial = large ? 0.90f : 0.68f
        };

        private static Shape Fit(Shape shape, Extra extra)
        {
            shape.Fitted = extra;
            shape.Name += extra == Extra.Bowls ? "Tiered" : extra == Extra.Spout ? "Spout" : "";
            return shape;
        }

        private static Shape Square(bool large, Extra extra)
        {
            var shape = large ? Sized(true, LargeName, "Fountain_Large_Basin", "Fountain_Large_Water", 4f, 400)
                              : Sized(false, Name, "Fountain_Basin", "Fountain_Water", 1f, 100);
            shape.Inside = large ? 1.57f : 0.79f;
            shape.WallSide = -1f; // the pump is the back: the spout hangs on that side
            return Fit(shape, extra);
        }

        private static Shape Round(bool large, Extra extra)
        {
            var shape = large ? Sized(true, Name + "RoundLarge", "Fountain_Round_Large_Basin", "Fountain_Round_Large_Water", 3.14f, 314)
                              : Sized(false, Name + "Round", "Fountain_Round_Basin", "Fountain_Round_Water", 0.785f, 79);
            float inner = large ? 0.785f : 0.395f;
            shape.Inside = inner * 2f;
            shape.Outline = Arc(Vector2.zero, inner, 0f, 360f, 40);
            shape.Lilies = large ? RoundFourLilies : RoundOneLily;
            return Fit(shape, extra);
        }

        // half the large circle, its flat side at the back (-Z) with the pump housing on it
        private static Shape Semi(Extra extra)
        {
            var shape = Sized(false, Name + "Semi", "Fountain_Semi_Basin", "Fountain_Semi_Water", 1.57f, 157);
            shape.Middle = new Vector3(0.5f, 0f, 0.05f);
            shape.StonesShift = shape.Middle - new Vector3(0.25f, 0f, 0.25f);
            shape.Size = new Vector2(1.5f, 1f);
            shape.Watts = 40f;
            shape.Kits = 2;
            shape.Inside = 0.65f;
            shape.WallSide = -1f;
            // the flat side, 0.09 past the curve's centre at (0.5, -0.375), both seen from the middle
            float flat = Mathf.Asin(0.09f / 0.785f) * Mathf.Rad2Deg;
            shape.Outline = Arc(new Vector2(0f, -0.425f), 0.785f, flat, 180f - flat, 24);
            shape.Lilies = new[] { new Vector3(-0.45f, 0f, -0.1f), new Vector3(0.45f, 0f, -0.1f) };
            return Fit(shape, extra);
        }

        // a quarter of the large circle, its right angle at the pump housing
        private static Shape Quarter()
        {
            var shape = Sized(false, Name + "Quarter", "Fountain_Quarter_Basin", "Fountain_Quarter_Water", 0.785f, 79);
            shape.Middle = new Vector3(0.23f, 0f, 0.23f);
            shape.StonesShift = shape.Middle - new Vector3(0.25f, 0f, 0.25f);
            shape.Inside = 0.42f;
            shape.WallSide = -1f;
            float flat = Mathf.Asin(0.091f / 0.895f) * Mathf.Rad2Deg;
            var edge = new List<Vector2> { new Vector2(-0.389f, -0.389f) };
            edge.AddRange(Arc(new Vector2(-0.48f, -0.48f), 0.895f, flat, 90f - flat, 16));
            shape.Outline = edge.ToArray();
            shape.Lilies = new[] { new Vector3(0.2f, 0f, -0.11f) };
            return Fit(shape, Extra.None);
        }

        private static Vector2[] Arc(Vector2 centre, float radius, float from, float to, int steps)
        {
            var points = new List<Vector2>();
            bool whole = to - from >= 360f;
            for (int i = 0; i < (whole ? steps : steps + 1); i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                points.Add(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
            return points.ToArray();
        }

        /// <summary>Every fountain, in the mousewheel's order.</summary>
        public static readonly Shape[] All =
        {
            Square(false, Extra.None), Square(true, Extra.None), Square(false, Extra.Bowls), Square(true, Extra.Bowls),
            Square(false, Extra.Spout), Square(true, Extra.Spout),
            Round(false, Extra.None), Round(true, Extra.None), Round(false, Extra.Bowls), Round(true, Extra.Bowls),
            Semi(Extra.None), Semi(Extra.Spout), Quarter()
        };

        private static readonly Dictionary<int, Shape> ByHash = All.ToDictionary(x => Animator.StringToHash(x.Name));

        public static Shape Of(Thing thing) => thing != null && ByHash.TryGetValue(thing.PrefabHash, out var shape) ? shape : null;

        public static void Register(List<Thing> sources, System.Func<List<Thing>, string, string, Thing> clone)
        {
            var pumps = sources.OfType<VolumePump>().Where(p => p.OpenEnds != null && p.OpenEnds.Any(c => c.ConnectionType == NetworkType.PipeLiquid)).ToList();
            var donor = pumps.FirstOrDefault(p => p.PrefabName == "StructureLiquidVolumePump") ?? pumps.FirstOrDefault(p => !p.PrefabName.Contains("Turbo"));
            var donorKit = donor == null ? null : sources.FirstOrDefault(p => p is Constructor c && c.BuildStructure == donor
                                                                           || p is MultiConstructor m && m.Constructables.Contains(donor));
            if (donorKit == null)
            {
                Plugin.Log.LogError($"[Gardens] No liquid volume pump and kit to build the fountain from (pump {donor?.PrefabName ?? "none"}).");
                return;
            }
            var shapes = All.Where(x => Art.HasFountainModel(x.Basin)).ToList();
            // the mousewheel needs a kit that offers several things: if the pump's does not, copy one that does
            if (shapes.Count > 1 && !(donorKit is MultiConstructor))
                donorKit = sources.OfType<MultiConstructor>().FirstOrDefault(p => p.PrefabName.StartsWith("ItemKit")) ?? donorKit;

            var kit = clone(sources, donorKit.PrefabName, KitName);
            if (kit == null) return;
            var built = new List<Structure>();
            foreach (var shape in shapes)
            {
                if (built.Count > 0 && !(kit is MultiConstructor))
                {
                    Plugin.Log.LogError("[Gardens] No kit with a choice of pieces: only the small fountain.");
                    break;
                }
                if (clone(sources, donor.PrefabName, shape.Name) is VolumePump piece) built.Add(piece);
            }
            if (built.Count == 0) return;
            if (kit is Constructor single) single.BuildStructure = built[0];
            else if (kit is MultiConstructor multi) multi.Constructables = built;
            if (kit is Stackable stack && stack.MaxQuantity < KitsForLarge) stack.MaxQuantity = 10;

            foreach (VolumePump piece in built)
            {
                var shape = Of(piece);
                if (piece.BuildStates != null && piece.BuildStates.Count > 0 && piece.BuildStates[0].Tool != null && kit is Item item)
                {
                    piece.BuildStates[0].Tool.ToolEntry = item;
                    piece.BuildStates[0].Tool.EntryQuantity = shape.Kits;
                }
                Ports(piece);
                Switch(piece, shape);
                Choice(piece, shape);
                Unlit(piece);
                Art.Fountain(piece, piece == built[0] ? kit : null, sources, shape);
                Sprinkler.AddSound(piece, sources, FountainArt.Nozzle(shape));
                piece.gameObject.AddComponent<FountainEffect>();
                Pond.AddSlots(piece, shape, sources);
                piece.gameObject.AddComponent<PondLights>();
            }
            Plugin.Log.LogInfo($"[Gardens] Registered {built.Count} fountains (from {donor.PrefabName}) and {KitName} (from {donorKit.PrefabName}, {kit.GetType().Name}).");
        }

        /// <summary>
        /// The inlet on the -X face, one combined power and data port on the -Z face (so logic can switch it), no outlet. A
        /// connection looks into the machine.
        /// </summary>
        private static void Ports(VolumePump head)
        {
            head.OpenEnds.RemoveAll(c => c.ConnectionRole == ConnectionRole.Output);
            head.OutputConnection = null;
            var electric = head.OpenEnds.Where(c => (c.ConnectionType & NetworkType.PowerAndData) != 0 && c.Transform != null).ToList();
            var port = electric.FirstOrDefault(c => (c.ConnectionType & NetworkType.Power) != 0) ?? electric.FirstOrDefault();
            if (port == null) Plugin.Log.LogError("[Gardens] The pump has no cable port: the fountain cannot be powered.");
            else
            {
                head.OpenEnds.RemoveAll(c => c != port && electric.Contains(c));
                port.ConnectionType = NetworkType.PowerAndData;
                Place(port.Transform, FountainArt.Power, Vector3.forward);
            }
            foreach (var end in head.OpenEnds)
                if (end.ConnectionType == NetworkType.PipeLiquid && end.Transform != null) Place(end.Transform, FountainArt.Inlet, Vector3.right);
            Plugin.Log.LogInfo("[Gardens] Fountain ports: " + string.Join("; ", head.OpenEnds.Where(c => c.Transform != null)
                .Select(c => $"{c.ConnectionType}/{c.ConnectionRole} at {head.transform.InverseTransformPoint(c.Transform.position):0.00}")) + ".");

            void Place(Transform t, Vector3 at, Vector3 into)
            {
                t.position = head.transform.TransformPoint(at);
                t.rotation = head.transform.rotation * Quaternion.LookRotation(into, Vector3.up);
            }
        }

        /// <summary>
        /// The centrepiece is the saved, networked "Mode" state, so logic can set it; by hand it takes a screwdriver on the
        /// centrepiece.
        /// </summary>
        private static void Choice(VolumePump head, Shape shape)
        {
            var go = new GameObject("GardenCentrepiece");
            go.layer = head.gameObject.layer;
            go.transform.SetParent(head.transform, false);
            BoxCollider box = null;
            if (shape.Fitted == Extra.None) // the built-in bowls and spout are the fountain's one setting
            {
                box = go.AddComponent<BoxCollider>();
                // stands a little proud of the basin's box, or that would take every click
                box.center = new Vector3(shape.Middle.x, -0.06f + FountainArt.Raise + FountainArt.Lift, shape.Middle.z);
                box.size = new Vector3(0.3f, 0.16f, 0.3f);
            }
            head.Interactables.RemoveAll(i => i.Action == InteractableType.Mode || i.Action == InteractableType.Activate);
            head.Interactables.Add(Sprinkler.State(head, InteractableType.Mode, box));
            head.Interactables.Add(Sprinkler.State(head, InteractableType.Activate, null)); // frozen: see Fountain.Judge
        }

        /// <summary>
        /// The pump lights its parts by swapping materials into places its own model has and ours does not, which threw as
        /// the fountain was placed and left it half built: take those switchers off.
        /// </summary>
        private static void Unlit(VolumePump head)
        {
            foreach (var c in head.GetComponentsInChildren<Effects.MaterialChanger>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in head.GetComponentsInChildren<Effects.StateMaterialChanger>(true)) UnityEngine.Object.DestroyImmediate(c);
        }

        /// <summary>The pump's own colliders give way to the basin's box and a click area on the on/off button.</summary>
        private static void Switch(VolumePump head, Shape shape)
        {
            var ports = new HashSet<Collider>(head.OpenEnds.Where(c => c.Collider != null).Select(c => c.Collider));
            foreach (var old in head.GetComponentsInChildren<Collider>(true))
                if (!ports.Contains(old)) old.enabled = false;

            // solid where it is drawn: the basin's own model, rim, walls, floor and pump housing
            var basin = new GameObject("GardenBasin");
            basin.layer = head.gameObject.layer;
            basin.transform.SetParent(head.transform, false);
            basin.AddComponent<MeshCollider>().sharedMesh = Art.FountainModel(shape.Basin, FountainArt.Lift);
            var button = Box("GardenSwitch", shape.Button, new Vector3(0.14f, 0.06f, 0.1f));
            var onOff = head.Interactables.FirstOrDefault(i => i.Action == InteractableType.OnOff);
            if (onOff != null) onOff.Collider = button;
            else Plugin.Log.LogWarning("[Gardens] The pump has no on/off interactable: the fountain cannot be switched.");

            BoxCollider Box(string name, Vector3 centre, Vector3 size)
            {
                var go = new GameObject(name);
                go.layer = head.gameObject.layer;
                go.transform.SetParent(head.transform, false);
                var box = go.AddComponent<BoxCollider>();
                box.center = centre;
                box.size = size;
                return box;
            }
        }

        public static bool Is(Thing thing) => Of(thing) != null;

        public static double Held(Thing head) => head.InternalAtmosphere?.TotalVolumeLiquids.ToDouble() ?? 0;

        public static bool Running(Device head) => head.OnOff && head.Powered && Held(head) >= (Of(head)?.Needs ?? 0) && !Frozen(head) && !Damaged(head);

        /// <summary>Half health, taken by each freeze; it stays off until repaired, and a second freeze finishes it.</summary>
        private const float FreezeDamage = 0.5f;

        public static bool Damaged(Thing head) =>
            head.IsBroken || (head.DamageState != null && head.DamageState.Total >= head.DamageState.MaxDamage * FreezeDamage - 0.01f);

        /// <summary>
        /// Frozen or not is decided by the host alone and kept in the "Activate" state, which is saved and sent to every player.
        /// </summary>
        public static bool Frozen(Thing head) => head.InteractActivate?.State == 1 && Held(head) > 0.01;

        // the host's own note of its decision, as the state is only set a frame later: 0 not read back yet, 1 thawed, 2 frozen
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Thing, System.Runtime.CompilerServices.StrongBox<int>> Seen =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Thing, System.Runtime.CompilerServices.StrongBox<int>>();

        /// <summary>
        /// Once a tick on the host. Frozen at the liquid's own freezing point (the game's figure for whatever is in the basin);
        /// once frozen it has to be 1 K above that to thaw, or evaporative cooling would flick it back and forth. Each fresh
        /// freeze does its damage.
        /// </summary>
        private static bool Judge(Thing head, Atmosphere tank)
        {
            var water = tank.GasMixture; // a copy
            double liquid = water.GetTotalMolesLiquids.ToDouble();
            if (liquid <= 0.01) return false;
            var flag = head.InteractActivate;
            var seen = Seen.GetOrCreateValue(head);
            if (seen.Value == 0) seen.Value = flag?.State == 1 ? 2 : 1;
            bool was = seen.Value == 2;
            if (was) water.RemoveEnergy(new MoleEnergy(water.HeatCapacity.ToDouble() * 1.0));
            bool frozen = water.CheckForFreezing(Chemistry.ArmstrongLimit).GetTotalMolesLiquids.ToDouble() > liquid * 0.5;
            if (frozen && !was && head.DamageState != null)
                head.DamageState.Damage(ChangeDamageType.Increment, head.DamageState.MaxDamage * FreezeDamage, DamageUpdateType.Brute);
            seen.Value = frozen ? 2 : 1;
            if (flag != null && flag.State != (frozen ? 1 : 0)) OnServer.Interact(flag, frozen ? 1 : 0);
            return frozen;
        }

        public static void Tick(VolumePump head)
        {
            var tank = head.InternalAtmosphere;
            if (tank == null) return;
            Refuge.Fountains.TryAdd(head, true);

            var pipe = head.InputNetwork?.Atmosphere;
            var shape = Of(head);
            double room = shape.Fill - tank.TotalVolumeLiquids.ToDouble();
            bool frozen = Judge(head, tank);
            if (!frozen && pipe != null && room > 0.01 && pipe.GasMixture.GetTotalMolesLiquids > MoleQuantity.Zero)
                AtmosphereHelper.MoveLiquidVolume(pipe, tank, new VolumeLitres(System.Math.Min(room, FillPerTick)));

            bool gassy = pipe != null && pipe.GasMixture.GetTotalMolesGasses > MoleQuantity.Zero;
            bool wet = tank.GasMixture.GetTotalMolesLiquids > MoleQuantity.Zero;
            if (!gassy && !wet) return;
            var air = AtmosphericsController.World.CloneGlobalAtmosphere(head.WorldGrid, 0L);
            // gas caught in the liquid pipe bubbles out into the room, as far as the pipe is above the room's pressure
            if (gassy) AtmosphereHelper.MoveToEqualize(pipe, air, VentPerTick, AtmosphereHelper.MatterState.Gas);
            if (!wet) return;
            AtmosphereHelper.Mix(tank, air, AtmosphereHelper.MatterState.Gas);

            double day = OrbitalSimulation.GetDayLengthSeconds();
            if (day <= 0) return;
            Warm(tank, air, day, shape.Area);
            if (!frozen) Evaporate(tank, air, (Running(head) ? Times[FountainCentre.Chosen(head)] : 1.0) * StillLitresADay * shape.Area, day);
        }

        private static readonly PressurekPa VentPerTick = new PressurekPa(500.0);
        /// <summary>Litres a game day from still water at 20 °C into dry air, and how much faster with the pump running.</summary>
        private const double StillLitresADay = 0.75; // a square metre of basin (a quarter of the first figure, 3.0)
        private static readonly double[] Times = { 1.5, 1.5, 1.5, 2.0, 1.2 }; // running, by setting
        private const double MolesPerLitre = 55.5;
        private static readonly TemperatureKelvin Reference = new TemperatureKelvin(293.15);
        // still air over 0.6 m2 of water, about 10 W/m2K: per real second, so it is squeezed into the game's day as evaporation is
        private const double WattsPerKelvin = 6.0;

        /// <summary>The water and the room's air trade heat towards one temperature.</summary>
        private static void Warm(Atmosphere tank, Atmosphere air, double day, float area)
        {
            double difference = air.Temperature.ToDouble() - tank.Temperature.ToDouble();
            if (air.Temperature.ToDouble() <= 0 || System.Math.Abs(difference) < 0.01) return;
            double joules = WattsPerKelvin * area * (86400.0 / day) * difference * GameManager.GameTickSpeedSeconds;
            air.GasMixture.TransferEnergyTo(ref tank.GasMixture, new MoleEnergy(joules)); // never past equal
        }

        /// <summary>
        /// The game only evaporates water under a total pressure below its vapour pressure, so a basin in an ordinary room
        /// would never lose any. The fountain does its own: the rate goes with how far the air's steam is short of the
        /// vapour pressure at the water's temperature (the game's own water curve), so warm water goes faster and saturated
        /// air takes none. The latent heat comes out of the water.
        /// </summary>
        private static void Evaporate(Atmosphere tank, Atmosphere air, double litresADay, double day)
        {
            double kelvin = air.Temperature.ToDouble();
            if (kelvin <= 0) return;
            double short_ = tank.GasMixture.Water.EvaporationPressureClamped(tank.Temperature).ToDouble() - air.PartialPressureSteam.ToDouble();
            if (short_ <= 0) return; // saturated
            double room = short_ * air.Volume.ToDouble() / (8.314 * kelvin); // kPa x L = J
            litresADay *= short_ / tank.GasMixture.Water.EvaporationPressureClamped(Reference).ToDouble();
            double moles = System.Math.Min(litresADay * MolesPerLitre * GameManager.GameTickSpeedSeconds / day,
                System.Math.Min(room, tank.GasMixture.Water.Quantity.ToDouble()));
            if (moles <= 0) return;

            var water = tank.GasMixture.Water.Remove(new MoleQuantity(moles));
            if (!water.IsValid) return;
            var latent = new MoleEnergy(moles * tank.GasMixture.Water.LatentHeatOfVaporization());
            var warmth = water.Energy * MoleHelper.EvaporationRatio(water.Type);
            air.GasMixture.Add(new Mole(Chemistry.GasType.Steam, water.Quantity, warmth));
            tank.GasMixture.RemoveEnergy(latent);
        }

        public static void MakeTank(Thing head)
        {
            if (Is(head) && !head.IsCursor && head.InternalAtmosphere == null)
                head.InternalAtmosphere = new Atmosphere(head, new VolumeLitres(Of(head).Tank), 0L);
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.InitInternalAtmosphere))]
    internal static class FountainTankPatch
    {
        private static void Postfix(Thing __instance) => Fountain.MakeTank(__instance);
    }

    /// <summary>The game rebuilds a prefab's cells from its drawn shape after registration: give the basin its 2 x 2 again.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CachePrefabBounds))]
    internal static class FountainCellsPatch
    {
        private static void Postfix(Structure __instance)
        {
            if (!Fountain.Is(__instance)) return;
            var shape = Fountain.Of(__instance);
            __instance.Bounds = new Bounds(new Vector3(shape.Size.x / 2f - 0.25f, 0f, shape.Size.y / 2f - 0.25f), new Vector3(shape.Size.x, 0.5f, shape.Size.y));
            __instance.GridBounds = new GridBounds(__instance);
            // the game's rounding drops the last row and column of a two metre footprint: list the cells ourselves,
            // two to the metre each way from the first one
            int across = Mathf.RoundToInt(shape.Size.x * 2f), deep = Mathf.RoundToInt(shape.Size.y * 2f);
            var first = __instance.GridBounds._gridsSmall[0];
            var cells = new Grid3[across * deep];
            for (int i = 0; i < across; i++)
                for (int k = 0; k < deep; k++)
                {
                    var cell = new Grid3(i * 5f, 0f, k * 5f);
                    cell += first;
                    cells[i * deep + k] = cell;
                }
            __instance.GridBounds._gridsSmall = cells;
            Plugin.Log.LogInfo($"[Gardens] Fountain cells: {__instance.GridBounds._gridsSmall.Length} small.");
        }
    }

    [HarmonyPatch(typeof(VolumePump), nameof(VolumePump.OnAtmosphericTick))]
    internal static class FountainTickPatch
    {
        private static bool Prefix(VolumePump __instance)
        {
            if (!Fountain.Is(__instance)) return true;
            Fountain.Tick(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(VolumePump), nameof(VolumePump.GetUsedPower))]
    internal static class FountainPowerPatch
    {
        private static void Postfix(VolumePump __instance, ref float __result)
        {
            if (Fountain.Is(__instance) && __result >= 0f) __result = __instance.OnOff && !Fountain.Frozen(__instance) && !Fountain.Damaged(__instance) ? Fountain.Of(__instance).Watts : 0f;
        }
    }

    [HarmonyPatch(typeof(VolumePump), nameof(VolumePump.UpdateAudio))]
    internal static class FountainHumPatch
    {
        private static bool Prefix(VolumePump __instance) => !Fountain.Is(__instance); // no pipe pump's drone
    }

    [HarmonyPatch(typeof(DeviceInputOutput), nameof(DeviceInputOutput.AssessError))]
    internal static class FountainErrorPatch
    {
        private static bool Prefix(DeviceInputOutput __instance) => !Fountain.Is(__instance); // it has no outlet on purpose
    }

    /// <summary>The pump calls itself broken for want of an outlet, which the fountain has none of.</summary>
    [HarmonyPatch(typeof(DeviceInputOutput), "IsOperable", MethodType.Getter)]
    internal static class FountainOperablePatch
    {
        private static bool Prefix(DeviceInputOutput __instance, ref bool __result)
        {
            if (!Fountain.Is(__instance)) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class FountainTextPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(VolumePump), "GetExtendedText");

        private static void Postfix(object __instance, ref StringBuilder __result)
        {
            if (__instance is Thing thing && Fountain.Is(thing))
                __result.AppendLine($"Water {Fountain.Held(thing):0} of {Fountain.Of(thing).Fill:0} L, {FountainCentre.Names[FountainCentre.Chosen(thing)]}{(Fountain.Frozen(thing) ? ", frozen" : "")}{(Fountain.Damaged(thing) ? ", damaged: repair with duct tape" : "")}");
        }
    }

    /// <summary>The water lying in the basin, the bubbler over it and its sound.</summary>
    public class FountainEffect : MonoBehaviour
    {
        private Device _self;
        private Transform _water;
        private Material _surface, _lit, _iceSheet;
        private static Texture2D _iceTexture;
        private readonly Matrix4x4[] _at = new Matrix4x4[1];
        private readonly Vector4[] _tinted = new Vector4[1], _still = new Vector4[1];
        private MaterialPropertyBlock _block;
        private Color _liquid = new Color(0.2f, 0.4f, 0.8f, 0.5f);
        private readonly List<ParticleSystem> _flows = new List<ParticleSystem>();
        private Fountain.Shape _shape;
        private Vector3? _wall;
        private float _nextWallLook;
        private Mesh _bowls, _spout;
        private bool _ownSound;
        private int _centre = -1;
        private ParticleSystem _ripples;
        private static Material _ringMaterial;

        private void OnDestroy()
        {
            if (_self != null) Refuge.Fountains.TryRemove(_self, out _);
        }

        private void Update()
        {
            if (_self == null) _self = GetComponent<Device>();
            if (_self == null || _self.IsCursor || _self.ReferenceId == 0L) return;
            if (_shape == null) _shape = Fountain.Of(_self);
            LookForWall();
            // a save from before the outlet check was dropped can still carry the pump's error
            if (GameManager.RunSimulation && _self.Error == 1) OnServer.Interact(_self.InteractError, 0);
            Refuge.Fountains.TryAdd(_self, true);
            if (GameManager.IsBatchMode) return; // a dedicated server has nobody to see or hear the rest
            double held = Fountain.Held(_self);
            bool running = Fountain.Running(_self);
            var colour = new Color(0.8f, 0.9f, 1f, SprayEffect.DropAlpha);
            var tank = _self.InternalAtmosphere;
            if (tank != null && held > 0.01)
            {
                var liquid = Atmosphere.GetLiquidColor(tank.GasMixture);
                if (!float.IsNaN(liquid.r + liquid.g + liquid.b)) { colour = SprayEffect.Drop(liquid); _liquid = liquid; }
            }

            Surface(held, colour);
            int chosen = FountainCentre.Chosen(_self);
            if (chosen == FountainCentre.Spout && _wall == null) chosen = FountainCentre.Bubbler;
            if (chosen != _centre)
            {
                _centre = chosen;
                foreach (var old in _flows) if (old != null) Destroy(old.gameObject);
                _flows.Clear();
                _nextLook = 0f;
            }
            Furnish();

            if (_flows.Count == 0 && running) MakeFlows();
            foreach (var flow in _flows)
            {
                var main = flow.main;
                main.startColor = colour;
                if (running && !flow.isEmitting) flow.Play();
                else if (!running && flow.isEmitting) flow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            Ceiling();
            Ripple(running, held);

            var sound = _self.GetAudioEvent(Sprinkler.SoundHash);
            if (sound == null) return;
            if (!_ownSound) _ownSound = FountainSound.TryApply(sound);
            sound.UpdatePlayState(running);
            if (running) Voice(sound);
        }

        // a little quieter than before, and heard over less of the distance (draft shares, for the user to set)
        private const float Quieter = 0.7f, Nearer = 0.5f;
        private bool _distanceSet;

        // by setting (bubbler, low jet, full jet, bowls, spout): how loud, and how high
        private static readonly float[] Loudness = { 0.8f, 0.85f, 1.15f, 1.1f, 1.05f }, Height = { 1f, 1.07f, 1.02f, 0.96f, 0.9f };

        /// <summary>
        /// More water sounds a little louder and deeper; a fine jet higher, a heavy pour lower. Each fountain is also tuned a
        /// few per cent apart, so that several together do not sound like one recording.
        /// </summary>
        private void Voice(GameAudioEvent sound)
        {
            int setting = FountainCentre.Chosen(_self);
            if (setting == FountainCentre.Spout && _wall == null) setting = FountainCentre.Bubbler;
            float apart = 1f + ((int)(_self.ReferenceId * 7919L % 101L) - 50) * 0.0008f; // up to 4 % either way
            sound.SetVolumeMultiplier(Mathf.Clamp01(Quieter * 0.7f * Mathf.Pow(_shape.Area, 0.2f) * Loudness[setting]));
            // the shower's sound carries a long way: this fountain's is heard over a shorter distance (its own source, so no other sound changes)
            var source = sound.AudioSource;
            if (!_distanceSet && source != null)
            {
                _distanceSet = true;
                float was = source.maxDistance;
                source.maxDistance = Mathf.Max(source.minDistance + 1f, was * Nearer);
                Plugin.Log.LogInfo($"[Gardens] Fountain sound range: {was:0.0} m (min {source.minDistance:0.0} m) cut to {source.maxDistance:0.0} m, volume x{Quieter:0.00}.");
            }
            sound.SetPitchMultiplier(Mathf.Pow(_shape.Area, -0.1f) * Height[setting] * apart);
        }

        private void Surface(double held, Color colour)
        {
            if (_water == null) _water = transform.Find(Art.WaterName);
            if (_water == null) return;
            var renderer = _water.GetComponent<MeshRenderer>();
            renderer.enabled = held > 0.5;
            if (!renderer.enabled) return;
            float full = Mathf.Clamp01((float)(held / _shape.Fill));
            bool frozen = Fountain.Frozen(_self);
            if (!frozen && RoomWater(Mathf.Lerp(FountainArt.FloorY, FountainArt.FullY, full), colour))
            {
                renderer.enabled = false;
                return;
            }
            _water.localPosition = new Vector3(_shape.Middle.x, Mathf.Lerp(FountainArt.FloorY, FountainArt.FullY, full), _shape.Middle.z);
            renderer.enabled = true;
            if (_lit == null) _lit = renderer.sharedMaterial; // the basin's own lit material, as the art gave it
            if (frozen)
            {
                // solid, lit ice: a see-through sheet over dark water hardly showed
                if (_iceSheet == null) _iceSheet = IceMaterial(_lit);
                _water.localPosition += Vector3.up * 0.004f;
                // drawn directly, as the liquid water is: nothing the game does to the fountain's renderers can hide it
                renderer.enabled = false;
                Graphics.DrawMesh(_water.GetComponent<MeshFilter>().sharedMesh, _water.localToWorldMatrix, _iceSheet, gameObject.layer);
                return;
            }
            if (_surface == null)
            {
                var droplets = SprayEffect.Droplets();
                if (droplets == null) return;
                _surface = new Material(droplets) { mainTexture = Texture2D.whiteTexture };
            }
            renderer.sharedMaterial = _surface;
            var tint = new Color(colour.r, colour.g, colour.b, 0.45f);
            if (_surface.HasProperty("_Color")) _surface.SetColor("_Color", tint);
            if (_surface.HasProperty("_TintColor")) _surface.SetColor("_TintColor", tint);
        }

        private static Material IceMaterial(Material source)
        {
            if (_iceTexture == null) _iceTexture = Ice();
            var m = new Material(source);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", _iceTexture);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            // the source's other maps are laid out for its own colour atlas
            foreach (var p in new[] { "_Normal", "_BumpMap" })
                if (m.HasProperty(p)) m.SetTexture(p, null);
            foreach (var p in new[] { "_Emissive", "_EmissionMap" })
                if (m.HasProperty(p)) m.SetTexture(p, Texture2D.blackTexture);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.6f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }

        /// <summary>Pale mottled ice crossed by white cracks, drawn here so that no picture file is needed.</summary>
        private static Texture2D Ice()
        {
            const int n = 256;
            var pixels = new Color[n * n];
            var deep = new Color(0.62f, 0.76f, 0.86f);
            var frost = new Color(0.90f, 0.95f, 0.98f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cloud = Mathf.PerlinNoise(x * 0.022f, y * 0.022f) * 0.75f + Mathf.PerlinNoise(x * 0.11f, y * 0.11f) * 0.25f;
                    pixels[y * n + x] = Color.Lerp(deep, frost, Mathf.Clamp01((cloud - 0.25f) * 1.7f));
                }
            var random = new System.Random(7); // the same cracks every time
            for (int crack = 0; crack < 9; crack++)
            {
                float x = (float)random.NextDouble() * n, y = (float)random.NextDouble() * n;
                float way = (float)random.NextDouble() * Mathf.PI * 2f;
                for (int step = 0; step < 90; step++)
                {
                    way += ((float)random.NextDouble() - 0.5f) * 0.5f;
                    x += Mathf.Cos(way);
                    y += Mathf.Sin(way);
                    int px = (int)x, py = (int)y;
                    if (px < 0 || py < 0 || px >= n - 1 || py >= n - 1) break;
                    pixels[py * n + px] = pixels[py * n + px + 1] = Color.white;
                }
            }
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>Rings on the water, spreading from the centrepiece and fading out before the basin's edge.</summary>
        private void Ripple(bool running, double held)
        {
            if (_ripples == null)
            {
                if (!running) return;
                _ripples = MakeRipples();
                if (_ripples == null) return;
            }
            float full = Mathf.Clamp01((float)(held / _shape.Fill));
            float level = Mathf.Lerp(FountainArt.FloorY, FountainArt.FullY, full) + 0.004f;
            var at = new Vector3(_shape.Middle.x, level, _shape.Middle.z);
            float across = _shape.Inside - 0.01f;
            if (_centre == FountainCentre.Spout && _wall != null)
            {
                at = new Vector3(_shape.Middle.x, level, SpoutMouth().z + SpoutWay.z * Flows.SpoutSpeed * SpoutFall(SpoutMouth().y - level)); // where it lands
                across = 0.45f;
            }
            _ripples.transform.localPosition = at;
            var rings = _ripples.main;
            rings.startSize = across;
            if (running && !_ripples.isEmitting) _ripples.Play();
            else if (!running && _ripples.isEmitting) _ripples.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private ParticleSystem MakeRipples()
        {
            if (_ringMaterial == null)
            {
                var droplets = SprayEffect.Droplets();
                if (droplets == null) return null;
                _ringMaterial = new Material(droplets) { mainTexture = Ring() };
            }
            var go = new GameObject("GardenRipples");
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = 2.4f;
            main.startSpeed = 0f;
            main.startSize = _shape.Inside - 0.01f;
            main.startColor = new Color(0.9f, 0.96f, 1f, 0.8f);
            main.maxParticles = 12;
            var emission = system.emission;
            emission.rateOverTime = 1.6f;
            var shape = system.shape;
            shape.enabled = false;
            var grow = system.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.12f, 1f, 1f));
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            renderer.maxParticleSize = 10f; // or a ring seen close up is shrunk to half the screen
            renderer.sharedMaterial = _ringMaterial;
            return system;
        }

        /// <summary>A thin soft white circle, drawn here so that no picture file is needed.</summary>
        private static Texture2D Ring()
        {
            const int n = 128;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[n * n];
            float middle = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Sqrt((x - middle) * (x - middle) + (y - middle) * (y - middle)) / middle;
                    pixels[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.Abs(r - 0.93f) / 0.06f));
                }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static readonly FieldInfo WaterMaterial = AccessTools.Field(typeof(LiquidSolver), "_waterMaterial");
        private static readonly FieldInfo WaterMesh = AccessTools.Field(typeof(LiquidSolver), "_waterMesh");

        /// <summary>
        /// The water in the basin, drawn as the game draws water lying in a room (its own mesh and shader, a box filled to
        /// the level). False if those cannot be had, and the plain sheet is shown instead.
        /// </summary>
        private bool RoomWater(float level, Color colour)
        {
            var solver = LiquidSolver.Instance;
            var material = solver == null ? null : WaterMaterial?.GetValue(solver) as Material;
            var mesh = solver == null ? null : WaterMesh?.GetValue(solver) as Mesh;
            if (material == null || mesh == null) return false;
            if (_shape.Outline != null)
            {
                if (_prism == null) _prism = Prism(_shape.Outline);
                float depth = Mathf.Max(0.005f, level - FountainArt.FloorY);
                _at[0] = transform.localToWorldMatrix * Matrix4x4.TRS(new Vector3(_shape.Middle.x, FountainArt.FloorY + depth * 0.5f, _shape.Middle.z),
                    Quaternion.identity, new Vector3(1f, depth, 1f));
                Draw(material, _prism, colour);
                return true;
            }
            var size = new Vector3(_shape.Inside, Mathf.Max(0.005f, level - FountainArt.FloorY), _shape.Inside);
            var centre = new Vector3(_shape.Middle.x, FountainArt.FloorY + size.y * 0.5f, _shape.Middle.z);
            var own = mesh.bounds.size;
            var scale = new Vector3(size.x / own.x, size.y / own.y, size.z / own.z);
            _at[0] = transform.localToWorldMatrix * Matrix4x4.TRS(centre - Vector3.Scale(mesh.bounds.center, scale), Quaternion.identity, scale);
            Draw(material, mesh, colour);
            return true;
        }

        private Mesh _prism;

        private void Draw(Material material, Mesh mesh, Color colour)
        {
            _tinted[0] = new Color(colour.r, colour.g, colour.b, _liquid.a);
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.SetVectorArray("_Color", _tinted);
            _block.SetVectorArray("_FlowDirection", _still);
            Graphics.DrawMeshInstanced(mesh, 0, material, _at, 1, _block, UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }

        /// <summary>A block of water one unit deep with the given edge, for the curved basins.</summary>
        private static Mesh Prism(Vector2[] edge)
        {
            var points = new List<Vector3>();
            var faces = new List<int>();
            var middle = Vector2.zero;
            foreach (var p in edge) middle += p / edge.Length;
            for (int i = 0; i < edge.Length; i++)
            {
                var a = edge[i];
                var b = edge[(i + 1) % edge.Length];
                Triangle(new Vector3(middle.x, 0.5f, middle.y), new Vector3(b.x, 0.5f, b.y), new Vector3(a.x, 0.5f, a.y));
                Triangle(new Vector3(middle.x, -0.5f, middle.y), new Vector3(a.x, -0.5f, a.y), new Vector3(b.x, -0.5f, b.y));
                Triangle(new Vector3(a.x, -0.5f, a.y), new Vector3(a.x, 0.5f, a.y), new Vector3(b.x, 0.5f, b.y));
                Triangle(new Vector3(a.x, -0.5f, a.y), new Vector3(b.x, 0.5f, b.y), new Vector3(b.x, -0.5f, b.y));
            }
            var mesh = new Mesh { name = "GardenWaterBlock" };
            mesh.SetVertices(points);
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                faces.Add(points.Count); points.Add(a);
                faces.Add(points.Count); points.Add(b);
                faces.Add(points.Count); points.Add(c);
            }
        }

        private Transform _ceiling;
        private float _nextLook;

        /// <summary>
        /// Drops end at whatever is overhead. A plane at its height, not collision with everything, or the fountain's own
        /// click boxes round the nozzle would end every drop as it starts; a column in the middle of the basin meets no wall.
        /// </summary>
        private void Ceiling()
        {
            if (_flows.Count == 0 || (_centre != FountainCentre.JetLow && _centre != FountainCentre.JetFull) || Time.time < _nextLook) return;
            _nextLook = Time.time + 1f;
            var collision = _flows[0].collision;
            var from = transform.TransformPoint(FountainArt.JetTip(_shape) + Vector3.up * 0.1f); // above its own boxes
            if (!Physics.Raycast(from, Vector3.up, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                collision.enabled = false;
                return;
            }
            if (_ceiling == null)
            {
                _ceiling = new GameObject("GardenCeiling").transform;
                _ceiling.SetParent(transform, false);
            }
            _ceiling.position = hit.point;
            _ceiling.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.down);
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.Planes;
            collision.SetPlane(0, _ceiling);
            collision.lifetimeLoss = 1f;
        }

        private const float SpoutHeight = 0.65f, SpoutReach = 0.16f;
        // the model's mouth points 20 degrees below level, out from the wall
        private Vector3 SpoutWay => new Vector3(0f, -0.342f, -0.940f * _shape.WallSide);

        /// <summary>Seconds a drop takes from the spout to the water, already heading down as it leaves.</summary>
        private float SpoutFall(float drop)
        {
            float down = -SpoutWay.y * Flows.SpoutSpeed, gravity = Flows.Gravity;
            return (Mathf.Sqrt(down * down + 2f * gravity * Mathf.Max(0.02f, drop)) - down) / gravity;
        }

        public bool HasWall => _wall != null;

        private Vector3 SpoutMouth() => _wall.Value + new Vector3(0f, 0f, -SpoutReach * _shape.WallSide);

        /// <summary>The wall spout needs a wall (or frame) just behind the basin, on the side away from the switch; without one it bubbles.</summary>
        private void LookForWall()
        {
            if (Time.time < _nextWallLook) return;
            _nextWallLook = Time.time + 1f;
            var from = transform.TransformPoint(new Vector3(_shape.Middle.x, SpoutHeight, _shape.Middle.z));
            float best = float.MaxValue;
            _wall = null;
            foreach (var hit in Physics.RaycastAll(from, transform.forward * _shape.WallSide, _shape.Back + 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= best || hit.collider.GetComponentInParent<LargeStructure>() == null) continue;
                best = hit.distance;
                _wall = transform.InverseTransformPoint(hit.point);
            }
        }

        /// <summary>The bowls and the spout stand only while chosen; drawn directly, like the ice.</summary>
        private void Furnish()
        {
            if (_lit == null)
            {
                var centre = transform.Find("GardenCentre");
                if (centre != null) _lit = centre.GetComponent<MeshRenderer>().sharedMaterial;
                if (_lit == null) return;
            }
            if (_centre == FountainCentre.TieredBowls)
            {
                if (_bowls == null) _bowls = Art.FountainModel(_shape.Bowls, FountainArt.Lift);
                if (_bowls != null) Graphics.DrawMesh(_bowls, transform.localToWorldMatrix, _lit, gameObject.layer);
            }
            else if (_centre == FountainCentre.Spout && _wall != null)
            {
                if (_spout == null) _spout = Art.FountainModel("Fountain_Spout", 0f);
                if (_spout != null) Graphics.DrawMesh(_spout, transform.localToWorldMatrix * Matrix4x4.TRS(_wall.Value, Quaternion.Euler(0f, _shape.WallSide > 0f ? 0f : 180f, 0f), Vector3.one), _lit, gameObject.layer);
            }
        }

        private void MakeFlows()
        {
            var nozzle = FountainArt.Nozzle(_shape);
            if (_centre == FountainCentre.TieredBowls)
            {
                _flows.Add(Flows.Bubble(transform, new Vector3(nozzle.x, _shape.Finial, nozzle.z)));
                _flows.Add(Flows.Curtain(transform, new Vector3(nozzle.x, _shape.UpperHeight, nozzle.z), _shape.UpperRim, _shape.UpperHeight - _shape.LowerHeight));
                _flows.Add(Flows.Curtain(transform, new Vector3(nozzle.x, _shape.LowerHeight, nozzle.z), _shape.LowerRim, _shape.LowerHeight - FountainArt.FullY));
            }
            else if (_centre == FountainCentre.Spout)
                _flows.Add(Flows.Spout(transform, SpoutMouth(), SpoutWay, SpoutFall(SpoutMouth().y - FountainArt.FullY)));
            else if (_centre == FountainCentre.JetLow || _centre == FountainCentre.JetFull)
            {
                _flows.Add(Flows.Jet(transform, FountainArt.JetTip(_shape), _centre == FountainCentre.JetLow));
                Ceiling(); // switches its collision on if there is a ceiling in the way
            }
            else _flows.Add(Flows.Bubble(transform, nozzle));
        }
    }

    /// <summary>
    /// How the water is set: 0 bubbler, 1 jet (low), 2 jet (full), as the screwdriver and logic set Mode. A fountain built
    /// with bowls or a spout always runs that.
    /// </summary>
    internal static class FountainCentre
    {
        public const int Bubbler = 0, JetLow = 1, JetFull = 2, TieredBowls = 3, Spout = 4, Settable = 3;
        public static readonly string[] Names = { "Bubbler", "Jet (low)", "Jet (full)", "Tiered bowls", "Wall spout" };

        public static int Chosen(Thing head)
        {
            var fitted = Fountain.Of(head)?.Fitted ?? Fountain.Extra.None;
            if (fitted == Fountain.Extra.Bowls) return TieredBowls;
            if (fitted == Fountain.Extra.Spout) return Spout;
            int state = head.InteractMode?.State ?? 0;
            return state >= 0 && state < Settable ? state : Bubbler; // an old save's bowls or spout setting bubbles
        }
    }

    /// <summary>The names logic and the tablet give the two Mode values.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.ModeStrings), MethodType.Getter)]
    internal static class FountainModeNamesPatch
    {
        private static void Postfix(Thing __instance, ref string[] __result)
        {
            if (Fountain.Is(__instance)) __result = FountainCentre.Names.Take(FountainCentre.Settable).ToArray();
        }
    }

    /// <summary>"Activate" only holds whether it is frozen: logic neither reads nor writes it.</summary>
    [HarmonyPatch]
    internal static class FountainLogicPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Device), nameof(Device.CanLogicRead), new[] { typeof(LogicType) });
            yield return AccessTools.Method(typeof(Device), nameof(Device.CanLogicWrite), new[] { typeof(LogicType) });
        }

        private static void Postfix(Device __instance, LogicType logicType, ref bool __result)
        {
            if (logicType == LogicType.Activate && Fountain.Is(__instance)) __result = false;
        }
    }

    /// <summary>Duct tape mends it, asking and using what it does on a solar panel of the same damage.</summary>
    [HarmonyPatch(typeof(Device), nameof(Device.AttackWith))]
    internal static class FountainRepairPatch
    {
        private static bool Prefix(Device __instance, Attack attack, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!Fountain.Is(__instance) || !__instance.IsStructureCompleted || !(attack.SourceItem is DuctTape tape)) return true;
            float amount = Mathf.Min(__instance.DamageState.TotalRatio, tape.Quantity);
            __result = new Thing.DelayedActionInstance
            {
                Duration = amount * tape.GetRepairSpeed() * SolarPanel.RepairSpeedScale,
                ActionMessage = "Patch fountain"
            };
            if (__instance.DamageState.TotalRatio <= float.Epsilon)
                __result = __result.Fail(GameStrings.StructureIsNotDamaged, __instance.ToTooltip());
            else if (doAction)
                tape.Repair(__instance.ReferenceId, amount * attack.CompletedRatio);
            return false;
        }
    }

    /// <summary>A screwdriver on the centrepiece changes it over.</summary>
    [HarmonyPatch(typeof(VolumePump), nameof(VolumePump.InteractWith))]
    internal static class FountainCentrePatch
    {
        private static bool Prefix(VolumePump __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!Fountain.Is(__instance) || interactable.Action != InteractableType.Mode) return true;
            if (Fountain.Of(__instance).Fitted != Fountain.Extra.None) return true;
            int next = (FountainCentre.Chosen(__instance) + 1) % FountainCentre.Settable;
            __result = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = FountainCentre.Names[next] + " (screwdriver)" };
            if (!(interaction.SourceSlot?.Get() is Screwdriver)) __result = __result.Fail();
            else
            {
                if (doAction) OnServer.Interact(interactable, next);
                __result = __result.Succeed();
            }
            return false;
        }
    }

    /// <summary>Positions in the basin's own frame (origin: the centre of its first cell). Figures from the art pass.</summary>
    internal static class FountainArt
    {
        public static readonly Vector3 Inlet = new Vector3(-0.5f, 0f, 0f);
        public static readonly Vector3 Power = new Vector3(0f, 0f, -0.5f);
        // The models are drawn with the floor at y -0.25, but the game's small grid points lie on the floor itself.
        public const float Lift = 0.25f;
        public static readonly Vector3 Button = new Vector3(-0.085f, 0.105f + Raise + Lift, 0.03f); // on the pump housing, facing up
        public static Vector3 Nozzle(Fountain.Shape shape) => new Vector3(shape.Middle.x, -0.03f + Raise + Lift, shape.Middle.z);
        // the basin's inside is held this far up, clear of a gravel floor laid where the fountain stands
        public const float Raise = 0.1f;
        public const float FloorY = -0.2f + Raise + Lift, FullY = -0.05f + Raise + Lift;
        public static Vector3 JetTip(Fountain.Shape shape) => new Vector3(shape.Middle.x, -0.02f + Raise + Lift, shape.Middle.z);
    }
}
