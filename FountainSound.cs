using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Assets.Scripts.Sound;
using UnityEngine;
using UnityEngine.Networking;

namespace Murk.Gardens
{
    /// <summary>
    /// The fountain's own recording (Art/Sounds, see CREDITS.txt) in place of the shower loop it starts with: read from the
    /// mod's folder the first time a fountain asks, its end blended into its start so the loop has no join.
    /// </summary>
    internal static class FountainSound
    {
        private const float BlendSeconds = 3f;
        private static UnityWebRequest _request;
        private static AudioClip _clip;
        private static bool _failed;

        /// <summary>Null while it is loading, or for good if it could not be read (the shower loop stays).</summary>
        private static AudioClip Clip()
        {
            if (_clip != null || _failed) return _clip;
            if (_request == null)
            {
                var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Sounds", "fountain.ogg");
                if (!File.Exists(path)) return Fail("no file " + path);
                _request = UnityWebRequestMultimedia.GetAudioClip(new System.Uri(path).AbsoluteUri, AudioType.OGGVORBIS);
                _request.SendWebRequest();
                return null;
            }
            if (!_request.isDone) return null;
            if (!string.IsNullOrEmpty(_request.error)) return Fail(_request.error);
            try { _clip = Looped(DownloadHandlerAudioClip.GetContent(_request)); }
            catch (System.Exception e) { return Fail(e.Message); }
            _request.Dispose();
            Plugin.Log.LogInfo($"[Gardens] Fountain sound loaded: {_clip.length:0} s loop.");
            return _clip;
        }

        private static AudioClip Fail(string why)
        {
            _failed = true;
            Plugin.Log.LogWarning("[Gardens] Fountain sound not loaded, the shower loop stays: " + why);
            return null;
        }

        private static AudioClip Looped(AudioClip source)
        {
            int channels = source.channels, frames = source.samples;
            int blend = Mathf.Min((int)(BlendSeconds * source.frequency), frames / 4);
            var all = new float[frames * channels];
            source.GetData(all, 0);
            var loop = new float[(frames - blend) * channels];
            System.Array.Copy(all, loop, loop.Length);
            for (int i = 0; i < blend; i++)
            {
                float t = (float)i / blend * Mathf.PI * 0.5f;
                float coming = Mathf.Sin(t), going = Mathf.Cos(t);
                for (int c = 0; c < channels; c++)
                    loop[i * channels + c] = all[i * channels + c] * coming + all[(frames - blend + i) * channels + c] * going;
            }
            var clip = AudioClip.Create("GardenFountain", frames - blend, channels, source.frequency, false);
            clip.SetData(loop, 0);
            return clip;
        }

        /// <summary>Gives a placed fountain's sound event our recording, once it is ready.</summary>
        public static bool TryApply(GameAudioEvent sound)
        {
            var clip = Clip();
            if (clip == null) return false;
            // a copy: the clip data is the shower's too
            var data = (GameAudioClipsData)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(sound.ClipsData, null);
            data.Name = "GardenFountain";
            data.NameHash = Animator.StringToHash("GardenFountainClips");
            data.Clips = new List<AudioClip> { clip };
            data.Looping = true;
            data.RandomStartTime = true; // two fountains are not in step
            sound.Stop(true);
            sound.ClipsData = data;
            return true;
        }
    }
}
