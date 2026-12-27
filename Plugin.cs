using BepInEx;
using HarmonyLib;

namespace Murk.Gardens
{
    [BepInPlugin(Guid, "Gardens", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.murk.gardens";
        public const string Version = "0.0.1"; // keep in step with About.xml

        internal static BepInEx.Logging.ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            var harmony = new Harmony(Guid);
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (System.Exception e) { Log.LogError($"[Gardens] Patch {type.Name} failed: {e.Message}"); }
            }
            WorldManager.OnGameDataLoaded += GardenPlants.Apply;
            Log.LogInfo("[Gardens] loaded.");
        }
    }
}
