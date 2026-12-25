using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WorldPoint = System.Numerics.Vector2;

namespace Riftbound
{
    internal sealed class DuelArena
    {
        // Only static arena geometry participates in the owner camera sphere cast.
        public const int GeometryLayer = 8;
        public static readonly Color PlayerOne = new Color32(101, 231, 218, 255);
        public static readonly Color PlayerTwo = new Color32(255, 193, 110, 255);
        public static readonly Color Gravity = new Color32(191, 147, 255, 255);
        public static readonly Color Malik = new Color32(115, 172, 255, 255);
        public static readonly Color Noura = new Color32(102, 232, 152, 255);
        public static readonly Color Layla = new Color32(178, 108, 255, 255);
        public static readonly Color EchoWraith = new Color32(135, 240, 232, 255);
        public static readonly Color MirrorMimic = new Color32(226, 224, 245, 255);

        public static Color HeroAccent(Hero hero) => hero switch
        {
            Hero.Gravity => Gravity,
            Hero.Malik => Malik,
            Hero.Noura => Noura,
            Hero.Layla => Layla,
            Hero.EchoWraith => EchoWraith,
            _ => MirrorMimic
        };
        private readonly Courtyard courtyard;
        private readonly Dictionary<(Color, bool), Material> materials = new Dictionary<(Color, bool), Material>();
        private readonly Transform root;
        private readonly Material lit;
        private readonly Material unlit;
        private readonly SkyDome sky;
        private readonly ArenaDressing dressing;
        private readonly ArenaAmbience ambience;
        private readonly FighterView[] fighters;
        private readonly FightAudio sound;

        public DuelArena(Transform root)
        {
            this.root = root;
            lit = Resources.Load<Material>("DuelLit");
            unlit = Resources.Load<Material>("DuelUnlit");
            sky = new SkyDome();
            ambience = root.gameObject.AddComponent<ArenaAmbience>();
            courtyard = new Courtyard(this, root, ambience);
            dressing = new ArenaDressing(this, root, ambience);
            CreateLight();
            fighters = new[] { new FighterView(this, root, 0), new FighterView(this, root, 1), new FighterView(this,root,2), new FighterView(this,root,3) };
            sound = new FightAudio(root);
        }

        public Vector3 LocalPosition(int seat) => fighters[seat].Position;

        /// <summary>Use a predicted pose for <paramref name="seat"/> on the next Show.</summary>
        public void Predict(int seat, Vector2 position, float height, Vector2 facing) =>
            fighters[seat].Predict(position, height, facing);

        /// <summary>Incremented whenever a hit becomes visible; read with HitSeat/HitWeight for rumble and shake.</summary>
        public int HitSerial { get; private set; }
        public int HitSeat { get; private set; }
        public float HitWeight { get; private set; }
        private float hitStopUntil;

        public void Show(DuelSnapshot snapshot)
        {
            // Hitstop: the render clock almost freezes for a few frames on impact, then catches up.
            float scale = Time.unscaledTime < hitStopUntil ? 0.06f : 1f;
            bool visible = snapshot.Phase != DuelPhase.Lobby;
            for (int seat = 0; seat < fighters.Length; seat++)
            {
                var fighter = fighters[seat];
                fighter.SetVisible(visible && seat<snapshot.Count);
                if(seat>=snapshot.Count) continue;
                int rival=snapshot.Rival(seat);
                var attacker = snapshot.FighterAt(rival);
                float weight = Mathf.Clamp01((StrikeBook.Reaction(attacker.Profile).Stun - 12f) / 16f);
                if (visible && fighter.Present(snapshot.FighterAt(seat), snapshot.Round, snapshot.Tick,
                        fighters[rival].Position, (scale, weight), snapshot.Outcome))
                {
                    sound.Hit(rival, attacker.Hero, weight > 0.5f, fighter.Position);
                    hitStopUntil = Time.unscaledTime + 0.045f + 0.06f * weight;
                    HitSerial++;
                    HitSeat = seat;
                    HitWeight = weight;
                }
            }
            sound.Show(snapshot, fighters);
        }

        public void Dispose()
        {
            foreach (var fighter in fighters)
                fighter.Dispose();
            sky.Dispose();
            dressing.Dispose();
            if (ambience != null) Object.Destroy(ambience);
            foreach (var material in materials.Values)
                UnityEngine.Object.Destroy(material);
            sound.Dispose();
            courtyard.Dispose();
        }

        public static Vector3 ToWorld(WorldPoint point, float height = 0) => new Vector3(point.X, height, point.Y);

        internal GameObject Shape(Transform parent, string name, PrimitiveType primitive, (Vector3 Position, Vector3 Size) pose)
        {
            var shape = GameObject.CreatePrimitive(primitive);
            shape.name = name;
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = pose.Position;
            shape.transform.localScale = pose.Size;
            shape.GetComponent<Collider>().enabled = false;
            return shape;
        }

        internal Material Palette(Color color, bool flat)
        {
            if (materials.TryGetValue((color, flat), out var existing))
                return existing;

            var basis = flat ? unlit : lit;
            var shader = Shader.Find(flat ? "Unlit/Color" : "Standard");
            var material = basis != null ? new Material(basis) : new Material(shader);
            material.color = color;
            material.enableInstancing = true;
            materials.Add((color, flat), material);
            return material;
        }

        /// <summary>
        /// Golden-hour key from the south-west sunset, a cool sky fill from the opposite side, and a trilight
        /// ambient (cool sky, lavender horizon, warm stone bounce). Linear fog adds aerial perspective beyond the
        /// court only; the far scenery does its own sky-matched haze in its shaders.
        /// </summary>
        private void CreateLight()
        {
            var lamp = new GameObject("Golden hour sun", typeof(Light));
            lamp.transform.SetParent(root);
            lamp.transform.rotation = Quaternion.LookRotation(-SkyDome.TowardKeyLight);
            var sunlight = lamp.GetComponent<Light>();
            sunlight.type = LightType.Directional;
            sunlight.intensity = 2.05f;
            sunlight.color = new Color32(255, 216, 172, 255);
            sunlight.shadows = LightShadows.Soft;
            sunlight.shadowStrength = 0.88f;
            RenderSettings.sun = sunlight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color32(170, 160, 178, 255);
            RenderSettings.fogStartDistance = 34f;
            RenderSettings.fogEndDistance = 260f;

            var rim = new GameObject("Sky fill", typeof(Light));
            rim.transform.SetParent(root);
            rim.transform.rotation = Quaternion.Euler(28, 215, 0);          // from the north-east, opposite the sun
            var fill = rim.GetComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.42f;
            fill.color = new Color32(150, 182, 255, 255);
            fill.shadows = LightShadows.None;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color32(124, 146, 196, 255);
            RenderSettings.ambientEquatorColor = new Color32(146, 134, 146, 255);
            RenderSettings.ambientGroundColor = new Color32(98, 80, 70, 255);
            RenderSettings.ambientIntensity = 1f;
        }
    }
}
