using System.Collections.Generic;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// Shows a piece as bare formwork until its gravel is in. These pieces are drawn by their own mesh objects (not from
    /// per-build-state draw data), so the mesh and material are swapped here when the build state changes.
    /// </summary>
    public class StageLook : MonoBehaviour
    {
        public struct Look { public Mesh Mesh; public Material[] Materials; }

        /// <summary>Per prefab, per mesh object in hierarchy order: the formwork and the finished look.</summary>
        internal static readonly Dictionary<int, (Look[] Formwork, Look[] Finished)> Prefabs = new Dictionary<int, (Look[], Look[])>();

        private Structure _self;
        private int _shown = -1;

        private void Update()
        {
            if (_self == null) _self = GetComponent<Structure>();
            if (_self == null || _self.IsCursor || _self.ReferenceId == 0L) return;
            int want = _self.IsStructureCompleted ? 1 : 0;
            if (want == _shown || !Prefabs.TryGetValue(_self.PrefabHash, out var looks)) return;
            var set = want == 1 ? looks.Finished : looks.Formwork;
            var filters = GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length && i < set.Length; i++)
            {
                if (set[i].Mesh == null) continue;
                filters[i].sharedMesh = set[i].Mesh;
                var renderer = filters[i].GetComponent<MeshRenderer>();
                if (renderer != null && set[i].Materials != null) renderer.sharedMaterials = set[i].Materials;
            }
            _shown = want;
        }
    }
}
