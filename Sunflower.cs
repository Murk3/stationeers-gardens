using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>
    /// A sunflower's kernels and a poppy's seeds are their crop, eaten or planted like wheat. The game counts a crop as soon as a plant is in
    /// flower, but the head or pods have not formed then, so the count is held at nothing until the seeding stage that follows.
    /// </summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.SetNextStage))]
    internal static class SunflowerHead
    {
        private static void Postfix(Plant __instance)
        {
            if (__instance.PrefabName != GardenPlants.Sunflower && __instance.PrefabName != GardenPlants.Poppy || !GameManager.RunSimulation || !__instance.IsMature) return;
            if (__instance.IsSeeding)
            {
                __instance.lifeRequirements.SetHarvestQuantityOnMature();
                // the flowers come on top of the seeds
                if (__instance.PrefabName == GardenPlants.Poppy && PoppyFlower.Ready) __instance.HarvestQuantity += PoppyFlower.PerPlant;
            }
            else __instance.HarvestQuantity = 0;
        }
    }
}
