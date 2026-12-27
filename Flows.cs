using UnityEngine;

namespace Murk.Gardens
{
    /// <summary>The moving water of fountains and the open nozzle: each a particle system hung on the thing it comes from.</summary>
    internal static class Flows
    {
        public const float JetHeight = 0.35f, SpoutSpeed = 0.45f;

        public static float Gravity => Mathf.Max(1f, -Physics.gravity.y);

        public static float FallTime(float height) => Mathf.Sqrt(2f * Mathf.Max(0.02f, height) / Gravity);

        private static ParticleSystem Flow(Transform owner, string name, Vector3 at, Quaternion turn)
        {
            var go = new GameObject(name);
            go.transform.SetParent(owner, false);
            go.transform.localPosition = at;
            go.transform.localRotation = turn;
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var material = SprayEffect.Droplets();
            if (material != null) renderer.sharedMaterial = material;
            return system;
        }

        private static void Stretch(ParticleSystem system)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2f;
        }

        private static void Cone(ParticleSystem system, float rate, float angle, float radius, int most)
        {
            var main = system.main;
            main.maxParticles = most;
            var emission = system.emission;
            emission.rateOverTime = rate;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
        }

        public static ParticleSystem Bubble(Transform owner, Vector3 at)
        {
            var system = Flow(owner, "GardenBubbler", at, Quaternion.LookRotation(Vector3.up));
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.035f);
            main.gravityModifier = 0.6f;
            Cone(system, 180f, 25f, 0.03f, 200);
            return system;
        }

        /// <summary>One thin column falling back on itself. Full: one speed, so the height goes with the world's gravity
        /// (0.35 m in Earth's, 0.9 on Mars, 2 on the Moon). Low: throttled to reach 0.35 m anywhere.</summary>
        public static ParticleSystem Jet(Transform owner, Vector3 at, bool low)
        {
            var system = Flow(owner, "GardenJet", at, Quaternion.LookRotation(Vector3.up));
            float speed = Mathf.Sqrt(2f * 9.81f * JetHeight);
            if (low) speed = Mathf.Min(speed, Mathf.Sqrt(2f * Gravity * JetHeight));
            var main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.97f, speed * 1.03f);
            main.startLifetime = 2f * speed / Gravity;
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.022f);
            Cone(system, 320f, 2f, 0.004f, 1200);
            Stretch(system);
            return system;
        }

        /// <summary>A stream pouring out sideways and falling for as long as the drop below takes.</summary>
        public static ParticleSystem Spout(Transform owner, Vector3 mouth, Vector3 towards, float drop)
        {
            var system = Flow(owner, "GardenSpout", mouth, Quaternion.LookRotation(towards));
            var main = system.main;
            main.startSpeed = SpoutSpeed;
            main.startLifetime = FallTime(drop);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.024f);
            Cone(system, 300f, 1.5f, 0.012f, 600);
            Stretch(system);
            return system;
        }

        /// <summary>Water spilling all round a bowl's rim and falling to whatever is under it.</summary>
        public static ParticleSystem Curtain(Transform owner, Vector3 centre, float radius, float drop)
        {
            var system = Flow(owner, "GardenCurtain", centre, Quaternion.Euler(90f, 0f, 0f));
            var main = system.main;
            main.startLifetime = FallTime(drop);
            main.startSpeed = 0.08f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.018f);
            main.maxParticles = 800;
            var emission = system.emission;
            emission.rateOverTime = radius * 1600f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.radiusThickness = 0f;
            Stretch(system);
            return system;
        }

        /// <summary>A drop ends where it meets something solid.</summary>
        public static void Collide(ParticleSystem system)
        {
            var collision = system.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.lifetimeLoss = 1f;
        }
    }
}
