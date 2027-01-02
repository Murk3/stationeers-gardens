using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The picked chilli's icon in an inventory slot is one picture for the whole prefab, painted red. Each chilli's icon is the painted picture with
    /// its red skin recoloured to the fruit's ripe colour (the shading kept), one picture for each colour.
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetThumbnail), new System.Type[0])]
    internal static class ChilliIcon
    {
        private const float PaintedRed = 0.86f; // the red channel of the art's painted red, to read the shading from
        private static Color32[] _base;
        private static int _width, _height;
        private static bool _tried;
        private static int _logged;
        private static readonly Dictionary<int, Sprite> Sprites = new Dictionary<int, Sprite>();

        private static void Postfix(Thing __instance, ref Sprite __result)
        {
            var look = ChilliEffects.LookOf(__instance);
            if (look == null) return;
            var sprite = For(look.Value.Ripe);
            if (sprite != null) __result = sprite;
            // for finding why a just-picked fruit's icon can show the painted red (the first requests only)
            if (_logged < 60 && __instance is Plant plant)
            {
                _logged++;
                Plugin.Log.LogInfo($"[Gardens] Chilli icon asked for {plant.ReferenceId}: {plant.StackedGeneCollections.Count} gene set(s), ripe {RoseColour.Hex(look.Value.Ripe)} ({look.Value.RipeName}), sprite {(sprite != null ? "recoloured" : "painted")}, thread {System.Threading.Thread.CurrentThread.ManagedThreadId}.");
            }
        }

        private static Sprite For(Rgb ripe)
        {
            if (!_tried)
            {
                _tried = true;
                var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Plants", "Chilli", "ItemChilli_Thumb.png");
                if (!File.Exists(path)) Plugin.Log.LogError($"[Gardens] Chilli icon not found: {path}");
                else
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    ImageConversion.LoadImage(texture, File.ReadAllBytes(path));
                    _width = texture.width; _height = texture.height;
                    _base = texture.GetPixels32();
                    Object.Destroy(texture);
                }
            }
            if (_base == null) return null;
            int key = (Mathf.RoundToInt(Mathf.Clamp01(ripe.R) * 15f) << 8) | (Mathf.RoundToInt(Mathf.Clamp01(ripe.G) * 15f) << 4) | Mathf.RoundToInt(Mathf.Clamp01(ripe.B) * 15f);
            if (Sprites.TryGetValue(key, out var found) && found != null) return found;

            var pixels = new Color32[_base.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = _base[i];
                float r = p.r / 255f, g = p.g / 255f, b = p.b / 255f;
                // the red skin: red well above the other two channels (the green stalk and cap, and the background, are left alone)
                float skin = Mathf.Clamp01((r - 1.3f * Mathf.Max(g, b)) / 0.2f);
                if (skin <= 0f || p.a == 0) { pixels[i] = p; continue; }
                float shade = Mathf.Min(r / PaintedRed, 1.3f);
                float nr = Mathf.Clamp01(ripe.R * shade), ng = Mathf.Clamp01(ripe.G * shade), nb = Mathf.Clamp01(ripe.B * shade);
                pixels[i] = new Color32((byte)Mathf.RoundToInt(Mathf.Lerp(r, nr, skin) * 255f), (byte)Mathf.RoundToInt(Mathf.Lerp(g, ng, skin) * 255f), (byte)Mathf.RoundToInt(Mathf.Lerp(b, nb, skin) * 255f), p.a);
            }
            var made = new Texture2D(_width, _height, TextureFormat.RGBA32, false) { name = "GardenChilliIcon", wrapMode = TextureWrapMode.Clamp };
            made.SetPixels32(pixels);
            made.Apply(false, false);
            var sprite = Sprite.Create(made, new Rect(0f, 0f, _width, _height), Vector2.one * 0.5f); // as the game makes its thumbnails
            Sprites[key] = sprite;
            return sprite;
        }
    }
}
