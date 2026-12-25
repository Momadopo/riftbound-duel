using UnityEngine;

namespace Riftbound
{
    /// <summary>
    /// Synthesised skill wind-up sounds (no recorded equivalent exists in the bundled packs). The countdown,
    /// announcer, punches, impacts and footsteps are real recordings: see <see cref="FightAudio"/>.
    /// </summary>
    internal static class DuelSounds
    {
        private const int Rate = 44100;
        private const float Tau = 2f * Mathf.PI;

        /// <summary>Played when the hero starts the skill (wind-up, dash or bolt launch).</summary>
        public static AudioClip Cast(Hero hero) => hero switch
        {
            Hero.Gravity => GravityCharge(),
            Hero.Malik => LightningZap(),
            Hero.Noura => CrystalRise(),
            Hero.Layla => ShadowWhoosh(),
            Hero.EchoWraith => EchoCall(),
            _ => MirrorGuard()
        };

        /// <summary>Gravity Collapse wind-up: a low drone that rises and a swelling rush of air being sucked inward.</summary>
        private static AudioClip GravityCharge()
        {
            float length = 0.75f;
            var (left, right) = Buffers(length);
            var noise = new System.Random(3);
            float lp = 0f, phase = 0f;
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / Rate;
                float k = t / length;
                phase += Tau * (45f + 55f * k * k) / Rate;
                float swell = Mathf.Min(1f, t * 6f) * Mathf.Min(1f, (length - t) * 20f);
                float drone = (Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 2.01f) + 0.25f * Mathf.Sin(phase * 3.03f)) * 0.45f;
                lp += (0.02f + 0.25f * k) * ((float)(noise.NextDouble() * 2 - 1) - lp);
                float rush = lp * (0.3f + 1.2f * k);
                float wobble = Mathf.Sin(Tau * (4f + 10f * k) * t) * 0.15f;
                left[i] = (drone + rush) * swell * (1f + wobble);
                right[i] = (drone + rush) * swell * (1f - wobble);
            }
            return Build("Gravity charge", left, right, 0.2f);
        }

        /// <summary>Lightning Mark launch: a falling electric chirp over a crackle of sparks.</summary>
        private static AudioClip LightningZap()
        {
            float length = 0.42f;
            var (left, right) = Buffers(length);
            var noise = new System.Random(7);
            float phase = 0f, hp = 0f, last = 0f;
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / Rate;
                float freq = 380f + 2600f * Mathf.Exp(-t * 14f);
                phase += Tau * freq / Rate;
                float saw = 2f * (phase / Tau - Mathf.Floor(phase / Tau + 0.5f));
                float env = Mathf.Min(1f, t * 800f) * Mathf.Exp(-t * 8f);
                float white = (float)(noise.NextDouble() * 2 - 1);
                hp = 0.85f * (hp + white - last);
                last = white;
                // Sparks: high-passed noise chopped into random short bursts.
                float chop = Mathf.Sin(Tau * 61f * t) * Mathf.Sin(Tau * 23f * t) > 0.1f ? 1f : 0.15f;
                float sparks = hp * chop * Mathf.Exp(-t * 6f) * 0.6f;
                float s = saw * env * 0.42f + sparks;
                float pan = Mathf.Sin(Tau * 9f * t) * 0.25f;
                left[i] = s * (1f + pan);
                right[i] = s * (1f - pan);
            }
            return Build("Lightning zap", left, right, 0.12f);
        }

        /// <summary>Crystal Forge cast: rising glassy chimes.</summary>
        private static AudioClip CrystalRise()
        {
            float length = 0.6f;
            var (left, right) = Buffers(length);
            float[] notes = { 1318.5f, 1568f, 1975.5f, 2637f };              // E6 G6 B6 E7
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / Rate;
                float l = 0f, r = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float start = n * 0.07f;
                    if (t < start) continue;
                    float u = t - start;
                    float env = Mathf.Min(1f, u * 900f) * Mathf.Exp(-u * 7f);
                    float bell = Mathf.Sin(Tau * notes[n] * u) + 0.35f * Mathf.Sin(Tau * notes[n] * 2.76f * u)
                                 + 0.15f * Mathf.Sin(Tau * notes[n] * 5.4f * u);
                    float pan = (n / (notes.Length - 1f)) * 2f - 1f;
                    l += bell * env * (1f - 0.4f * pan);
                    r += bell * env * (1f + 0.4f * pan);
                }
                left[i] = l * 0.3f;
                right[i] = r * 0.3f;
            }
            return Build("Crystal rise", left, right, 0.3f);
        }

        /// <summary>Shadow Step dash: a fast, dark whoosh sweeping down.</summary>
        private static AudioClip ShadowWhoosh()
        {
            float length = 0.38f;
            var (left, right) = Buffers(length);
            var noise = new System.Random(17);
            float low = 0f, band = 0f;
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / Rate;
                float k = t / length;
                // Two-pole state-variable band-pass sweeping from bright to dark.
                float cutoff = Mathf.Lerp(2400f, 300f, k);
                float f = 2f * Mathf.Sin(Mathf.PI * cutoff / Rate);
                float white = (float)(noise.NextDouble() * 2 - 1);
                low += f * band;
                float high = white - low - 0.6f * band;
                band += f * high;
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.6f));
                float s = band * env * 1.6f;
                float pan = Mathf.Lerp(-0.6f, 0.6f, k);
                left[i] = s * (1f - pan);
                right[i] = s * (1f + pan);
            }
            return Build("Shadow whoosh", left, right, 0.1f);
        }

        /// <summary>Delayed Echo wind-up: a ghostly ping that repeats and fades, with a hollow wavering tone.</summary>
        private static AudioClip EchoCall()
        {
            float length = 1.1f;
            var (left, right) = Buffers(length);
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / Rate;
                float l = 0f, r = 0f;
                for (int e = 0; e < 5; e++)
                {
                    float at = e * 0.2f;
                    if (t < at) continue;
                    float u = t - at;
                    float gain = Mathf.Pow(0.62f, e);
                    float ping = (Mathf.Sin(Tau * 660f * u) + 0.4f * Mathf.Sin(Tau * 990f * u)) * Mathf.Min(1f, u * 600f) * Mathf.Exp(-u * 9f) * gain;
                    if (e % 2 == 0) { l += ping; r += ping * 0.5f; }
                    else { r += ping; l += ping * 0.5f; }
                }
                float hollow = Mathf.Sin(Tau * (220f + 6f * Mathf.Sin(Tau * 5f * t)) * t) * 0.12f * Mathf.Min(1f, t * 3f) * Mathf.Min(1f, (length - t) * 8f);
                left[i] = (l + hollow) * 0.5f;
                right[i] = (r + hollow) * 0.5f;
            }
            return Build("Echo call", left, right, 0.35f);
        }

        /// <summary>Mirror Counter stance: a glassy shimmering chord that hangs while the guard is up.</summary>
        private static AudioClip MirrorGuard()
        {
            float length = 0.6f;
            var (left, right) = Buffers(length);
            float[] chord = { 880f, 1108.7f, 1318.5f };                      // A5 C#6 E6
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Min(1f, t * 60f) * Mathf.Min(1f, (length - t) * 6f);
                float vib = 1f + 0.004f * Mathf.Sin(Tau * 7f * t);
                float l = 0f, r = 0f;
                for (int n = 0; n < chord.Length; n++)
                {
                    l += Mathf.Sin(Tau * chord[n] * vib * t);
                    r += Mathf.Sin(Tau * chord[n] * 1.003f * vib * t);
                }
                left[i] = l * env * 0.22f;
                right[i] = r * env * 0.22f;
            }
            return Build("Mirror guard", left, right, 0.3f);
        }

        private static (float[] left, float[] right) Buffers(float seconds)
        {
            int n = (int)(Rate * seconds);
            return (new float[n], new float[n]);
        }

        /// <summary>Adds a short stereo room (comb + all-pass), normalises and interleaves into a clip.</summary>
        private static AudioClip Build(string name, float[] left, float[] right, float wet, float level = 0.89f)
        {
            Room(left, wet, 1557, 1617, 1491, 1422, 225);
            Room(right, wet, 1277, 1356, 1188, 1116, 341);
            float peak = 0.0001f;
            for (int i = 0; i < left.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(left[i]), Mathf.Abs(right[i]));
            float gain = level / peak;
            var interleaved = new float[left.Length * 2];
            int fade = Rate / 50;
            for (int i = 0; i < left.Length; i++)
            {
                float edge = Mathf.Min(1f, (left.Length - i) / (float)fade);
                interleaved[2 * i] = left[i] * gain * edge;
                interleaved[2 * i + 1] = right[i] * gain * edge;
            }
            var clip = AudioClip.Create(name, left.Length, 2, Rate, false);
            clip.SetData(interleaved, 0);
            return clip;
        }

        private static void Room(float[] signal, float wet, int c1, int c2, int c3, int c4, int allpass)
        {
            var dry = (float[])signal.Clone();
            var combs = new[] { c1, c2, c3, c4 };
            var output = new float[signal.Length];
            foreach (int delay in combs)
            {
                var buffer = new float[delay];
                int index = 0;
                float store = 0f;
                for (int i = 0; i < signal.Length; i++)
                {
                    float y = buffer[index];
                    store = y * 0.75f + store * 0.25f;               // damping
                    buffer[index] = dry[i] + store * 0.78f;
                    index = (index + 1) % delay;
                    output[i] += y * 0.25f;
                }
            }
            var ap = new float[allpass];
            int k = 0;
            for (int i = 0; i < signal.Length; i++)
            {
                float buffered = ap[k];
                float input = output[i];
                float y = -input + buffered;
                ap[k] = input + buffered * 0.5f;
                k = (k + 1) % allpass;
                signal[i] = dry[i] + y * wet;
            }
        }
    }
}
