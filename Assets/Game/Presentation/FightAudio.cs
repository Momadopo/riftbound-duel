using System.Collections.Generic;
using UnityEngine;

namespace Riftbound
{
    /// <summary>
    /// Recorded fight audio (Kenney "Voiceover Pack: Fighter" and "Impact Sounds", CC0) loaded from
    /// Resources/Audio. Plays the announcer for 3-2-1-FIGHT and the result, real punch impacts layered with a
    /// signature material per hero, skill impacts, footsteps and landings. Every hit picks a random take and a
    /// slight random pitch so repeated blows never sound copy-pasted.
    /// </summary>
    internal sealed class FightAudio
    {
        private readonly Dictionary<string, AudioClip[]> banks = new Dictionary<string, AudioClip[]>();
        private readonly Dictionary<string, AudioClip> voice = new Dictionary<string, AudioClip>();
        private readonly AudioSource announcer;
        private readonly FighterVoice[] fighters = new FighterVoice[4];
        private readonly System.Random random = new System.Random();
        private int lastCount = -1;
        private DuelPhase lastPhase = DuelPhase.Lobby;

        public FightAudio(Transform root)
        {
            announcer = root.gameObject.AddComponent<AudioSource>();
            announcer.playOnAwake = false;
            announcer.spatialBlend = 0f;
            foreach (var line in new[] { "1", "2", "3", "fight", "winner", "flawless_victory", "its_a_tie" })
                voice[line] = Resources.Load<AudioClip>("Audio/Voice/" + line);
            for (int seat = 0; seat < fighters.Length; seat++)
                fighters[seat] = new FighterVoice(this, root, seat);
        }

        /// <summary>Call once per rendered frame with the newest snapshot and each fighter's on-screen position.</summary>
        public void Show(DuelSnapshot snapshot, FighterView[] views)
        {
            Announce(snapshot);
            for(int i=0;i<snapshot.Count;i++) fighters[i].Listen(snapshot,i,views[i].Position);
        }

        /// <summary>A confirmed hit by <paramref name="attackerSeat"/> landing on a fighter at <paramref name="at"/>.</summary>
        public void Hit(int attackerSeat, Hero hero, bool heavy, Vector3 at) =>
            fighters[attackerSeat].Hit(hero, heavy, at);

        public void Dispose()
        {
            foreach (var fighter in fighters) fighter.Dispose();
            if (announcer != null) Object.Destroy(announcer);
        }

        private void Announce(DuelSnapshot snapshot)
        {
            int count = snapshot.Phase == DuelPhase.Countdown ? (snapshot.PhaseTicks + 59) / 60 : 0;
            if (count != lastCount && count >= 1 && count <= 3)
                Say(count.ToString(), 1f);
            if (lastCount > 0 && snapshot.Phase == DuelPhase.Fighting)
            {
                Say("fight", 1f);
                // A boxing-ring bell under the call.
                announcer.PlayOneShot(Take("impactBell_heavy"), 0.35f);
            }
            lastCount = count;

            if (snapshot.Phase == DuelPhase.Results && lastPhase == DuelPhase.Fighting)
            {
                if (snapshot.Outcome == DuelOutcome.Draw)
                    Say("its_a_tie", 1f);
                else
                {
                    var winner = snapshot.Outcome == DuelOutcome.PlayerOne ? snapshot.PlayerOne : snapshot.PlayerTwo;
                    Say(winner.Health >= DuelRules.MaxHealth ? "flawless_victory" : "winner", 1f);
                }
            }
            lastPhase = snapshot.Phase;
        }

        private void Say(string line, float volume)
        {
            if (voice.TryGetValue(line, out var clip) && clip != null)
                announcer.PlayOneShot(clip, volume);
        }

        /// <summary>A random take (000-004) of a recorded sound group, e.g. "impactPunch_heavy".</summary>
        internal AudioClip Take(string group)
        {
            if (!banks.TryGetValue(group, out var takes))
            {
                var found = new List<AudioClip>();
                for (int i = 0; i < 5; i++)
                {
                    var clip = Resources.Load<AudioClip>($"Audio/Impact/{group}_{i:000}");
                    if (clip != null) found.Add(clip);
                }
                takes = found.ToArray();
                banks[group] = takes;
            }
            return takes.Length == 0 ? null : takes[random.Next(takes.Length)];
        }

        internal float Spread(float amount) => 1f + ((float)random.NextDouble() * 2f - 1f) * amount;

        /// <summary>
        /// One fighter's sounds. A few sources rotate so overlapping layers can each have their own pitch; they follow
        /// the fighter and are partly spatialised so the rival reads by direction without getting too quiet.
        /// </summary>
        private sealed class FighterVoice
        {
            private const int Voices = 4;
            private readonly FightAudio bank;
            private readonly GameObject holder;
            private readonly AudioSource[] sources = new AudioSource[Voices];
            private readonly AudioSource echo;
            private readonly Dictionary<Hero, AudioClip> casts = new Dictionary<Hero, AudioClip>();
            private int next;
            private int round = -1;
            private int lastCooldown;
            private AttackCue lastCue;
            private bool lastBolt;
            private float lastVertical;
            private Vector3 lastPosition;
            private float stride;

            public FighterVoice(FightAudio bank, Transform root, int seat)
            {
                this.bank = bank;
                holder = new GameObject($"Fighter audio {seat + 1}");
                holder.transform.SetParent(root, false);
                for (int i = 0; i < Voices; i++)
                {
                    var source = holder.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.spatialBlend = 0.55f;
                    source.rolloffMode = AudioRolloffMode.Linear;
                    source.minDistance = 6f;
                    source.maxDistance = 60f;
                    source.dopplerLevel = 0f;
                    sources[i] = source;
                }
                echo = holder.AddComponent<AudioSource>();
                echo.playOnAwake = false;
                echo.spatialBlend = 0.55f;
                echo.rolloffMode = AudioRolloffMode.Linear;
                echo.minDistance = 6f;
                echo.maxDistance = 60f;
                echo.dopplerLevel = 0f;
            }

            public void Listen(DuelSnapshot snapshot, int seat, Vector3 position)
            {
                var state = snapshot.FighterAt(seat);
                holder.transform.position = position + Vector3.up;
                bool skill = state.Cue != AttackCue.None && state.Cue != AttackCue.Strike;
                bool fighting = snapshot.Phase == DuelPhase.Fighting;
                if (!fighting || snapshot.Round != round)
                {
                    // New round or not fighting: adopt the state silently so resets never sound like events.
                    round = snapshot.Round;
                    lastCooldown = state.SkillTicks;
                    lastCue = skill ? state.Cue : AttackCue.None;
                    lastBolt = state.HasBolt;
                    lastVertical = state.VerticalSpeed;
                    lastPosition = position;
                    stride = 0f;
                    return;
                }

                // Skill wind-up (cooldown restarted) and skill impact (cue ended, or Malik's bolt hit or fizzled).
                if (state.SkillTicks > lastCooldown)
                    Play(Cast(state.Hero), 0.45f, 1f);
                bool wasSkill = lastCue != AttackCue.None;
                if ((wasSkill && (!skill || state.Cue != lastCue)) || (lastBolt && !state.HasBolt))
                    SkillImpact(state.Hero);
                lastCooldown = state.SkillTicks;
                lastCue = skill ? state.Cue : AttackCue.None;
                lastBolt = state.HasBolt;

                Footsteps(state, position);
            }

            /// <summary>Footsteps every stride on the ground (longer strides when sprinting) and a thud on landing.</summary>
            private void Footsteps(FighterSnapshot state, Vector3 position)
            {
                bool grounded = state.VerticalSpeed == 0f;
                Vector3 moved = position - lastPosition;
                lastPosition = position;
                moved.y = 0f;
                if (lastVertical < -2.5f && grounded)
                {
                    float force = Mathf.InverseLerp(2.5f, 8f, -lastVertical);
                    Play(bank.Take("footstep_concrete"), 0.5f + 0.4f * force, 0.85f);
                    Play(bank.Take("impactSoft_medium"), 0.25f + 0.45f * force, 0.8f);
                    stride = 0f;
                }
                lastVertical = state.VerticalSpeed;
                if (!grounded || state.Dodging || moved.magnitude > 1f) return;
                stride += moved.magnitude;
                float length = state.Sprinting ? 1.55f : 1.1f;
                if (stride >= length)
                {
                    stride -= length;
                    Play(bank.Take("footstep_concrete"), state.Sprinting ? 0.42f : 0.3f, 1f);
                }
            }

            public void Hit(Hero hero, bool heavy, Vector3 at)
            {
                holder.transform.position = at + Vector3.up;
                // Shared real punch, then the hero's signature layer.
                Play(bank.Take(heavy ? "impactPunch_heavy" : "impactPunch_medium"), heavy ? 1f : 0.85f, Pitch(hero));
                switch (hero)
                {
                    case Hero.Gravity:
                        Play(bank.Take("impactSoft_heavy"), heavy ? 0.9f : 0.6f, 0.75f);          // heavy body thud
                        break;
                    case Hero.Malik:
                        Play(bank.Take(heavy ? "impactMetal_medium" : "impactMetal_light"), 0.35f, 1.35f); // crackling knuckles
                        break;
                    case Hero.Noura:
                        Play(bank.Take(heavy ? "impactGlass_medium" : "impactGlass_light"), 0.5f, 1f);     // crystal gauntlet
                        break;
                    case Hero.Layla:
                        Play(bank.Take("impactGeneric_light"), 0.45f, 1.2f);                          // quick, sharp slap
                        break;
                    case Hero.EchoWraith:
                        Play(bank.Take("impactSoft_medium"), 0.5f, 0.9f);
                        PlayDelayed(bank.Take(heavy ? "impactPunch_heavy" : "impactPunch_medium"), 0.3f, 0.8f, 0.11f); // ghost echo
                        break;
                    default:
                        Play(bank.Take(heavy ? "impactMetal_heavy" : "impactPlate_medium"), 0.45f, 1f);   // armoured shell
                        break;
                }
            }

            private static float Pitch(Hero hero) => hero switch
            {
                Hero.Gravity => 0.82f,
                Hero.Layla => 1.12f,
                Hero.Noura => 1.04f,
                Hero.EchoWraith => 0.94f,
                _ => 1f
            };

            private void SkillImpact(Hero hero)
            {
                switch (hero)
                {
                    case Hero.Gravity:
                        Play(bank.Take("impactSoft_heavy"), 1f, 0.55f);
                        Play(bank.Take("impactPunch_heavy"), 0.8f, 0.65f);
                        break;
                    case Hero.Malik:
                        Play(bank.Take("impactMetal_heavy"), 0.7f, 1.3f);
                        Play(bank.Take("impactGlass_light"), 0.5f, 1.4f);
                        break;
                    case Hero.Noura:
                        Play(bank.Take("impactGlass_heavy"), 1f, 1f);
                        Play(bank.Take("impactSoft_heavy"), 0.5f, 0.8f);
                        break;
                    case Hero.Layla:
                        Play(bank.Take("impactPunch_heavy"), 0.9f, 1.1f);
                        Play(bank.Take("impactGeneric_light"), 0.5f, 0.9f);
                        break;
                    case Hero.EchoWraith:
                        Play(bank.Take("impactSoft_heavy"), 0.9f, 0.8f);
                        PlayDelayed(bank.Take("impactSoft_heavy"), 0.45f, 0.75f, 0.14f);
                        break;
                    default:
                        Play(bank.Take("impactBell_heavy"), 0.6f, 1.1f);
                        Play(bank.Take("impactMetal_heavy"), 0.7f, 1f);
                        break;
                }
            }

            private AudioClip Cast(Hero hero)
            {
                if (!casts.TryGetValue(hero, out var clip))
                {
                    clip = DuelSounds.Cast(hero);
                    casts[hero] = clip;
                }
                return clip;
            }

            private void Play(AudioClip clip, float volume, float pitch)
            {
                if (clip == null) return;
                var source = sources[next];
                next = (next + 1) % Voices;
                source.pitch = pitch * bank.Spread(0.05f);
                source.PlayOneShot(clip, volume);
            }

            private void PlayDelayed(AudioClip clip, float volume, float pitch, float delay)
            {
                if (clip == null) return;
                echo.Stop();
                echo.clip = clip;
                echo.volume = volume;
                echo.pitch = pitch * bank.Spread(0.05f);
                echo.PlayDelayed(delay);
            }

            public void Dispose()
            {
                foreach (var clip in casts.Values) Object.Destroy(clip);
                casts.Clear();
                if (holder != null) Object.Destroy(holder);
            }
        }
    }
}
