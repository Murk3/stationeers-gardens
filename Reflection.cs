using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using UnityEngine;
using UnityEngine.Rendering;

namespace Murk.Gardens
{
    /// <summary>
    /// A gaze ornament mirrors its surroundings: a small reflection probe at its middle takes a 128 pixel snapshot every
    /// second while the player is within 10 m. Nothing is drawn on a dedicated server.
    /// </summary>
    internal class GazeReflection : MonoBehaviour
    {
        private const int Pixels = 128;
        private const float Every = 1f, Within = 10f;

        private static bool _told;

        private Structure _self;
        private Renderer _renderer;
        private ReflectionProbe _probe;
        private float _next;

        private void Start() => _self = GetComponent<Structure>();

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + Every;
            if (_self == null || _self.IsCursor || _self.ReferenceId == 0L || GameManager.IsBatchMode) return;
            var eye = Camera.main;
            if (eye == null || (eye.transform.position - transform.position).sqrMagnitude > Within * Within) return;
            if (_probe == null && !Make()) return;
            _probe.transform.position = _renderer.bounds.center;
            _probe.RenderProbe();
        }

        private bool Make()
        {
            _renderer = GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.enabled);
            if (_renderer == null) return false;
            if (!_told)
            {
                _told = true;
                Plugin.Log.LogInfo($"[Gardens] Gaze reflections: real-time probes were {(QualitySettings.realtimeReflectionProbes ? "on" : "off")} in the game's quality settings; material {_renderer.sharedMaterial?.shader?.name}.");
            }
            QualitySettings.realtimeReflectionProbes = true; // without it the snapshot is never taken
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Simple;

            var go = new GameObject("GardenReflection");
            go.transform.SetParent(transform, false);
            _probe = go.AddComponent<ReflectionProbe>();
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces; // spread over several frames
            _probe.resolution = Pixels;
            _probe.size = new Vector3(1.2f, 1.6f, 1.2f);
            _probe.importance = 10;
            _probe.nearClipPlane = 0.05f;
            _probe.farClipPlane = 20f;
            _probe.shadowDistance = 0f;
            _probe.hdr = false;
            _probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            _probe.backgroundColor = Color.black;
            return true;
        }
    }
}
