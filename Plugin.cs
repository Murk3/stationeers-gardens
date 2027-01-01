using BepInEx;
using HarmonyLib;

namespace Murk.Gardens
{
    [BepInPlugin(Guid, "Gardens", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.murk.gardens";
        public const string Version = "0.2.0"; // keep in step with About.xml

        internal static BepInEx.Logging.ManualLogSource Log;

        /// <summary>For play testing the rose's colours: multiplies the gene values the colour is read from (1 is the real thing; a starting seed's genes are within 0.05).</summary>
        internal static BepInEx.Configuration.ConfigEntry<float> ColourGeneGain;

        private void Awake()
        {
            Log = Logger;
            ColourGeneGain = Config.Bind("Rose", "ColourGeneGain", 1f, "Play testing only: multiplies the rose's and the poppy's gene values before their colours are worked out. 1 is the real thing.");
            var harmony = new Harmony(Guid);
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (System.Exception e) { Log.LogError($"[Gardens] Patch {type.Name} failed: {e.Message}"); }
            }
            WorldManager.OnGameDataLoaded += GardenPlants.Apply;
            gameObject.AddComponent<Thorns>();
            Log.LogInfo("[Gardens] loaded.");
        }
    }
}
