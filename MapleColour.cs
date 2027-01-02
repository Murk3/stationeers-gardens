using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The maple's leaves and the turn of its autumn colour (the colour rules are in MapleLook.cs). A grown tree is in one of three pairs of stages,
    /// summer, turning and full autumn, each a mature stage and a seeding stage of the same tree, so the game saves and shares the turn as it does
    /// any stage. Cold air moves the tree forward through them, bright light hurries it and warm air moves it back. The colours are multiplied into the
    /// art's neutral grey leaves, and each stage of each tree has its own picture.
    /// </summary>
    internal static class MapleSeason
    {
        // Draft numbers, for the user to set.
        internal const float ColdBelow = 8f, WarmAbove = 14f; // degrees C: between them the colour holds
        internal const float SecondsPerStep = 1800f;          // cold, in dim light, for one step of the turn (bright light up to twice as fast)

        // The plant's stage numbers: 1 to 5 the growing tree, then three pairs (mature, seeding), then dead.
        internal const int FirstGrown = 6, Steps = 3;
        internal static bool Grown(int stage) => stage >= FirstGrown && stage < FirstGrown + 2 * Steps;
        internal static int Turn(int stage) => (stage - FirstGrown) / 2;
        internal static int Mature(int turn) => FirstGrown + 2 * turn;

        /// <summary>How far each tree has turned, 0 to 3 (it is in the step below this number), by reference id. Started from its stage.</summary>
        private static readonly ConcurrentDictionary<long, float> Level = new ConcurrentDictionary<long, float>();
        private static readonly MethodBase SetStage = AccessTools.PropertySetter(typeof(Plant), "Stage");
        private static bool _loggedLight;

        internal static int TurnOf(Plant plant) => Level.TryGetValue(plant.ReferenceId, out var level) ? Mathf.Clamp((int)level, 0, Steps - 1) : 0;

        internal static void Tick(Plant plant, float deltaTime)
        {
            int stage = plant.Stage;
            if (!Grown(stage) || plant.IsDead) { Level.TryRemove(plant.ReferenceId, out _); return; }
            int turn = Turn(stage);
            float level = Level.GetOrAdd(plant.ReferenceId, turn + 0.01f);
            var air = plant.BreathingAtmosphere;
            if (air == null) return;
            float celsius = (float)(air.Temperature.ToDouble() - 273.15);
            float light = Mathf.Clamp01(plant.CurrentLightExposure);
            if (!_loggedLight) { _loggedLight = true; Plugin.Log.LogInfo($"[Gardens] Maple season: light exposure {plant.CurrentLightExposure:0.00}, air {celsius:0.0} C."); }
            float rate = deltaTime / SecondsPerStep;
            if (celsius < ColdBelow) level += rate * (1f + light);
            else if (celsius > WarmAbove) level -= rate * (1f + light);
            else return;
            level = Mathf.Clamp(level, 0f, Steps - 0.001f);
            Level[plant.ReferenceId] = level;
            int want = (int)level;
            if (want != turn)
            {
                // the same kind of stage (mature or seeding) in the new colour
                int target = Mature(want) + ((stage - FirstGrown) % 2);
                SetStage.Invoke(plant, new object[] { target });
                Plugin.Log.LogInfo($"[Gardens] Maple {plant.ReferenceId} turned to step {want} ({celsius:0.0} C, light {light:0.00}).");
            }
        }
    }

    [HarmonyPatch(typeof(Plant), nameof(Plant.OnLifeTick))]
    internal static class MapleSeasonTick
    {
        private static void Postfix(Plant __instance, float deltaTime)
        {
            if (__instance.PrefabName == GardenPlants.Maple && GameManager.RunSimulation) MapleSeason.Tick(__instance, deltaTime);
        }
    }

    public class MapleColour : MonoBehaviour
    {
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        // Where the art puts the two leaf sets in the new ItemMaple_Dif.png (1024 x 1024, y counted down from the top, upper bounds exclusive).
        private static readonly int[] LeafA = { 248, 0, 636, 1024 }, LeafB = { 636, 512, 1024, 1024 };
        private const int Size = 1024, Side = 512, MaxTextures = 150;
        private static Color32[] _base;
        private static bool _baseTried;
        private static readonly Dictionary<long, Texture2D> Textures = new Dictionary<long, Texture2D>();
        private static bool _warnedFull;

        private Plant _plant;
        private float _next;
        private string _last = "";
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            if (_plant == null) _plant = GetComponent<Plant>();
            if (_plant == null || _plant.IsCursor || _plant.ReferenceId == 0L) return;
            var genes = _plant.Genes;
            if (genes == null) return;
            var look = MapleColours.From(RoseColour.Values(genes));

            int count = _plant.GrowthStates.Count, set = 0;
            var state = new System.Text.StringBuilder();
            for (int stage = 1; stage < count - 1; stage++) // not the item (painted green) or the dead tree (painted brown)
            {
                var renderer = _plant.GrowthStates[stage].Visualizer;
                if (renderer == null) continue;
                int turn = MapleSeason.Grown(stage) ? MapleSeason.Turn(stage) : 0;
                var a = look.A(turn); var b = look.B(turn);
                state.Append(Hash(a)).Append(',').Append(Hash(b)).Append(';');
                var texture = Composite(a, b);
                if (texture == null) continue;
                renderer.GetPropertyBlock(_block);
                _block.SetColor(Tint, Color.white);
                _block.SetTexture(MainTex, texture);
                renderer.SetPropertyBlock(_block);
                set++;
            }
            string now = state.ToString();
            if (now == _last) return;
            _last = now;
            Plugin.Log.LogInfo($"[Gardens] Maple {_plant.ReferenceId}: {look.Kind}, summer {RoseColour.Hex(look.SummerA)}/{RoseColour.Hex(look.SummerB)}, autumn {RoseColour.Hex(look.AutumnA)}/{RoseColour.Hex(look.AutumnB)}; set on {set} stage renderer(s).");
        }

        private static int Hash(Rgb c) { var f = Colour(c); return (f.r >> 3) << 10 | (f.g >> 3) << 5 | (f.b >> 3); }
        private static Color32 Colour(Rgb c) => new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.R) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.G) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.B) * 255f), 255);

        /// <summary>The art's texture, its two grey leaf sets multiplied by the two colours.</summary>
        private static Texture2D Composite(Rgb a, Rgb b)
        {
            if (!_baseTried)
            {
                _baseTried = true;
                var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Plants", "JapaneseMapleNew", "ItemMaple_Dif.png");
                if (!File.Exists(path)) Plugin.Log.LogError($"[Gardens] Maple texture not found: {path}");
                else
                {
                    var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    ImageConversion.LoadImage(full, File.ReadAllBytes(path));
                    if (full.width != Size || full.height != Size) Plugin.Log.LogError($"[Gardens] Maple texture is {full.width} x {full.height}, not the {Size} x {Size} that its leaf sets are laid out for.");
                    else _base = Halve(full.GetPixels32());
                    Object.Destroy(full);
                }
            }
            if (_base == null) return null;
            long key = ((long)Hash(a) << 15) | (uint)Hash(b);
            if (Textures.TryGetValue(key, out var found) && found != null) return found;
            if (Textures.Count >= MaxTextures)
            {
                if (!_warnedFull) { _warnedFull = true; Plugin.Log.LogWarning($"[Gardens] {MaxTextures} maple colourings are in use: the rest keep the grey leaves."); }
                return null;
            }
            var pixels = (Color32[])_base.Clone();
            Multiply(pixels, LeafA, Colour(a));
            Multiply(pixels, LeafB, Colour(b));
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true) { name = "GardenMaple", wrapMode = TextureWrapMode.Repeat };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            Textures[key] = texture;
            return texture;
        }

        /// <summary>Multiplies a rectangle of the halved texture (the art's rectangle counted in the full picture, y down from the top) by a colour, keeping alpha.</summary>
        private static void Multiply(Color32[] pixels, int[] r, Color32 colour)
        {
            for (int row = (Size - r[3]) / 2; row < (Size - r[1]) / 2; row++)
                for (int col = r[0] / 2; col < r[2] / 2; col++)
                {
                    var p = pixels[row * Side + col];
                    pixels[row * Side + col] = new Color32((byte)(p.r * colour.r / 255), (byte)(p.g * colour.g / 255), (byte)(p.b * colour.b / 255), p.a);
                }
        }

        /// <summary>The 1024 x 1024 pixels at half size, each the average of four over the opaque pixels (alpha kept, for the leaf cards).</summary>
        private static Color32[] Halve(Color32[] full)
        {
            var half = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int i = y * 2 * Size + x * 2;
                    Color32 a = full[i], b = full[i + 1], c = full[i + Size], d = full[i + Size + 1];
                    int alpha = a.a + b.a + c.a + d.a;
                    int weight = Mathf.Max(alpha, 1);
                    half[y * Side + x] = new Color32(
                        (byte)((a.r * a.a + b.r * b.a + c.r * c.a + d.r * d.a) / weight),
                        (byte)((a.g * a.a + b.g * b.a + c.g * c.a + d.g * d.a) / weight),
                        (byte)((a.b * a.a + b.b * b.a + c.b * c.a + d.b * d.a) / weight),
                        (byte)(alpha / 4));
                }
            return half;
        }
    }
}
