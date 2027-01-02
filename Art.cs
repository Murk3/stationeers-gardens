using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// Puts the art pass's models and textures (Art/Structures) on a copied vanilla piece. The models are drawn in the
    /// piece's own frame, so nothing is turned or shifted. The text model reader and the placement-preview swap follow
    /// Regolith's (Content/ItemArt.cs, Content/StructureArt.cs).
    /// </summary>
    internal static class Art
    {
        private static string Folder => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Structures");

        private static string Kits => Path.Combine(Path.GetDirectoryName(Folder), "Items");

        private static Texture2D _gravel, _normal, _matte;

        /// <summary>A kit's own model and icon, in the game's flat-colour palette, at its modelled size (as Regolith's kits).</summary>
        public static void Kit(Thing kit, List<Thing> sources)
        {
            var model = Path.Combine(Kits, kit.PrefabName + ".obj");
            var icon = Path.Combine(Kits, kit.PrefabName + ".png");
            var palette = Palette(sources);
            var filters = kit.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToList();
            if (!File.Exists(model) || palette == null || filters.Count == 0)
            {
                Plugin.Log.LogWarning($"[Gardens] {kit.PrefabName} keeps the vanilla kit look (model {File.Exists(model)}, palette {palette != null}, mesh objects {filters.Count}).");
                return;
            }

            var first = filters[0];
            var mesh = ReadObj(model, kit.PrefabName);
            float scale = Mathf.Abs(first.transform.lossyScale.x);
            scale = scale > 0.0001f ? 1f / scale : 1f;
            var from = mesh.bounds.center;
            var to = first.sharedMesh.bounds.center; // sit where the vanilla kit's model sat
            mesh.vertices = mesh.vertices.Select(v => (v - from) * scale + to).ToArray();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            foreach (var mf in filters)
            {
                mf.sharedMesh = mesh;
                var renderer = mf.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.sharedMaterials = new[] { palette };
            }

            // the vanilla kit's colliders are its own shape: one box round the new model instead
            foreach (var old in kit.GetComponentsInChildren<Collider>(true))
            {
                if (old.isTrigger) continue;
                var go = old.gameObject;
                var material = old.sharedMaterial;
                var corners = mesh.vertices.Select(v => go.transform.InverseTransformPoint(first.transform.TransformPoint(v))).ToArray();
                var bounds = new Bounds(corners[0], Vector3.zero);
                foreach (var v in corners) bounds.Encapsulate(v);
                UnityEngine.Object.DestroyImmediate(old);
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center; box.size = bounds.size; box.sharedMaterial = material;
            }

            Preview(kit, InRoot(kit.transform, first, mesh));
            if (File.Exists(icon))
            {
                var tex = Load(icon, false);
                var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                kit.Thumbnail = sprite;
                if (kit.Thumbnails != null)
                    for (int i = 0; i < kit.Thumbnails.Length; i++) kit.Thumbnails[i] = sprite;
            }
            Plugin.Log.LogInfo($"[Gardens] {kit.PrefabName}: kit model and icon applied to {filters.Count} mesh object(s).");
        }

        public const string KnobName = "GardenKnob";

        /// <summary>The sprinkler's head, its turning knob, kit and icons (Art/Sprinkler), in the game's flat-colour palette.</summary>
        public static void Sprinkler(Structure head, Thing kit, List<Thing> sources, Vector3 knobAt, string headFile = "Sprinkler_Head", string knobFile = "Sprinkler_Dial")
        {
            var folder = Path.Combine(Path.GetDirectoryName(Folder), "Sprinkler");
            var headModel = Path.Combine(folder, headFile + ".obj");
            var knobModel = Path.Combine(folder, knobFile + ".obj");
            // until the nozzle's own models are there it borrows the sprinkler's
            if (!File.Exists(headModel)) headModel = Path.Combine(folder, "Sprinkler_Head.obj");
            if (!File.Exists(knobModel)) knobModel = Path.Combine(folder, "Sprinkler_Dial.obj");
            var palette = Palette(sources);
            if (!File.Exists(headModel) || !File.Exists(knobModel) || palette == null)
            {
                Plugin.Log.LogWarning($"[Gardens] {head.PrefabName} keeps the drain's look (head {File.Exists(headModel)}, knob {File.Exists(knobModel)}, palette {palette != null}).");
                return;
            }
            var mesh = ReadObj(headModel, "Sprinkler_Head");
            var root = head.transform;
            int drawn = 0;
            foreach (var mf in head.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.vertices = mesh.vertices.Select(v => mf.transform.InverseTransformPoint(root.TransformPoint(v))).ToArray();
                copy.RecalculateBounds();
                copy.RecalculateTangents();
                mf.sharedMesh = copy;
                var renderer = mf.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.sharedMaterials = new[] { palette };
                drawn++;
            }

            // the drain's own box stays low round the pipe: the raised head gets one of its own, to be pointed at and taken down
            var raised = mesh.vertices.Where(v => v.y > SprinklerArt.Riser).ToArray();
            if (raised.Length > 0)
            {
                var bounds = new Bounds(raised[0], Vector3.zero);
                foreach (var v in raised) bounds.Encapsulate(v);
                var top = new GameObject("GardenHead");
                top.layer = head.gameObject.layer;
                top.transform.SetParent(root, false);
                var box = top.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;
            }

            var knob = new GameObject(KnobName);
            knob.layer = head.gameObject.layer;
            knob.transform.SetParent(root, false);
            knob.transform.localPosition = knobAt;
            var knobMesh = ReadObj(knobModel, "Sprinkler_Dial");
            knobMesh.RecalculateTangents();
            knob.AddComponent<MeshFilter>().sharedMesh = knobMesh;
            knob.AddComponent<MeshRenderer>().sharedMaterial = palette;

            Preview(head, mesh);
            var icon = Path.Combine(folder, head.PrefabName + ".png");
            if (File.Exists(icon)) Icon(head, icon);
            Kit(kit, sources);
            Plugin.Log.LogInfo($"[Gardens] {head.PrefabName}: model applied to {drawn} mesh object(s), knob added.");
        }

        public const string WaterName = "GardenWater";

        /// <summary>The basin, its water surface, button, kit and icons (Art/Fountain) over the copied pump.</summary>
        public static bool HasFountainModel(string name) => File.Exists(FountainPath(name));

        private static string FountainPath(string name) => Path.Combine(Path.GetDirectoryName(Folder), "Fountain", name + ".obj");

        private static readonly Dictionary<string, Mesh> FountainModels = new Dictionary<string, Mesh>();

        /// <summary>A fountain part by name, raised by the lift, read once. Null (and said once) if the file is not there.</summary>
        public static Mesh FountainModel(string name, float lift)
        {
            if (FountainModels.TryGetValue(name, out var mesh)) return mesh;
            var path = FountainPath(name);
            if (!File.Exists(path)) Plugin.Log.LogError($"[Gardens] No model {path}.");
            else
            {
                mesh = ReadObj(path, name);
                mesh.vertices = mesh.vertices.Select(v => v + Vector3.up * lift).ToArray();
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
            }
            FountainModels[name] = mesh;
            return mesh;
        }

        public static void Fountain(Structure head, Thing kit, List<Thing> sources, Fountain.Shape shape)
        {
            var folder = Path.Combine(Path.GetDirectoryName(Folder), "Fountain");
            var basin = Path.Combine(folder, shape.Basin + ".obj");
            var palette = Palette(sources);
            if (!File.Exists(basin) || palette == null)
            {
                Plugin.Log.LogWarning($"[Gardens] {head.PrefabName} keeps the pump's look (basin model {File.Exists(basin)}, palette {palette != null}).");
                return;
            }
            var mesh = ReadObj(basin, shape.Basin);
            mesh.vertices = mesh.vertices.Select(v => v + Vector3.up * FountainArt.Lift).ToArray();
            mesh.RecalculateBounds();
            var root = head.transform;
            bool placed = false;
            foreach (var mf in head.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                if (placed) { mf.sharedMesh = new Mesh { name = "none" }; continue; }
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.vertices = mesh.vertices.Select(v => mf.transform.InverseTransformPoint(root.TransformPoint(v))).ToArray();
                copy.RecalculateBounds();
                copy.RecalculateTangents();
                mf.sharedMesh = copy;
                var renderer = mf.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.sharedMaterials = new[] { palette };
                placed = true;
            }

            var button = Part("GardenButton", Path.Combine(folder, "Fountain_Button.obj"), shape.Button, palette);
            if (button != null) button.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // drawn facing -Z: turned to face up
            // the stones and nozzle stay as they are whichever way the water is set
            var centre = new GameObject("GardenCentre");
            centre.layer = head.gameObject.layer;
            centre.transform.SetParent(root, false);
            centre.transform.localPosition = shape.StonesShift;
            centre.AddComponent<MeshFilter>().sharedMesh = FountainModel(shape.Stones, FountainArt.Lift);
            centre.AddComponent<MeshRenderer>().sharedMaterial = palette;
            var water = Part(WaterName, Path.Combine(folder, shape.Water + ".obj"), Vector3.zero, palette);
            if (water != null)
            {
                water.sharedMesh.colors = Enumerable.Repeat(Color.white, water.sharedMesh.vertexCount).ToArray();
                water.GetComponent<MeshRenderer>().enabled = false;
            }

            Preview(head, mesh);
            var icon = Path.Combine(folder, head.PrefabName + ".png");
            if (File.Exists(icon)) Icon(head, icon);
            if (kit != null) Kit(kit, sources);

            MeshFilter Part(string name, string path, Vector3 at, Material material)
            {
                if (!File.Exists(path)) return null;
                var go = new GameObject(name);
                go.layer = head.gameObject.layer;
                go.transform.SetParent(root, false);
                go.transform.localPosition = at;
                var part = ReadObj(path, name);
                part.RecalculateTangents();
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = part;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                return filter;
            }
        }

        private static void Icon(Thing thing, string path)
        {
            var tex = Load(path, false);
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            thing.Thumbnail = sprite;
            if (thing.Thumbnails != null)
                for (int i = 0; i < thing.Thumbnails.Length; i++) thing.Thumbnails[i] = sprite;
        }

        private static readonly HashSet<string> PlantGhosts = new HashSet<string>();

        /// <summary>
        /// Our plants were given the potato's placement ghost; a picked plant's ghost is its own item model instead (for the chilli, whose model follows
        /// each fruit's genes, the prefab's own heap of long chillies).
        /// </summary>
        internal static void PlantPreview(Plant plant)
        {
            if (plant == null || plant.GrowthStates.Count == 0 || !PlantGhosts.Add(plant.PrefabName)) return;
            var visual = plant.GrowthStates[0].Visualizer;
            var filter = visual != null ? visual.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) { Plugin.Log.LogWarning($"[Gardens] {plant.PrefabName}: no item model to make its placement ghost from."); return; }
            Preview(plant, InRoot(plant.transform, filter, filter.sharedMesh));
        }

        private static Mesh InRoot(Transform root, MeshFilter filter, Mesh mesh)
        {
            var copy = UnityEngine.Object.Instantiate(mesh);
            copy.vertices = mesh.vertices.Select(v => root.InverseTransformPoint(filter.transform.TransformPoint(v))).ToArray();
            copy.RecalculateBounds();
            return copy;
        }

        private static Material Palette(List<Thing> sources)
        {
            foreach (var name in new[] { "ItemKitRecycler", "ItemKitSorter", "ItemKitFurnace", "ItemKitSolarPanel" })
            {
                var kit = sources.FirstOrDefault(q => q != null && q.PrefabName == name);
                if (kit == null) continue;
                foreach (var r in kit.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.mainTexture != null && m.mainTexture.name == "spaceships_dif") return m;
            }
            return null;
        }

        public static bool HasStructureModel(string model) => File.Exists(Path.Combine(Folder, model + ".obj"));

        /// <summary>A garden ornament: one model in one material over the copied table, with its own box, ghost and icon.</summary>
        public static void Ornament(Structure piece, string model, Material material)
        {
            var mesh = ReadObj(Path.Combine(Folder, model + ".obj"), model);
            mesh.RecalculateTangents();
            var root = piece.transform;
            // the table's material changers would fight ours, and throw when the piece is placed
            foreach (var changer in piece.GetComponentsInChildren<Component>(true).Where(c => c != null && c.GetType().Name.Contains("MaterialChanger")).ToList())
                UnityEngine.Object.DestroyImmediate(changer);
            var filters = piece.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToList();
            foreach (var mf in filters)
            {
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.name = model;
                copy.vertices = mesh.vertices.Select(v => mf.transform.InverseTransformPoint(root.TransformPoint(v))).ToArray();
                copy.RecalculateBounds();
                copy.RecalculateTangents();
                mf.sharedMesh = copy;
                var renderer = mf.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.sharedMaterials = new[] { material };
            }
            foreach (var old in piece.GetComponentsInChildren<Collider>(true))
            {
                if (old.isTrigger) continue;
                var go = old.gameObject;
                var physics = old.sharedMaterial;
                var corners = mesh.vertices.Select(v => go.transform.InverseTransformPoint(root.TransformPoint(v))).ToArray();
                var bounds = new Bounds(corners[0], Vector3.zero);
                foreach (var v in corners) bounds.Encapsulate(v);
                UnityEngine.Object.DestroyImmediate(old);
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center; box.size = bounds.size; box.sharedMaterial = physics;
            }
            Preview(piece, mesh);
            var icon = Path.Combine(Folder, model + ".png");
            if (File.Exists(icon))
            {
                var tex = Load(icon, false);
                var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                piece.Thumbnail = sprite;
                if (piece.Thumbnails != null)
                    for (int i = 0; i < piece.Thumbnails.Length; i++) piece.Thumbnails[i] = sprite;
            }
        }

        /// <summary>The bamboo screen's model, texture, preview and icon over the copied cladding.</summary>
        public static void Screen(Structure piece)
        {
            var path = Path.Combine(Folder, "Screen_Panel.obj");
            var texture = Path.Combine(Folder, "Screen_Dif.png");
            if (!File.Exists(path) || !File.Exists(texture))
            {
                Plugin.Log.LogError($"[Gardens] No model or texture for {piece.PrefabName}: it keeps the vanilla look.");
                return;
            }
            var mesh = ReadObj(path, "Screen_Panel");
            var root = piece.transform;
            foreach (var mf in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.name = "Screen_Panel";
                copy.vertices = mesh.vertices.Select(v => mf.transform.InverseTransformPoint(root.TransformPoint(v))).ToArray();
                copy.RecalculateBounds();
                copy.RecalculateTangents();
                mf.sharedMesh = copy;
            }

            var skin = Load(texture, false);
            var flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            flat.SetPixels(Enumerable.Repeat(new Color(0.5f, 0.5f, 1f, 1f), 16).ToArray());
            flat.Apply();
            var matte = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            matte.SetPixels(Enumerable.Repeat(new Color(0.06f, 0.06f, 0.06f, 0.1f), 16).ToArray());
            matte.Apply();
            foreach (var r in piece.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = r.sharedMaterials.Select(source =>
                {
                    if (source == null) return null;
                    var m = new Material(source);
                    if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", skin);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
                    foreach (var p in new[] { "_Normal", "_BumpMap" })
                        if (m.HasProperty(p)) m.SetTexture(p, flat);
                    if (m.HasProperty("_SpecularTex")) m.SetTexture("_SpecularTex", matte);
                    return m;
                }).ToArray();

            Preview(piece, mesh);
            var box = piece.GetComponent<BoxCollider>();
            if (box != null) { box.center = mesh.bounds.center; box.size = mesh.bounds.size; }
            var icon = Path.Combine(Folder, piece.PrefabName + ".png");
            if (File.Exists(icon)) Icon(piece, icon);
        }

        /// <summary>Gravel mesh, textures, preview and icon on <paramref name="piece"/>. False (and logged) if the model is missing.</summary>
        public static bool Dress(Structure piece, string model, string icon)
        {
            var path = Path.Combine(Folder, model + ".obj");
            if (!File.Exists(path)) { Plugin.Log.LogError($"[Gardens] No model {path}: {piece.PrefabName} keeps the vanilla look."); return false; }
            var mesh = ReadObj(path, model);

            var root = piece.transform;
            foreach (var mf in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.name = model;
                copy.vertices = mesh.vertices.Select(v => mf.transform.InverseTransformPoint(root.TransformPoint(v))).ToArray();
                copy.RecalculateBounds();
                copy.RecalculateTangents(); // for the normal map
                mf.sharedMesh = copy;
            }

            Wear(piece.gameObject);
            Preview(piece, mesh);

            var box = piece.GetComponent<BoxCollider>();
            if (box != null) { box.center = mesh.bounds.center; box.size = mesh.bounds.size; }

            var iconPath = Path.Combine(Folder, icon + ".png");
            if (File.Exists(iconPath))
            {
                var tex = Load(iconPath, false);
                RegolithLink.TintIcon(piece, tex); // sets the thumbnail in the world's stone colour
            }
            return true;
        }

        public const string EdgeName = "GravelEdge";

        /// <summary>
        /// The iron sides of filled flat gravel, on their own mesh object so they can be spray painted: the game paints whatever
        /// wears the piece's paint material, which the gravel does not. Unpainted they are the game's grey.
        /// </summary>
        public static void Edge(Structure piece, Thing kit, List<Thing> sources)
        {
            var path = Path.Combine(Folder, "Gravel_Panel_Edge.obj");
            var grey = sources.Select(p => p == null ? null : p.PaintableMaterial)
                .FirstOrDefault(m => m != null && m.mainTexture != null && (m.mainTexture.name == "color_gray" || m.mainTexture.name == "color_grey"));
            var paint = grey != null ? grey : piece.PaintableMaterial;
            if (!File.Exists(path) || paint == null)
            {
                Plugin.Log.LogWarning($"[Gardens] {piece.PrefabName}: no edge (model {File.Exists(path)}, paint material {paint != null}).");
                return;
            }
            var mesh = ReadObj(path, EdgeName);
            var go = new GameObject(EdgeName);
            go.transform.SetParent(piece.transform, false);
            go.layer = piece.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = paint;
            piece.PaintableMaterial = paint;
            kit.PaintableMaterial = paint; // a new piece takes its kit's colour: start grey, not the cladding kit's colour
            Plugin.Log.LogInfo($"[Gardens] {piece.PrefabName}: iron edge added, paint material {paint.name}.");
        }

        private static Texture2D _edging, _flat;

        /// <summary>Records the unfilled stage: the art pass's bare edging, in plain iron (no stone colour, no gravel relief).</summary>
        public static void Formwork(Structure piece, string model)
        {
            var path = Path.Combine(Folder, model + ".obj");
            var texture = Path.Combine(Folder, "tex_garden_edging.png");
            if (!File.Exists(path) || !File.Exists(texture))
            {
                Plugin.Log.LogWarning($"[Gardens] {piece.PrefabName}: no {model} model or edging texture, so the unfilled stage looks finished.");
                return;
            }
            if (_edging == null) _edging = Load(texture, false);
            if (_flat == null)
            {
                _flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
                _flat.SetPixels(Enumerable.Repeat(new Color(0.5f, 0.5f, 1f, 1f), 16).ToArray());
                _flat.Apply();
            }
            var mesh = ReadObj(path, model);
            var root = piece.transform;
            var filters = piece.GetComponentsInChildren<MeshFilter>(true);
            var formwork = new StageLook.Look[filters.Length];
            var finished = new StageLook.Look[filters.Length];
            for (int i = 0; i < filters.Length; i++)
            {
                var mf = filters[i];
                var renderer = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || renderer == null) continue;
                if (mf.name == EdgeName)
                {
                    // the formwork has its own boards there; and no material swap, so paint stays on the edge
                    formwork[i] = new StageLook.Look { Mesh = new Mesh { name = "none" } };
                    finished[i] = new StageLook.Look { Mesh = mf.sharedMesh };
                    continue;
                }
                finished[i] = new StageLook.Look { Mesh = mf.sharedMesh, Materials = renderer.sharedMaterials };
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.name = model;
                copy.vertices = mesh.vertices.Select(v => mf.transform.InverseTransformPoint(root.TransformPoint(v))).ToArray();
                copy.RecalculateBounds();
                copy.RecalculateTangents();
                formwork[i] = new StageLook.Look { Mesh = copy, Materials = renderer.sharedMaterials.Select(m => Iron(m)).ToArray() };
            }
            StageLook.Prefabs[piece.PrefabHash] = (formwork, finished);
            piece.gameObject.AddComponent<StageLook>();
            Plugin.Log.LogInfo($"[Gardens] {piece.PrefabName}: formwork set for {formwork.Count(l => l.Mesh != null)} of {filters.Length} mesh object(s).");
        }

        private static Material Iron(Material source)
        {
            if (source == null) return null;
            var material = new Material(source);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", _edging);
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            foreach (var p in new[] { "_Normal", "_BumpMap" })
                if (material.HasProperty(p)) material.SetTexture(p, _flat);
            return material;
        }

        private static Texture2D Load(string path, bool linear)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
            tex.LoadImage(File.ReadAllBytes(path));
            tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
        }

        /// <summary>Own copies of the piece's materials, so the vanilla shared ones are never touched.</summary>
        private static void Wear(GameObject go)
        {
            if (_gravel == null) _gravel = Load(Path.Combine(Folder, "tex_gravel.png"), false);
            if (_normal == null) _normal = Load(Path.Combine(Folder, "tex_gravel_normal.png"), true);
            if (_matte == null)
            {
                _matte = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                _matte.SetPixels(Enumerable.Repeat(new Color(0.06f, 0.06f, 0.06f, 0.1f), 16).ToArray());
                _matte.Apply();
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var materials = r.sharedMaterials.Select(Gravelled).ToArray();
                r.sharedMaterials = materials;
            }
        }

        private static Material Gravelled(Material source)
        {
            if (source == null) return null;
            var m = new Material(source);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", _gravel);
            foreach (var p in new[] { "_Normal", "_BumpMap" })
                if (m.HasProperty(p)) m.SetTexture(p, _normal);
            // the vanilla shine map belongs to the vanilla texture's layout; stone is dull
            if (m.HasProperty("_SpecularTex")) m.SetTexture("_SpecularTex", _matte);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.05f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            RegolithLink.Tint(m);
            return m;
        }

        /// <summary>The placement ghost is the prefab's own Blueprint object: copy it and give it the new shape.</summary>
        private static void Preview(Thing piece, Mesh mesh)
        {
            if (piece.Blueprint == null) return;
            var bp = UnityEngine.Object.Instantiate(piece.Blueprint, piece.transform.parent);
            bp.name = piece.PrefabName + "_blueprint";
            bp.transform.localPosition = Vector3.zero;
            bp.transform.localRotation = Quaternion.identity;
            foreach (var mf in bp.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.vertices = mesh.vertices.Select(v => mf.transform.InverseTransformPoint(bp.transform.TransformPoint(v))).ToArray();
                copy.RecalculateBounds();
                mf.sharedMesh = copy;
            }
            var wire = bp.GetComponent<Wireframe>();
            if (wire != null)
            {
                wire.BlueprintBounds = mesh.bounds;
                wire.WireframeEdges = Box(mesh.bounds);
            }
            piece.Blueprint = bp;
        }

        /// <summary>The twelve edges of the shape's box, relative to its centre (gravel has no edges of its own worth drawing).</summary>
        private static List<Edge> Box(Bounds b)
        {
            var e = b.extents;
            var edges = new List<Edge>();
            foreach (var u in new[] { -1f, 1f })
                foreach (var v in new[] { -1f, 1f })
                {
                    edges.Add(new Edge { Point1 = new Vector3(-e.x, u * e.y, v * e.z), Point2 = new Vector3(e.x, u * e.y, v * e.z) });
                    edges.Add(new Edge { Point1 = new Vector3(u * e.x, -e.y, v * e.z), Point2 = new Vector3(u * e.x, e.y, v * e.z) });
                    edges.Add(new Edge { Point1 = new Vector3(u * e.x, v * e.y, -e.z), Point2 = new Vector3(u * e.x, v * e.y, e.z) });
                }
            return edges;
        }

        /// <summary>Wavefront text: v, vt, vn, f. Blender writes right-handed; Unity wants x mirrored and the winding reversed.</summary>
        private static Mesh ReadObj(string path, string name)
        {
            var pos = new List<Vector3>(); var uv = new List<Vector2>(); var nrm = new List<Vector3>();
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var norms = new List<Vector3>(); var tris = new List<int>();
            var lookup = new Dictionary<string, int>();
            var ci = CultureInfo.InvariantCulture;
            foreach (var raw in File.ReadLines(path))
            {
                var p = raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                switch (p[0])
                {
                    case "v": pos.Add(new Vector3(-float.Parse(p[1], ci), float.Parse(p[2], ci), float.Parse(p[3], ci))); break;
                    case "vt": uv.Add(new Vector2(float.Parse(p[1], ci), float.Parse(p[2], ci))); break;
                    case "vn": nrm.Add(new Vector3(-float.Parse(p[1], ci), float.Parse(p[2], ci), float.Parse(p[3], ci))); break;
                    case "f":
                        var face = new List<int>();
                        for (int i = 1; i < p.Length; i++)
                        {
                            if (!lookup.TryGetValue(p[i], out int at))
                            {
                                var c = p[i].Split('/');
                                at = verts.Count;
                                verts.Add(pos[int.Parse(c[0], ci) - 1]);
                                uvs.Add(c.Length > 1 && c[1].Length > 0 ? uv[int.Parse(c[1], ci) - 1] : Vector2.zero);
                                norms.Add(c.Length > 2 && c[2].Length > 0 ? nrm[int.Parse(c[2], ci) - 1] : Vector3.up);
                                lookup[p[i]] = at;
                            }
                            face.Add(at);
                        }
                        for (int i = 1; i + 1 < face.Count; i++) { tris.Add(face[0]); tris.Add(face[i + 1]); tris.Add(face[i]); }
                        break;
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetNormals(norms); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
