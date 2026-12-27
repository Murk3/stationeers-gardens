using System;
using System.Collections.Generic;
using Assets.Scripts;
using HarmonyLib;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// Another mod's type by its full name, asked of each assembly directly. Harmony's own lookup reads every type in every
    /// loaded assembly, which cost most of a second a time with a full mod list.
    /// </summary>
    internal static class Types
    {
        private static readonly Dictionary<string, Type> Found = new Dictionary<string, Type>();

        public static Type Find(string name)
        {
            if (Found.TryGetValue(name, out var type)) return type;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if ((type = assembly.GetType(name, false)) != null) return Found[name] = type;
            return null;
        }
    }

    /// <summary>
    /// Gravel is Regolith's: without that mod the gravel pieces are not registered, and with it they take the current world's
    /// stone colour (its profile's stoneColor), the colour Regolith gives Stone. Read by reflection, so Gardens has no
    /// compile-time tie to Regolith.
    /// </summary>
    internal static class RegolithLink
    {
        private static Type Store => Types.Find("Murk.Regolith.Profiles.ProfileStore");

        public static bool Installed => Store != null;

        private static readonly List<Material> Materials = new List<Material>();
        private static readonly List<(Assets.Scripts.Objects.Thing Piece, Texture2D Grey)> Icons = new List<(Assets.Scripts.Objects.Thing, Texture2D)>();
        private static bool _armed;

        public static void Tint(Material material) => Materials.Add(material);

        public static void TintIcon(Assets.Scripts.Objects.Thing piece, Texture2D grey) => Icons.Add((piece, grey));

        public static void Arm()
        {
            if (!_armed) { _armed = true; WorldManager.OnGameDataLoaded += Apply; }
            Apply();
        }

        private static Color StoneColour()
        {
            var registry = Types.Find("Murk.Regolith.Content.ContentRegistry");
            var fallback = registry == null ? null : AccessTools.Field(registry, "DefaultStoneColour")?.GetValue(null);
            var colour = fallback is Color f ? f : new Color(0.72f, 0.49f, 0.31f);
            if (string.IsNullOrEmpty(WorldManager.CurrentWorldId)) return colour;
            var profile = AccessTools.Property(Store, "Current")?.GetValue(null, null);
            var c = profile == null ? null : AccessTools.Field(profile.GetType(), "StoneColor")?.GetValue(profile) as float[];
            return c != null && c.Length == 3 ? new Color(c[0], c[1], c[2]) : colour;
        }

        /// <summary>Gravel runs from grey to brown: red is never below green, nor green below blue. (Ice worlds' colours lean blue.)</summary>
        private static Color NeverBluerThanGrey(Color c)
        {
            c.g = Mathf.Min(c.g, c.r);
            c.b = Mathf.Min(c.b, c.g);
            return c;
        }

        private static void Apply()
        {
            try
            {
                var colour = NeverBluerThanGrey(StoneColour());
                var tint = colour * 2f; // the gravel texture is grey around one half, so this brings its average to the stone colour
                tint.a = 1f;
                foreach (var m in Materials)
                    if (m != null && m.HasProperty("_Color")) m.SetColor("_Color", tint);
                foreach (var (piece, grey) in Icons)
                {
                    var tex = new Texture2D(grey.width, grey.height, TextureFormat.RGBA32, true);
                    var pixels = grey.GetPixels();
                    for (int i = 0; i < pixels.Length; i++)
                        pixels[i] = new Color(Mathf.Clamp01(pixels[i].r * tint.r), Mathf.Clamp01(pixels[i].g * tint.g), Mathf.Clamp01(pixels[i].b * tint.b), pixels[i].a);
                    tex.SetPixels(pixels);
                    tex.Apply();
                    var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    piece.Thumbnail = sprite;
                    if (piece.Thumbnails != null)
                        for (int i = 0; i < piece.Thumbnails.Length; i++) piece.Thumbnails[i] = sprite;
                }
                Plugin.Log.LogInfo($"[Gardens] Gravel colour for world '{WorldManager.CurrentWorldId}': {colour}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Gardens] Gravel colour not applied: {e}"); }
        }
    }
}
