using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Assets.Scripts.Genetics;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The rose's colour from its genes (the rules are in RoseLook.cs). The art's texture has four flat white zones (body, edge, heart, stripes);
    /// each plant gets its own copy of the texture with those zones filled, shared with every other plant of the same colours, and the log
    /// shows the look. The setting Plugin.ColourGeneGain exaggerates the gene values for play testing.
    /// </summary>
    public class RoseColour : MonoBehaviour
    {
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly Dictionary<int, Texture2D> Swatches = new Dictionary<int, Texture2D>();
        private static bool _reportedShader;

        // Where the art puts the zones in ItemRose_Dif.png (512 x 512, y counted down from the top, upper bounds exclusive).
        private static readonly int[][] Zones =
        {
            new[] { 128, 256, 224, 512 }, // body
            new[] { 224, 256, 320, 512 }, // edge
            new[] { 320, 256, 416, 512 }, // heart
            new[] { 416, 256, 512, 384 }, // stripes
        };
        private const int Side = 256, MaxTextures = 150; // the art is halved, to keep each copy small
        private static Color32[] _base;
        private static bool _baseTried;
        private static readonly Dictionary<long, Texture2D> Composites = new Dictionary<long, Texture2D>();
        private static bool _warnedFull;

        private Plant _plant;
        private float _next;
        private Color _last = new Color(-1f, 0f, 0f);
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            if (_plant == null) _plant = GetComponent<Plant>();
            if (_plant == null || _plant.IsCursor || _plant.ReferenceId == 0L) return;

            var genes = _plant.Genes;
            if (genes == null) return;
            var values = Values(genes);
            var look = RoseColours.From(values);
            var colour = new Color(look.Body.R, look.Body.G, look.Body.B, 1f);
            if (colour == _last) return;
            _last = colour;

            var texture = Composite(look) ?? Swatch(colour);
            int set = 0;
            var stages = new List<Renderer>();
            foreach (var stage in _plant.GrowthStates)
                if (stage.Visualizer != null) stages.Add(stage.Visualizer);
            foreach (var renderer in stages)
            {
                // a tint would only multiply the drawn colours, so the plant's texture is replaced by its own
                renderer.GetPropertyBlock(_block);
                _block.SetColor(Tint, Color.white);
                _block.SetTexture(MainTex, texture);
                renderer.SetPropertyBlock(_block);
                set++;
            }
            Report(stages);
            Plugin.Log.LogInfo($"[Gardens] Rose {_plant.ReferenceId}: cold {values.Cold:0.00}, heat {values.Heat:0.00}, pressure {values.LowPressure:0.00}/{values.HighPressure:0.00}, gas {values.GasResistance:0.00}/{values.GasProduction:0.00}, suffocation {values.Suffocation:0.00}, light {values.LightPerDay:0.00}/{values.LightTolerance:0.00}/{values.DarknessTolerance:0.00}, tolerances low-pressure {values.LowPressureTolerance:0.00}, high-pressure {values.HighPressureTolerance:0.00}, low-temperature {values.LowTemperatureTolerance:0.00}, high-temperature {values.HighTemperatureTolerance:0.00}: body {Hex(look.Body)}, edge {Hex(look.Edge)} x{look.EdgeStrength:0.00}, heart {Hex(look.Heart)} x{look.HeartStrength:0.00}, stripes {Hex(look.Stripe)} x{look.StripeStrength:0.00}, hidden {(look.HiddenName ?? "none")} {look.HiddenNearness:0.00}; set on {set} stage renderer(s).");
        }

        /// <summary>The gene values the rose's and the poppy's colours are read from (each exaggerated by the play testing setting).</summary>
        internal static RoseGenes Values(GeneCollection genes) => new RoseGenes
        {
            Cold = Read(genes, Gene.LowTemperatureResistance), Heat = Read(genes, Gene.HighTemperatureResistance),
            LowPressure = Read(genes, Gene.LowPressureResistance), HighPressure = Read(genes, Gene.HighPressureResistance),
            GasResistance = Read(genes, Gene.UndesiredGasResistance), GasProduction = Read(genes, Gene.GasProduction),
            Suffocation = Read(genes, Gene.SuffocationTolerance), LightPerDay = Read(genes, Gene.LightPerDay), LightTolerance = Read(genes, Gene.LightTolerance), DarknessTolerance = Read(genes, Gene.DarknessTolerance),
            LowPressureTolerance = Read(genes, Gene.LowPressureTolerance), HighPressureTolerance = Read(genes, Gene.HighPressureTolerance),
            LowTemperatureTolerance = Read(genes, Gene.LowTemperatureTolerance), HighTemperatureTolerance = Read(genes, Gene.HighTemperatureTolerance),
            DarkPerDay = Read(genes, Gene.DarkPerDay), UndesiredGasTolerance = Read(genes, Gene.UndesiredGasTolerance), DroughtTolerance = Read(genes, Gene.DroughtTolerance), WaterUsage = Read(genes, Gene.WaterUsage), GrowthSpeed = Read(genes, Gene.GrowthSpeedMultiplier),
        };

        /// <summary>A gene's value, exaggerated by the play testing setting.</summary>
        private static float Read(GeneCollection genes, Gene gene) =>
            genes.Lookup.TryGetValue(gene, out var wrapper) ? Mathf.Clamp(wrapper.Value * Plugin.ColourGeneGain.Value, -1f, 1f) : 0f;

        internal static string Hex(Rgb c) => "#" + Mathf.RoundToInt(c.R * 255f).ToString("X2") + Mathf.RoundToInt(c.G * 255f).ToString("X2") + Mathf.RoundToInt(c.B * 255f).ToString("X2");

        /// <summary>The art's texture with the four zones filled with the rose's colours (an inactive edge, heart or stripe takes the body colour).</summary>
        private static Texture2D Composite(RoseLook look)
        {
            if (!_baseTried)
            {
                _baseTried = true;
                var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Plants", "Rose", "ItemRose_Dif.png");
                if (!File.Exists(path)) Plugin.Log.LogError($"[Gardens] Rose texture not found: {path}");
                else
                {
                    var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    ImageConversion.LoadImage(full, File.ReadAllBytes(path));
                    if (full.width != 512 || full.height != 512) Plugin.Log.LogError($"[Gardens] Rose texture is {full.width} x {full.height}, not the 512 x 512 that its zones are laid out for.");
                    else _base = Halve(full.GetPixels32());
                    Object.Destroy(full);
                }
            }
            if (_base == null) return null;

            var body = Colour(look.Body);
            var zones = new[] { body, Colour(Rgb.Lerp(look.Body, look.Edge, look.EdgeStrength)), Colour(Rgb.Lerp(look.Body, look.Heart, look.HeartStrength)), Colour(Rgb.Lerp(look.Body, look.Stripe, look.StripeStrength)) };
            long key = 0;
            foreach (var c in zones) key = (key << 12) | (uint)((c.r >> 4) << 8 | (c.g >> 4) << 4 | (c.b >> 4));
            if (Composites.TryGetValue(key, out var found) && found != null) return found;
            if (Composites.Count >= MaxTextures)
            {
                if (!_warnedFull) { _warnedFull = true; Plugin.Log.LogWarning($"[Gardens] {MaxTextures} rose colourings are in use: the rest take a flat body colour."); }
                return null;
            }

            var pixels = (Color32[])_base.Clone();
            for (int z = 0; z < Zones.Length; z++)
            {
                var r = Zones[z];
                var fill = zones[z];
                fill.r = (byte)(fill.r >> 4 << 4 | fill.r >> 4); fill.g = (byte)(fill.g >> 4 << 4 | fill.g >> 4); fill.b = (byte)(fill.b >> 4 << 4 | fill.b >> 4);
                // rows count up from the bottom in the texture; the art's rectangles count down from the top
                for (int row = (512 - r[3]) / 2; row < (512 - r[1]) / 2; row++)
                    for (int col = r[0] / 2; col < r[2] / 2; col++) pixels[row * Side + col] = fill;
            }
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true) { name = "GardenRose", wrapMode = TextureWrapMode.Repeat };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            Composites[key] = texture;
            return texture;
        }

        private static Color32 Colour(Rgb c) => new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.R) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.G) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.B) * 255f), 255);

        /// <summary>The 512 x 512 pixels at half size, each the average of four (alpha kept).</summary>
        private static Color32[] Halve(Color32[] full)
        {
            var half = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int i = y * 2 * 512 + x * 2;
                    Color32 a = full[i], b = full[i + 1], c = full[i + 512], d = full[i + 513];
                    // the leaf cards are cut out by their alpha, so the colour is averaged over the opaque pixels only, and the alpha is kept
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

        /// <summary>A plain 4 x 4 texture of the colour, one for each colour in steps of 1/32.</summary>
        private static Texture2D Swatch(Color colour)
        {
            int key = (Mathf.RoundToInt(colour.r * 31f) << 10) | (Mathf.RoundToInt(colour.g * 31f) << 5) | Mathf.RoundToInt(colour.b * 31f);
            if (Swatches.TryGetValue(key, out var texture) && texture != null) return texture;
            texture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "GardenRoseSwatch", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = colour;
            texture.SetPixels(pixels);
            texture.Apply(false, false);
            Swatches[key] = texture;
            return texture;
        }

        /// <summary>Once: what the plants' shader offers, so the next step can be chosen from fact.</summary>
        private static void Report(List<Renderer> stages)
        {
            if (_reportedShader) return;
            foreach (var renderer in stages)
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null) continue;
                var text = new StringBuilder();
                foreach (var name in new[] { "_Color", "_BaseColor", "_MainTex", "_MainTex_ST", "_Cutoff", "_EmissionColor" })
                    text.Append(name).Append(material.HasProperty(name) ? "=yes " : "=no ");
                Plugin.Log.LogInfo($"[Gardens] Rose renderer {renderer.name}: shader {material.shader.name}, material {material.name}, texture {(material.mainTexture != null ? material.mainTexture.width + "x" + material.mainTexture.height : "none")}, {text}");
                _reportedShader = true;
                return;
            }
        }
    }
}
