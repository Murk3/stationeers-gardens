using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>
    /// A living, planted ivy slowly takes pollutant gas out of the air around it: 0.5 mol an hour, however it is planted.
    /// Real ivy did this in sealed-chamber tests; its effect is far smaller than this. Where the gas goes is not modelled.
    /// </summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.OnLifeTick))]
    internal static class IvyCleansAir
    {
        private const double MolesPerHour = 0.5;

        private static void Postfix(Plant __instance, float deltaTime)
        {
            if (__instance.PrefabName != GardenPlants.Ivy || !__instance.IsPlanted || __instance.IsDead) return;
            var air = __instance.BreathingAtmosphere;
            if (air == null || air.IsGlobalAtmosphere) return; // outdoors there is no room to clean
            air.Remove(new MoleQuantity(MolesPerHour / 3600.0 * deltaTime), Chemistry.GasType.Pollutant);
        }
    }
}
