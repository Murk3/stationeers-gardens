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
        private const int SeedsPerRose = 4, SeedsPerMaple = 2;
        private static readonly System.Reflection.MethodBase SetSeeds = AccessTools.PropertySetter(typeof(Plant), "SeedQuantity");

        private static void Postfix(Plant __instance)
        {
            if (__instance.PrefabName != GardenPlants.Sunflower && __instance.PrefabName != GardenPlants.Poppy && __instance.PrefabName != GardenPlants.Rose && __instance.PrefabName != GardenPlants.Maple || !GameManager.RunSimulation || !__instance.IsMature) return;
            if (__instance.IsSeeding)
            {
                // a maple gives two seed packets and nothing else
                if (__instance.PrefabName == GardenPlants.Maple)
                {
                    SetSeeds.Invoke(__instance, new object[] { SeedsPerMaple });
                    __instance.HarvestQuantity = 0;
                    return;
                }
                // a rose gives four seed packets and nothing else (the game gives one and then the crop, so the crop is set to none)
                if (__instance.PrefabName == GardenPlants.Rose)
                {
                    SetSeeds.Invoke(__instance, new object[] { SeedsPerRose });
                    __instance.HarvestQuantity = 0;
                    return;
                }
                __instance.lifeRequirements.SetHarvestQuantityOnMature();
                // the flowers come on top of the seeds
                if (__instance.PrefabName == GardenPlants.Poppy && PoppyFlower.Ready) __instance.HarvestQuantity += PoppyFlower.PerPlant;
            }
            else __instance.HarvestQuantity = 0;
        }
    }

    /// <summary>
    /// The game puts a perennial plant back to the stage before its first mature one, which for the rose is the flowering stage. After its seeds
    /// are picked the rose goes back one further, to the leafy bush without flowers, and has to flower again before it seeds.
    /// </summary>
    [HarmonyPatch(typeof(Plant), "ResetPerennialStage")]
    internal static class RoseRegrowth
    {
        private const int BeforeFlowering = 3; // the leafy bush: the seed stage is index 0, then the drawn stages 00, 01, 02
        private static readonly System.Reflection.MethodBase SetStage = AccessTools.PropertySetter(typeof(Plant), "Stage");
        private static readonly System.Reflection.FieldInfo StageTime = AccessTools.Field(typeof(Plant), "_stageTime");

        private static void Postfix(Plant __instance)
        {
            if (__instance.PrefabName != GardenPlants.Rose || !GameManager.RunSimulation) return;
            SetStage.Invoke(__instance, new object[] { BeforeFlowering });
            StageTime.SetValue(__instance, 0f);
        }
    }

    /// <summary>
    /// A maple whose seeds are picked goes back to being a grown tree without seeds, in the colour it had, and seeds again after a stage.
    /// (The game would put it back to a young tree; the turn of its colour is kept by MapleSeason.)
    /// </summary>
    [HarmonyPatch(typeof(Plant), "ResetPerennialStage")]
    internal static class MapleRegrowth
    {
        private static readonly System.Reflection.MethodBase SetStage = AccessTools.PropertySetter(typeof(Plant), "Stage");
        private static readonly System.Reflection.FieldInfo StageTime = AccessTools.Field(typeof(Plant), "_stageTime");

        private static void Postfix(Plant __instance)
        {
            if (__instance.PrefabName != GardenPlants.Maple || !GameManager.RunSimulation) return;
            SetStage.Invoke(__instance, new object[] { MapleSeason.Mature(MapleSeason.TurnOf(__instance)) });
            StageTime.SetValue(__instance, 0f);
        }
    }
}
