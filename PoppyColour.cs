using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The poppy's colour from its genes (the rules are in PoppyLook.cs). The art's texture has three flat white zones on the petals (body,
    /// blotch at the base, edge); each plant gets its own copy of the texture with those zones filled, shared with every other plant of the same
    /// colours, as for the rose. The centre, leaves and stems stay as painted.
    /// </summary>
    public class PoppyColour : MonoBehaviour
    {
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        // Where the art puts the zones in PoppyNew/ItemPoppy_Dif.png (512 x 512, y counted down from the top, upper bounds exclusive).
        private static readonly int[][] Zones =
        {
            new[] { 124, 256, 220, 352 }, // body
            new[] { 124, 352, 220, 432 }, // blotch
            new[] { 124, 432, 220, 512 }, // edge
        };
        private const int Side = 256, MaxTextures = 150;
        private static Color32[] _base;
        private static bool _baseTried;
        private static readonly Dictionary<long, Texture2D> Composites = new Dictionary<long, Texture2D>();
        private static bool _warnedFull;

        private Plant _plant;
        private float _next;
        private long _last = -1;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            if (_plant == null) _plant = GetComponent<Plant>();
            if (_plant == null || _plant.IsCursor || _plant.ReferenceId == 0L) return;

            var genes = _plant.Genes;
            if (genes == null) return;
            var values = RoseColour.Values(genes);
            var look = PoppyColours.From(values);
            var texture = Composite(look, out long key);
            if (texture == null || key == _last) return;
            _last = key;

            int set = 0;
            foreach (var stage in _plant.GrowthStates)
            {
                var renderer = stage.Visualizer;
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_block);
                _block.SetColor(Tint, Color.white);
                _block.SetTexture(MainTex, texture);
                renderer.SetPropertyBlock(_block);
                set++;
            }
            Plugin.Log.LogInfo($"[Gardens] Poppy {_plant.ReferenceId}: heat {values.Heat:0.00}, cold {values.Cold:0.00}, pressure {values.LowPressure:0.00}/{values.HighPressure:0.00}, dark {values.DarkPerDay:0.00}; tolerances high-pressure {values.HighPressureTolerance:0.00}, low-pressure {values.LowPressureTolerance:0.00}, low-temperature {values.LowTemperatureTolerance:0.00}, high-temperature {values.HighTemperatureTolerance:0.00}, gas {values.GasResistance:0.00}/{values.UndesiredGasTolerance:0.00}/{values.GasProduction:0.00}, suffocation {values.Suffocation:0.00}, light {values.LightPerDay:0.00}/{values.LightTolerance:0.00}: body {RoseColour.Hex(look.Body)}, blotch {RoseColour.Hex(look.Blotch)} x{look.BlotchStrength:0.00}, edge {RoseColour.Hex(look.Edge)} x{look.EdgeStrength:0.00}, type {(look.TypeName ?? "none")} {look.TypeNearness:0.00}; set on {set} stage renderer(s).");
        }

        /// <summary>The art's texture with the three petal zones filled (an inactive blotch or edge takes the body colour).</summary>
        private static Texture2D Composite(PoppyLook look, out long key)
        {
            key = 0;
            if (!_baseTried)
            {
                _baseTried = true;
                var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Plants", "PoppyNew", "ItemPoppy_Dif.png");
                if (!File.Exists(path)) Plugin.Log.LogError($"[Gardens] Poppy texture not found: {path}");
                else
                {
                    var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    ImageConversion.LoadImage(full, File.ReadAllBytes(path));
                    if (full.width != 512 || full.height != 512) Plugin.Log.LogError($"[Gardens] Poppy texture is {full.width} x {full.height}, not the 512 x 512 that its zones are laid out for.");
                    else _base = Halve(full.GetPixels32());
                    Object.Destroy(full);
                }
            }
            if (_base == null) return null;

            var zones = new[]
            {
                Colour(look.Body),
                Colour(Rgb.Lerp(look.Body, look.Blotch, look.BlotchStrength)),
                Colour(Rgb.Lerp(look.Body, look.Edge, look.EdgeStrength)),
            };
            foreach (var c in zones) key = (key << 12) | (uint)((c.r >> 4) << 8 | (c.g >> 4) << 4 | (c.b >> 4));
            if (Composites.TryGetValue(key, out var found) && found != null) return found;
            if (Composites.Count >= MaxTextures)
            {
                if (!_warnedFull) { _warnedFull = true; Plugin.Log.LogWarning($"[Gardens] {MaxTextures} poppy colourings are in use: the rest keep the white petals."); }
                return null;
            }

            var pixels = (Color32[])_base.Clone();
            for (int z = 0; z < Zones.Length; z++)
            {
                var r = Zones[z];
                var fill = zones[z];
                fill.r = (byte)(fill.r >> 4 << 4 | fill.r >> 4); fill.g = (byte)(fill.g >> 4 << 4 | fill.g >> 4); fill.b = (byte)(fill.b >> 4 << 4 | fill.b >> 4);
                for (int row = (512 - r[3]) / 2; row < (512 - r[1]) / 2; row++)
                    for (int col = r[0] / 2; col < r[2] / 2; col++) pixels[row * Side + col] = fill;
            }
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true) { name = "GardenPoppy", wrapMode = TextureWrapMode.Repeat };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            Composites[key] = texture;
            return texture;
        }

        private static Color32 Colour(Rgb c) => new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.R) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.G) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.B) * 255f), 255);

        private static Color32[] Halve(Color32[] full)
        {
            var half = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int i = y * 2 * 512 + x * 2;
                    Color32 a = full[i], b = full[i + 1], c = full[i + 512], d = full[i + 513];
                    half[y * Side + x] = new Color32((byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4), (byte)((a.b + b.b + c.b + d.b) / 4), 255);
                }
            return half;
        }
    }
}
