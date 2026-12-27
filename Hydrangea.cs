using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>
    /// A hydrangea's colour follows its water as it comes into flower: pink, purple with 1% of Regolith's aluminium
    /// sulphate solution in it (by volume), blue above 5%. Each colour is its own pair of growth stages, so the game saves
    /// and shares it as it does any stage. Gathering its seed takes it back to growing, and the next flowering looks again.
    /// </summary>
    internal static class Hydrangea
    {
        private const string Alum = "regolith:aluminium_sulphate_solution";
        private const float PurpleFrom = 0.01f, BlueAbove = 0.05f;
        private const float LitresPerMoleWater = 0.018f, LitresPerMoleAlum = 0.99f; // Regolith's figure for the solution

        private static System.Func<Atmosphere, string, float> _moles;

        /// <summary>0 pink, 1 purple, 2 blue.</summary>
        private static int Shade(Atmosphere water)
        {
            if (water == null) return 0;
            if (_moles == null)
            {
                var gases = Types.Find("Murk.Regolith.Content.GasCoreGas");
                var method = gases == null ? null : AccessTools.Method(gases, "Moles");
                if (method == null) return 0;
                _moles = (System.Func<Atmosphere, string, float>)method.CreateDelegate(typeof(System.Func<Atmosphere, string, float>));
            }
            float alum = _moles(water, Alum) * LitresPerMoleAlum;
            if (alum <= 0f) return 0;
            float plain = (water.GasMixture.Water.Quantity.ToFloat() + water.GasMixture.PollutedWater.Quantity.ToFloat()) * LitresPerMoleWater;
            float share = alum / (alum + plain);
            return share > BlueAbove ? 2 : share >= PurpleFrom ? 1 : 0;
        }

        [HarmonyPatch(typeof(Plant), nameof(Plant.SetNextStage))]
        private static class FlowerPatch
        {
            private static readonly System.Reflection.MethodInfo SetStage = AccessTools.PropertySetter(typeof(Plant), "Stage");

            private static void Postfix(Plant __instance)
            {
                if (__instance.PrefabName != GardenPlants.Hydrangea) return;
                int pink = __instance.GrowthStates.FindIndex(s => s.Mature);
                if (__instance.Stage != pink) return;
                int shade = Shade(__instance.ParentTray?.WaterAtmosphere);
                if (shade > 0) SetStage.Invoke(__instance, new object[] { pink + 2 * shade });
            }
        }
    }
}
