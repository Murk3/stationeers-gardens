using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>
    /// The planting bed's water is the water lying in its grid cell. A dry bed reports no water source at all, which
    /// is what Plants and Nutrition looks at to stop a plant exchanging gas (without that mod, a dry bed behaves like a
    /// dry tray). Both mods' code reads the planter's WaterAtmosphere, so nothing else is needed for either.
    /// </summary>
    [HarmonyPatch(typeof(HydroponicTray), nameof(HydroponicTray.WaterAtmosphere), MethodType.Getter)]
    internal static class BedWaterPatch
    {
        /// <summary>
        /// While set, a dry bed still hands out its cell: during hand watering, so it can be wetted, and during a plant's drink,
        /// because the game reads the source again after removing the water and must not get nothing back halfway through.
        /// </summary>
        [ThreadStatic] internal static bool KeepCell;

        private static bool Prefix(HydroponicTray __instance, ref Atmosphere __result)
        {
            if (__instance.PrefabHash != Content.BedHash) return true;

            // The cell's own air only: outdoors in vacuum there is none, and the bed counts as dry.
            var cell = AtmosphericsController.World?.GetAtmosphereLocal(__instance.WorldGrid);
            bool wet = cell != null && cell.GasMixture.Water.Quantity >= MoleQuantity.One; // the game's own minimum for a drink
            __result = wet || KeepCell ? cell : null;
            return false;
        }
    }

    [HarmonyPatch(typeof(Objects.Electrical.HydroponicsUtils), "WateringDeviceInHand")]
    internal static class BedHandWateringPatch
    {
        private static void Prefix() => BedWaterPatch.KeepCell = true;
        private static void Finalizer() => BedWaterPatch.KeepCell = false;
    }

    [HarmonyPatch(typeof(Assets.Scripts.Objects.Items.Plant), "TakePlantDrink")]
    internal static class BedDrinkPatch
    {
        private static void Prefix() => BedWaterPatch.KeepCell = true;
        private static void Finalizer() => BedWaterPatch.KeepCell = false;
    }
}
