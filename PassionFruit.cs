using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace Murk.Gardens
{
    /// <summary>A passion vine only fruits up a bamboo screen (see PlantShape); sprawling on its mound it gives nothing to pick.</summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.SetNextStage))]
    internal static class PassionFruiting
    {
        private static void Postfix(Plant __instance)
        {
            if (__instance.PrefabName != GardenPlants.PassionFruit || !GameManager.RunSimulation || !__instance.IsMature || __instance.IsSeeding) return;
            if (!PlantShape.ByPlant.TryGetValue(__instance, out var shape) || !shape.OnScreen) __instance.HarvestQuantity = 0;
        }
    }
}
