using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>
    /// A hydrangea's colour follows the aluminium it has taken up since it last flowered: pink, purple from 0.5 g, blue from
    /// 2 g. Regolith does the taking up (2 L of water a minute, unharmed) and keeps the count in the save. Each colour is its
    /// own pair of growth stages, so the game saves and shares it as it does any stage.
    /// </summary>
    internal static class Hydrangea
    {
        private const double PurpleFrom = 0.5, BlueFrom = 2.0;    // grams of aluminium

        private static System.Func<Plant, double> _take;

        /// <summary>0 pink, 1 purple, 2 blue. Starts the plant's count again.</summary>
        private static int Shade(Plant plant)
        {
            if (_take == null)
            {
                var feed = Types.Find("Murk.Regolith.Patches.PlantFeed");
                var method = feed == null ? null : AccessTools.Method(feed, "TakeAluminium");
                if (method == null) return 0;
                _take = (System.Func<Plant, double>)method.CreateDelegate(typeof(System.Func<Plant, double>));
            }
            double grams = _take(plant);
            return grams >= BlueFrom ? 2 : grams >= PurpleFrom ? 1 : 0;
        }

        [HarmonyPatch(typeof(Plant), nameof(Plant.SetNextStage))]
        private static class FlowerPatch
        {
            private static readonly System.Reflection.MethodInfo SetStage = AccessTools.PropertySetter(typeof(Plant), "Stage");

            private static void Postfix(Plant __instance)
            {
                if (__instance.PrefabName != GardenPlants.Hydrangea) return;
                int pink = __instance.GrowthStates.FindIndex(s => s.Mature);
                if (__instance.Stage != pink || !GameManager.RunSimulation) return;
                int shade = Shade(__instance);
                if (shade > 0) SetStage.Invoke(__instance, new object[] { pink + 2 * shade });
            }
        }
    }
}
