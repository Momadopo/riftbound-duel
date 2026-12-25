using System.Collections.Generic;
using UnityEngine;

namespace Riftbound
{
    /// <summary>
    /// Cosmetic life for the arena: islands and gate fragments drift, flames and the rift light flicker, glowing
    /// materials breathe. Uses render time only; nothing here feeds back into the simulation.
    /// </summary>
    internal sealed class ArenaAmbience : MonoBehaviour
    {
        private struct Drifter { public Transform Target; public Vector3 Home; public Quaternion Rest; public float Amplitude, Period, Phase, Yaw; }
        private struct Flame { public Light Light; public float Base, Depth, Seed; }
        private struct Breath { public Material Material; public int Property; public bool IsColor, IsVector; public Color Base; public float Value, Depth, Speed; }

        private readonly List<Drifter> drifters = new List<Drifter>();
        private readonly List<Flame> flames = new List<Flame>();
        private readonly List<Breath> breaths = new List<Breath>();

        public void Drift(Transform target, float amplitude, float period, float phase, float yawDegrees)
        {
            drifters.Add(new Drifter
            {
                Target = target, Home = target.localPosition, Rest = target.localRotation,
                Amplitude = amplitude, Period = Mathf.Max(0.5f, period), Phase = phase, Yaw = yawDegrees
            });
        }

        public void Flicker(Light light, float depth, float seed)
        {
            flames.Add(new Flame { Light = light, Base = light.intensity, Depth = depth, Seed = seed });
        }

        public void Pulse(Material material, string property, float value, float depth, float speed)
        {
            breaths.Add(new Breath { Material = material, Property = Shader.PropertyToID(property), Value = value, Depth = depth, Speed = speed });
        }

        /// <param name="asVector">Write with SetVector (linear shader vectors) instead of SetColor.</param>
        public void Pulse(Material material, string property, Color value, float depth, float speed, bool asVector = false)
        {
            breaths.Add(new Breath { Material = material, Property = Shader.PropertyToID(property), IsColor = !asVector, IsVector = asVector, Base = value, Depth = depth, Speed = speed });
        }

        private void Update()
        {
            float t = Time.time;
            foreach (var d in drifters)
            {
                if (d.Target == null) continue;
                float w = t * 2f * Mathf.PI / d.Period + d.Phase;
                d.Target.localPosition = d.Home + new Vector3(Mathf.Sin(w * 0.5f) * d.Amplitude * 0.35f, Mathf.Sin(w) * d.Amplitude, Mathf.Cos(w * 0.7f) * d.Amplitude * 0.25f);
                d.Target.localRotation = d.Rest * Quaternion.Euler(Mathf.Sin(w * 0.8f) * d.Yaw * 0.25f, Mathf.Sin(w * 0.3f) * d.Yaw, Mathf.Cos(w * 0.6f) * d.Yaw * 0.25f);
            }
            foreach (var f in flames)
            {
                if (f.Light == null) continue;
                float n = Mathf.PerlinNoise(t * 3.1f, f.Seed) * 0.7f + Mathf.PerlinNoise(t * 9.7f, f.Seed + 4.2f) * 0.3f;
                f.Light.intensity = f.Base * (1f - f.Depth + 2f * f.Depth * n);
            }
            foreach (var b in breaths)
            {
                if (b.Material == null) continue;
                float wave = 1f + b.Depth * Mathf.Sin(t * b.Speed * 2f * Mathf.PI);
                if (b.IsColor)
                    b.Material.SetColor(b.Property, new Color(b.Base.r * wave, b.Base.g * wave, b.Base.b * wave, b.Base.a));
                else if (b.IsVector)
                    b.Material.SetVector(b.Property, new Vector4(b.Base.r * wave, b.Base.g * wave, b.Base.b * wave, b.Base.a));
                else
                    b.Material.SetFloat(b.Property, b.Value * wave);
            }
        }
    }
}
