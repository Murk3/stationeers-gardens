using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>
    /// A colonist in an Eva Suit who stands within reach of a flowering rose may catch the suit on a thorn: a small leak, mended with duct tape.
    /// Once a second, on the host only: within 0.4 m of a planted, living rose from its flowering stage on, a 2% chance, and 0.02 more leak
    /// (the game's own leak runs from 0 to 1, and it adds to it the same way for a hard knock).
    /// </summary>
    public class Thorns : MonoBehaviour
    {
        private const string Suit = "ItemEvaSuit";
        private const float Reach = 0.4f, Chance = 0.02f, Leak = 0.02f, Above = 1.3f, Below = 0.3f;
        private const int Flowering = 4; // the stage with the first flowers (its index in the plant's stages, the seed stage being the first)
        private float _next;

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            if (!GameManager.RunSimulation) return;

            var humans = Human.AllHumans;
            for (int i = humans.Count - 1; i >= 0; i--)
            {
                if (i >= humans.Count) continue;
                var human = humans[i];
                var suit = human != null ? human.Suit : null;
                if (suit == null || suit.AsThing == null || suit.Indestructable || suit.AsThing.PrefabName != Suit) continue;
                if (!Touching(human.ThingTransformPosition)) continue;
                if (Random.value >= Chance) continue;
                suit.LeakRatio = Mathf.Min(suit.LeakRatio + Leak, 1f);
                Plugin.Log.LogInfo($"[Gardens] A rose thorn caught a suit: leak now {suit.LeakRatio:0.000}.");
            }
        }

        private static bool Touching(Vector3 at)
        {
            var plants = Plant.AllPlants;
            for (int i = plants.Count - 1; i >= 0; i--)
            {
                if (i >= plants.Count) continue;
                var plant = plants[i];
                if (plant == null || plant.PrefabName != GardenPlants.Rose || !plant.IsPlanted || plant.IsDead || plant.Stage < Flowering) continue;
                var root = plant.transform.position;
                var flat = new Vector2(at.x - root.x, at.z - root.z);
                if (flat.sqrMagnitude < Reach * Reach && at.y > root.y - Below && at.y < root.y + Above) return true;
            }
            return false;
        }
    }
}
