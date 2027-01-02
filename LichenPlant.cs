using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// A lichen's colour from its genes (LichenLook.cs) and its bleaching in polluted air. The art's lichen is painted neutral grey and each plant gets its
    /// own copy of the texture with the lichen rectangles multiplied by its colours. While the game's "polluted air" state is on for the plant its bleach
    /// rises, at a speed and to a depth that its genes set, and when the air is clean it falls again, more slowly. (The bleach is not saved: a loaded game
    /// starts every lichen unbleached and the next few seconds of polluted air bring it back.)
    /// </summary>
    public class LichenPlant : MonoBehaviour
    {
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        // Draft numbers for the user to set.
        private const float SecondsToBleach = 600f, RecoverySlower = 3f;

        // Where the art puts the two grey lichen surfaces (pixel rectangles in the full-size picture, y counted down from the top, upper bounds exclusive).
        private const string TextureFile = "ItemLichen_Dif.png";
        private const int FullSize = 512;
        private static readonly int[] LichenZone = { 0, 0, 256, 256 }, RimZone = { 256, 0, 512, 256 }; // the art's LICHEN and RIM
        private const int Side = FullSize / 2, MaxTextures = 150;
        private static Color32[] _base;
        private static bool _baseTried;
        private static readonly Dictionary<long, Texture2D> Textures = new Dictionary<long, Texture2D>();
        private static bool _warnedFull;

        private Plant _plant;
        private float _next;
        private float _bleach;
        private string _last = "";
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        private void Update()
        {
            if (_plant == null) _plant = GetComponent<Plant>();
            if (_plant == null || _plant.IsCursor || _plant.ReferenceId == 0L) return;
            var genes = _plant.Genes;
            if (genes == null) return;
            var look = LichenColours.From(RoseColour.Values(genes));

            // the game's polluted air state decides (read every frame, for the bleach's timing)
            bool polluted = _plant.PlantStatus.GetCurrentState(PlantStatusType.UnDesiredGas) && !_plant.IsDead;
            float dt = Time.deltaTime;
            if (polluted) _bleach += dt * look.BleachSpeed / SecondsToBleach;
            else _bleach -= dt * look.BleachSpeed / (SecondsToBleach * RecoverySlower);
            _bleach = Mathf.Clamp(_bleach, 0f, look.BleachDepth);

            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            var body = Rgb.Lerp(look.Body, LichenColours.Bleached, _bleach);
            var rim = Rgb.Lerp(look.Rim, LichenColours.Bleached, _bleach);
            string now = Hash(body) + "," + Hash(rim);
            if (now == _last) return;
            bool first = _last.Length == 0;
            _last = now;
            var texture = Composite(body, rim);
            if (texture == null) return;

            int set = 0, count = _plant.GrowthStates.Count;
            for (int stage = 0; stage < count - 1; stage++) // the dead patch keeps its own brown paint
            {
                var renderer = _plant.GrowthStates[stage].Visualizer;
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_block);
                _block.SetColor(Tint, Color.white);
                _block.SetTexture(MainTex, texture);
                renderer.SetPropertyBlock(_block);
                set++;
            }
            if (first) Plugin.Log.LogInfo($"[Gardens] Lichen {_plant.ReferenceId}: {look.Kind}, body {RoseColour.Hex(look.Body)}, bleach x{look.BleachSpeed:0.00} to {look.BleachDepth:0.00} (genes gas tolerance {RoseColour.Values(genes).UndesiredGasTolerance:0.00}, resistance {RoseColour.Values(genes).GasResistance:0.00}); set on {set} stage renderer(s).");
        }

        private static int Hash(Rgb c) { var f = Colour(c); return (f.r >> 3) << 10 | (f.g >> 3) << 5 | (f.b >> 3); }
        private static Color32 Colour(Rgb c) => new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.R) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.G) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.B) * 255f), 255);

        private static Texture2D Composite(Rgb body, Rgb rim)
        {
            if (!_baseTried)
            {
                _baseTried = true;
                var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Plants", "Lichen", TextureFile);
                if (!File.Exists(path)) Plugin.Log.LogError($"[Gardens] Lichen texture not found: {path}");
                else
                {
                    var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    ImageConversion.LoadImage(full, File.ReadAllBytes(path));
                    if (full.width != FullSize || full.height != FullSize) Plugin.Log.LogError($"[Gardens] Lichen texture is {full.width} x {full.height}, not the {FullSize} x {FullSize} that its zones are laid out for.");
                    else _base = Halve(full.GetPixels32());
                    Object.Destroy(full);
                }
            }
            if (_base == null) return null;
            long key = ((long)Hash(body) << 15) | (uint)Hash(rim);
            if (Textures.TryGetValue(key, out var found) && found != null) return found;
            if (Textures.Count >= MaxTextures)
            {
                if (!_warnedFull) { _warnedFull = true; Plugin.Log.LogWarning($"[Gardens] {MaxTextures} lichen colourings are in use: the rest keep the grey art."); }
                return null;
            }
            var pixels = (Color32[])_base.Clone();
            Multiply(pixels, LichenZone, Colour(body));
            if (RimZone[2] != 0) Multiply(pixels, RimZone, Colour(rim));
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true) { name = "GardenLichen", wrapMode = TextureWrapMode.Repeat };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            Textures[key] = texture;
            return texture;
        }

        private static void Multiply(Color32[] pixels, int[] r, Color32 colour)
        {
            for (int row = (FullSize - r[3]) / 2; row < (FullSize - r[1]) / 2; row++)
                for (int col = r[0] / 2; col < r[2] / 2; col++)
                {
                    var p = pixels[row * Side + col];
                    pixels[row * Side + col] = new Color32((byte)(p.r * colour.r / 255), (byte)(p.g * colour.g / 255), (byte)(p.b * colour.b / 255), p.a);
                }
        }

        private static Color32[] Halve(Color32[] full)
        {
            var half = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int i = y * 2 * FullSize + x * 2;
                    Color32 a = full[i], b = full[i + 1], c = full[i + FullSize], d = full[i + FullSize + 1];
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
