using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Assets.Scripts.Objects.Items;
using ThingImport;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// The chilli's fruit from its genes (the rules are in ChilliLook.cs). The bush is drawn without fruit; each plant's fruiting model is the bush with
    /// fruit meshes of its shape and size added at the art's attach points, and the fruit's colour is the plant's texture with the fruit zone filled
    /// for the stage (unripe, turning, ripe). The picked fruit item is coloured the same way, in its ripe colour.
    /// </summary>
    public class ChilliPlant : MonoBehaviour
    {
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        // Where the art puts the fruit zone in ChilliItem_Dif.png (512 x 512, y counted down from the top, upper bounds exclusive).
        private static readonly int[] Fruit = { 128, 256, 256, 512 };
        private const int Side = 256, MaxTextures = 200;
        private static Color32[] _base;
        private static bool _baseTried;
        private static readonly Dictionary<int, Texture2D> Textures = new Dictionary<int, Texture2D>();
        private static bool _warnedFull;

        // The plant's stage numbers: 0 the item, 1 to 4 the bush, 5 unripe, 6 turning, 7 ripe, 8 dead.
        internal const int Unripe = 5, Turning = 6, Ripe = 7;

        private Plant _plant;
        private float _next;
        private long _last = -1;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        /// <summary>What the plant's genes make of its fruit; read by the shape code and the tooltip. Null until the genes are known.</summary>
        internal ChilliLook? Look { get; private set; }
        internal RoseGenes Values;

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            if (_plant == null) _plant = GetComponent<Plant>();
            if (_plant == null || _plant.IsCursor || _plant.ReferenceId == 0L) return;
            var genes = _plant.Genes;
            if (genes == null) return;

            Values = RoseColour.Values(genes);
            var look = ChilliColours.From(Values);
            Look = look;
            long key = Key(look);
            if (key == _last) return;
            _last = key;

            // the picked fruit's own model: three fruits of the plant's shape and size in a small heap
            var item = _plant.GrowthStates.Count > 0 ? _plant.GrowthStates[0].Visualizer : null;
            var filter = item != null ? item.GetComponent<MeshFilter>() : null;
            if (filter != null)
            {
                var heap = ChilliMeshes.Heap(look);
                if (heap != null && filter.sharedMesh != heap) filter.sharedMesh = heap;
            }

            int set = 0;
            for (int stage = 0; stage < _plant.GrowthStates.Count; stage++)
            {
                var renderer = _plant.GrowthStates[stage].Visualizer;
                if (renderer == null) continue;
                Rgb? colour = stage == 0 || stage == Ripe ? look.Ripe : stage == Unripe ? look.Unripe : stage == Turning ? look.Turning : (Rgb?)null;
                if (colour == null) continue;
                var texture = Composite(colour.Value);
                if (texture == null) continue;
                renderer.GetPropertyBlock(_block);
                _block.SetColor(Tint, Color.white);
                _block.SetTexture(MainTex, texture);
                renderer.SetPropertyBlock(_block);
                set++;
            }
            Plugin.Log.LogInfo($"[Gardens] Chilli {_plant.ReferenceId}: shape {look.ShapeName}, size {look.Size:0.00}, unripe {RoseColour.Hex(look.Unripe)}, turning {RoseColour.Hex(look.Turning)}, ripe {RoseColour.Hex(look.Ripe)} ({look.RipeName}){(look.StaysGreen ? ", stays green" : look.Direct ? ", ripens direct" : "")}, heat {look.Heat:0.00} ({look.HeatName}, {ChilliColours.Scoville(look.Heat):N0} Scoville); genes dry {Values.DroughtTolerance:0.00}/{Values.WaterUsage:0.00}, warm {Values.Heat:0.00}/{Values.HighTemperatureTolerance:0.00}, growth {Values.GrowthSpeed:0.00}, ripe-colour loci {Values.DarknessTolerance:0.00}/{Values.LightTolerance:0.00}/{Values.LightPerDay:0.00}, suffocation {Values.Suffocation:0.00}, cold tolerance {Values.LowTemperatureTolerance:0.00}, pressure {Values.LowPressure:0.00}/{Values.HighPressure:0.00}, dark per day {Values.DarkPerDay:0.00}; set on {set} stage renderer(s).");
        }

        private static long Key(ChilliLook look) => ((long)Hash(look.Unripe) << 40) ^ ((long)Hash(look.Turning) << 20) ^ Hash(look.Ripe) ^ ((long)look.Shape << 60) ^ ((long)Mathf.RoundToInt(look.Size * 10f) << 52);
        private static int Hash(Rgb c) { var f = Colour(c); return (f.r >> 4) << 8 | (f.g >> 4) << 4 | (f.b >> 4); }
        private static Color32 Colour(Rgb c) => new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.R) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.G) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.B) * 255f), 255);

        /// <summary>The art's texture with the fruit zone filled with one colour.</summary>
        private static Texture2D Composite(Rgb colour)
        {
            if (!_baseTried)
            {
                _baseTried = true;
                var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Plants", "Chilli", "ChilliItem_Dif.png");
                if (!File.Exists(path)) Plugin.Log.LogError($"[Gardens] Chilli texture not found: {path}");
                else
                {
                    var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    ImageConversion.LoadImage(full, File.ReadAllBytes(path));
                    if (full.width != 512 || full.height != 512) Plugin.Log.LogError($"[Gardens] Chilli texture is {full.width} x {full.height}, not the 512 x 512 that its zones are laid out for.");
                    else _base = Halve(full.GetPixels32());
                    Object.Destroy(full);
                }
            }
            if (_base == null) return null;
            var fill = Colour(colour);
            fill.r = (byte)(fill.r >> 4 << 4 | fill.r >> 4); fill.g = (byte)(fill.g >> 4 << 4 | fill.g >> 4); fill.b = (byte)(fill.b >> 4 << 4 | fill.b >> 4);
            int key = Hash(colour);
            if (Textures.TryGetValue(key, out var found) && found != null) return found;
            if (Textures.Count >= MaxTextures)
            {
                if (!_warnedFull) { _warnedFull = true; Plugin.Log.LogWarning($"[Gardens] {MaxTextures} chilli colours are in use: the rest keep white fruit."); }
                return null;
            }
            var pixels = (Color32[])_base.Clone();
            for (int row = (512 - Fruit[3]) / 2; row < (512 - Fruit[1]) / 2; row++)
                for (int col = Fruit[0] / 2; col < Fruit[2] / 2; col++) pixels[row * Side + col] = fill;
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true) { name = "GardenChilli", wrapMode = TextureWrapMode.Repeat };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            Textures[key] = texture;
            return texture;
        }

        /// <summary>The 512 x 512 pixels at half size, each the average of four over the opaque pixels (alpha kept, for the leaf cards).</summary>
        private static Color32[] Halve(Color32[] full)
        {
            var half = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int i = y * 2 * 512 + x * 2;
                    Color32 a = full[i], b = full[i + 1], c = full[i + 512], d = full[i + 513];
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

    /// <summary>Builds a chilli bush's fruiting model: the bush with fruit of the plant's shape and size put at the art's attach points.</summary>
    internal static class ChilliMeshes
    {
        private const int Fruits = 14; // how many of the art's 32 sockets carry a fruit (a draft number)
        private static readonly string[] FruitNames = { "ChilliFruitLong", "ChilliFruitCone", "ChilliFruitRound", "ChilliFruitLantern" };
        private static readonly Mesh[] FruitMeshes = new Mesh[4];
        private static Dictionary<int, List<(Vector3 Pos, Vector3 Dir)>> _sockets;
        private static readonly Dictionary<(int Bush, int Shape, int Size), Mesh> Built = new Dictionary<(int, int, int), Mesh>();
        private static bool _failed;

        /// <summary>The bush mesh of a form (0 free, 1 wall, 2 corner) with the fruit added; null if the art could not be read.</summary>
        internal static Mesh Compose(Mesh bush, int form, ChilliLook look)
        {
            if (_failed || bush == null) return null;
            int size = Mathf.RoundToInt(look.Size * 10f);
            var key = (bush.GetInstanceID() * 3 + form, look.Shape, size);
            if (Built.TryGetValue(key, out var found) && found != null) return found;
            if (!Load()) return null;
            var fruit = FruitMeshes[look.Shape];
            if (fruit == null || !_sockets.TryGetValue(form, out var sockets) || sockets.Count < Fruits) return null;

            var vertices = new List<Vector3>(bush.vertices);
            var normals = new List<Vector3>(bush.normals);
            var uvs = new List<Vector2>(bush.uv);
            var triangles = new List<int>(bush.triangles);
            var fv = fruit.vertices; var fn = fruit.normals; var fu = fruit.uv; var ft = fruit.triangles;
            float scale = size / 10f;
            for (int n = 0; n < Fruits; n++)
            {
                var socket = sockets[n]; // the art's order spreads the first N over the whole bush
                // the game mirrors a loaded model left to right, so the sockets (in the art's frame) are mirrored too
                var position = new Vector3(-socket.Pos.x, socket.Pos.y, socket.Pos.z);
                var direction = new Vector3(-socket.Dir.x, socket.Dir.y, socket.Dir.z).normalized;
                var rotation = Quaternion.FromToRotation(Vector3.down, direction) * Quaternion.AngleAxis(n * 137f, Vector3.down);
                float jitter = scale * (0.92f + 0.16f * ((n * 7) % 5) / 4f);
                int first = vertices.Count;
                for (int i = 0; i < fv.Length; i++)
                {
                    vertices.Add(position + rotation * (fv[i] * jitter));
                    normals.Add(rotation * fn[i]);
                    uvs.Add(fu[i]);
                }
                for (int i = 0; i < ft.Length; i++) triangles.Add(first + ft[i]);
            }
            var mesh = new Mesh { name = bush.name + "Fruit" + look.ShapeName + size, indexFormat = vertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            Built[key] = mesh;
            return mesh;
        }

        // Each shape's length and width at scale 1, from the art's report.
        private static readonly float[] Length = { 0.110f, 0.068f, 0.040f, 0.054f };
        private static readonly float[] Width = { 0.027f, 0.025f, 0.028f, 0.046f };
        private static readonly Dictionary<(int Shape, int Size), Mesh> Heaps = new Dictionary<(int, int), Mesh>();

        /// <summary>The picked fruit's model: three fruits of the look's shape and size lying in a small heap, two side by side and one across on top.</summary>
        internal static Mesh Heap(ChilliLook look)
        {
            if (_failed) return null;
            int size = Mathf.RoundToInt(look.Size * 10f);
            var key = (look.Shape, size);
            if (Heaps.TryGetValue(key, out var found) && found != null) return found;
            if (!Load()) return null;
            var fruit = FruitMeshes[look.Shape];
            if (fruit == null) return null;
            float scale = size / 10f, length = Length[look.Shape] * scale, width = Width[look.Shape] * scale;
            // (position of the stem end, the direction the fruit points) for each of the three
            var placed = new (Vector3 Pos, Vector3 Dir)[]
            {
                (new Vector3(-length / 2f, width / 2f, -width * 0.6f), new Vector3(1f, 0f, 0.06f)),
                (new Vector3(-length / 2f, width / 2f, width * 0.6f), new Vector3(1f, 0f, -0.05f)),
                (new Vector3(-width * 0.5f, width * 1.3f, -length / 2f), new Vector3(0.05f, 0f, 1f)),
            };
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var triangles = new List<int>();
            var fv = fruit.vertices; var fn = fruit.normals; var fu = fruit.uv; var ft = fruit.triangles;
            foreach (var (pos, dir) in placed)
            {
                var rotation = Quaternion.FromToRotation(Vector3.down, dir.normalized);
                int first = vertices.Count;
                for (int i = 0; i < fv.Length; i++) { vertices.Add(pos + rotation * (fv[i] * scale)); normals.Add(rotation * fn[i]); uvs.Add(fu[i]); }
                for (int i = 0; i < ft.Length; i++) triangles.Add(first + ft[i]);
            }
            var mesh = new Mesh { name = "ChilliHeap" + look.ShapeName + size };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            Heaps[key] = mesh;
            return mesh;
        }

        private static bool Load()
        {
            if (_sockets != null) return true;
            try
            {
                var folder = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Plants", "Chilli");
                var path = Path.Combine(folder, "ChilliSockets.txt");
                if (!File.Exists(path)) { Plugin.Log.LogError($"[Gardens] Chilli sockets not found: {path}"); _failed = true; return false; }
                var sockets = new Dictionary<int, List<(Vector3, Vector3)>> { { 0, new List<(Vector3, Vector3)>() }, { 1, new List<(Vector3, Vector3)>() }, { 2, new List<(Vector3, Vector3)>() } };
                foreach (var line in File.ReadAllLines(path))
                {
                    var t = line.Trim();
                    if (t.Length == 0 || t[0] == '#') continue;
                    var p = t.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 8) continue;
                    int form = p[0] == "Free" ? 0 : p[0] == "Wall" ? 1 : p[0] == "Corner" ? 2 : -1;
                    if (form < 0) continue;
                    float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                    sockets[form].Add((new Vector3(F(2), F(3), F(4)), new Vector3(F(5), F(6), F(7))));
                }
                for (int i = 0; i < FruitNames.Length; i++)
                {
                    FruitMeshes[i] = StreamingAssetLoader.LoadMesh(new MeshReference { Path = "Art/Plants/Chilli/" + FruitNames[i] + ".obj" }, 1f);
                    if (FruitMeshes[i] == null) Plugin.Log.LogError($"[Gardens] {FruitNames[i]}.obj not found.");
                }
                _sockets = sockets;
                Plugin.Log.LogInfo($"[Gardens] Chilli art read: sockets {sockets[0].Count}/{sockets[1].Count}/{sockets[2].Count}, fruit meshes {(FruitMeshes[0] != null ? 1 : 0) + (FruitMeshes[1] != null ? 1 : 0) + (FruitMeshes[2] != null ? 1 : 0) + (FruitMeshes[3] != null ? 1 : 0)}.");
                return true;
            }
            catch (System.Exception e) { Plugin.Log.LogError($"[Gardens] Chilli art not read: {e}"); _failed = true; return false; }
        }
    }
}
