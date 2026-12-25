using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Riftbound
{
    /// <summary>
    /// With assist, orbit toward the selected rival while movement stays relative to the view.
    /// Manual look remains available. The camera eases over
    /// the shoulder at melee range, avoids clipping into either fighter or the court geometry, and uses a lower,
    /// more cinematic default pitch. Owns the HDR/post-processing setup and a camera-relative rim ("kicker")
    /// light that separates fighters from the background. In the lobby it flies a slow establishing orbit.
    /// </summary>
    internal sealed class DuelCamera
    {
        private readonly Camera camera;
        public Camera View => camera;
        private readonly UniversalAdditionalCameraData cameraData;
        private readonly Light kicker;
        private readonly DuelPostFX post;
        private const float FocusHeight = 1.62f;
        private const float BaseArm = 4.85f;
        private const float BaseFov = 54f;
        private const float CastRadius = 0.24f;
        private const float OpponentRadius = 0.62f;
        private Vector3 focus;
        private Vector3 lean;
        private float yaw;
        private float pitch;
        private float arm;
        private float close;
        private float fov = BaseFov;
        private float trauma;
        private float shakeTime;
        private bool previewing;
        private float orbit;
        private int appliedQuality = -1;
        // Body motion (GTA-style weight): footstep bob, sprint field-of-view kick and a landing dip.
        private Vector3 lastLocal;
        private Vector3 bodyVelocity;
        private float bobPhase;
        private float bobAmount;
        private float sprintAmount;
        private float fallPeak;
        private float dip;
        private float dipVelocity;

        /// <summary>Adds impact shake; the visible amount is trauma² so small hits stay subtle.</summary>
        public void AddTrauma(float amount)
        {
            trauma = Mathf.Clamp01(trauma + amount);
            post.Kick(amount * 0.9f);
        }

        public DuelCamera(Transform parent)
        {
            var cameraObject = new GameObject("Owner camera", typeof(Camera), typeof(AudioListener));
            cameraObject.transform.SetParent(parent);
            cameraObject.tag = "MainCamera";
            camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.backgroundColor = new Color32(23, 31, 46, 255);
            camera.fieldOfView = BaseFov;
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 900f;
            camera.allowHDR = true;
            camera.allowMSAA = true;
            cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderShadows = true;
            cameraData.renderPostProcessing = true;
            cameraData.dithering = true;
            cameraData.stopNaN = false;
            cameraData.requiresDepthTexture = false;
            cameraData.requiresColorTexture = true;

            // Kicker: a cool directional light aimed back at the lens, so fighters get a bright silhouette edge.
            var rim = new GameObject("Fighter kicker light", typeof(Light));
            rim.transform.SetParent(parent);
            kicker = rim.GetComponent<Light>();
            kicker.type = LightType.Directional;
            kicker.color = new Color32(176, 214, 255, 255);
            kicker.intensity = 0.85f;
            kicker.shadows = LightShadows.None;

            post = new DuelPostFX(cameraObject.transform);
            ApplyQuality();
            Preview();
        }

        /// <summary>Slow establishing orbit of the summit, framed on the Gate of the Rift. Call every lobby frame.</summary>
        public void Preview()
        {
            float dt = Time.unscaledDeltaTime;
            if (!previewing)
            {
                previewing = true;
                orbit = 232f;
                trauma = 0f;
            }
            else
                orbit += dt * 2.2f;

            float a = orbit * Mathf.Deg2Rad;
            var center = new Vector3(6f, 2.4f, 0f);
            var position = new Vector3(Mathf.Sin(a) * 33f, 8.5f + 2.5f * Mathf.Sin(a * 0.5f), Mathf.Cos(a) * 28f);
            var target = Vector3.Lerp(center, ArenaDressing.GateCenter * 0.35f + Vector3.up * 3f, 0.4f);
            fov = Mathf.Lerp(fov, 50f, 1f - Mathf.Exp(-3f * dt));
            camera.fieldOfView = fov;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            AimKicker(camera.transform.eulerAngles.y);
            ApplyQuality();
            DuelSettings.Govern();
            post.Tick(dt);
        }

        public void Reset(Vector3 localPosition, int seat)
        {
            previewing = false;
            focus = localPosition + Vector3.up * FocusHeight;
            lean = Vector3.zero;
            yaw = (seat & 1) == 0 ? 90f : -90f;
            pitch = 12f;
            arm = BaseArm;
            close = 0;
            trauma = 0;
            fov = BaseFov;
            lastLocal = localPosition;
            bodyVelocity = Vector3.zero;
            bobAmount = sprintAmount = fallPeak = dip = dipVelocity = 0f;
            Follow(localPosition, 27f);
        }

        internal static float FollowYaw(float from,float bearing,float rate,float dt) =>
            Mathf.LerpAngle(from,bearing,1-Mathf.Exp(-rate*dt));

        public void ApplyLook(Vector2 delta)
        {
            yaw = Mathf.Repeat(yaw + delta.x, 360f);
            pitch = Mathf.Clamp(pitch - delta.y, -14f, 62f);
        }

        public (System.Numerics.Vector2 Move, System.Numerics.Vector2 Aim) Axes(Vector2 stick)
        {
            var frame = Quaternion.Euler(0, yaw, 0);
            Vector3 move = frame * new Vector3(stick.x, 0, stick.y);
            Vector3 aim = frame * Vector3.forward;
            return (new System.Numerics.Vector2(move.x, move.z), new System.Numerics.Vector2(aim.x, aim.z));
        }

        /// <summary>
        /// Per-frame follow. <paramref name="opponent"/> (the rival's local position) enables duel framing and
        /// fighter-clipping avoidance; without it the camera behaves as a plain over-the-shoulder follow.
        /// </summary>
        public void Follow(Vector3 localPosition, float gap, Vector3? opponent = null)
        {
            previewing = false;
            float dt = Time.unscaledDeltaTime;
            focus = Vector3.Lerp(focus, localPosition + Vector3.up * FocusHeight, 1f - Mathf.Exp(-16f * dt));
            Body(localPosition, dt);
            // Ease off the centre line at melee range. Movement and aim stay relative to the player's yaw.
            float proximity = Mathf.InverseLerp(5f, 1.3f, gap);
            close = Mathf.Lerp(close, proximity, 1 - Mathf.Exp(-7 * dt));

            bool tracking=opponent.HasValue && DuelInput.AssistEnabled;
            if(tracking)
            {
                var delta=opponent.Value-localPosition;
                float distance=new Vector2(delta.x,delta.z).magnitude;
                if(distance>0.05f)
                {
                    float bearing=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
                    float turn=Mathf.Lerp(21f,10f,Mathf.InverseLerp(1f,16f,distance));
                    yaw=FollowYaw(yaw,bearing,turn,dt);
                    float elevation=Mathf.Atan2(delta.y,Mathf.Max(4,distance))*Mathf.Rad2Deg;
                    pitch=Mathf.Lerp(pitch,12f-elevation*0.55f,1-Mathf.Exp(-5*dt));
                }
            }
            var heading = Quaternion.Euler(0, yaw, 0);
            Vector3 targetLean = Vector3.zero;
            float framing = 0f;
            if (opponent.HasValue)
            {
                Vector3 toRival = opponent.Value - localPosition;
                Vector3 flat = new Vector3(toRival.x, 0, toRival.z);
                float distance = flat.magnitude;
                if (distance > 0.01f)
                {
                    float ahead = Vector3.Dot(flat / distance, heading * Vector3.forward);
                    // Strongest when the rival is in front and at mid range; fades out behind or far away.
                    framing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.7f, ahead))
                              * (DuelInput.AssistEnabled ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 7f, distance)));
                    targetLean = Vector3.ClampMagnitude(flat * 0.3f, 2.4f) * framing
                                 + Vector3.up * Mathf.Clamp(toRival.y * 0.35f, -0.6f, 1.2f) * framing;
                }
            }
            lean = Vector3.Lerp(lean, targetLean, 1f - Mathf.Exp(-4f * dt));

            var view = Quaternion.Euler(Mathf.Min(pitch + 17f * close, 66f), yaw, 0);
            Vector3 backwards = Quaternion.AngleAxis(-40f * close, Vector3.up) * (view * Vector3.back);
            float desired = BaseArm + Mathf.SmoothStep(0,4.5f,Mathf.InverseLerp(5,32,gap));
            float reach = desired;
            if (Physics.SphereCast(focus, CastRadius, backwards, out RaycastHit hit, desired,
                    1 << DuelArena.GeometryLayer, QueryTriggerInteraction.Ignore))
                reach = Mathf.Max(0.34f, hit.distance - 0.1f);
            if (opponent.HasValue)
                reach = Mathf.Min(reach, ClearOfFighter(focus, backwards, reach, opponent.Value));
            reach = Mathf.Min(reach, InsideCourt(focus, backwards, reach));
            // Snap in to avoid clipping, ease back out so the view never pumps.
            arm = reach < arm ? reach : Mathf.MoveTowards(arm, reach, 6.5f * dt);

            Vector3 position = focus + backwards * arm;
            Vector3 target = focus + (view * Vector3.forward) * (1.15f * close) + lean * (1f - 0.6f * close);
            var look = Quaternion.LookRotation(target - position);

            // Footstep bob: a double-frequency vertical bounce with a single-frequency side sway, like a
            // camera operator running behind the fighter. The landing dip drops the lens and tips it down.
            Vector3 right = heading * Vector3.right;
            float bobLift = Mathf.Sin(bobPhase * 2f) * (0.022f + 0.03f * sprintAmount) * bobAmount;
            float bobSway = Mathf.Sin(bobPhase) * (0.026f + 0.024f * sprintAmount) * bobAmount;
            position += Vector3.up * (bobLift + dip) + right * bobSway;
            look *= Quaternion.Euler(-dip * 16f + bobLift * 6f, 0f, -Mathf.Sin(bobPhase) * 0.45f * sprintAmount * bobAmount);

            float fovTarget = BaseFov + 6f * close + 2f * framing + 7f * sprintAmount;
            if (trauma > 0f)
            {
                shakeTime += dt * 24f;
                float shake = trauma * trauma;
                look *= Quaternion.Euler(
                    (Mathf.PerlinNoise(shakeTime, 1.7f) - 0.5f) * 5f * shake,
                    (Mathf.PerlinNoise(4.1f, shakeTime) - 0.5f) * 5f * shake,
                    (Mathf.PerlinNoise(shakeTime, 8.3f) - 0.5f) * 3f * shake);
                fovTarget -= 2.5f * shake;                                  // slight punch-in on heavy hits
                trauma = Mathf.Max(0f, trauma - dt * 1.8f);
            }
            fov = Mathf.Lerp(fov, fovTarget, 1f - Mathf.Exp(-5f * dt));
            camera.fieldOfView = fov;
            camera.transform.SetPositionAndRotation(position, look);
            AimKicker(yaw);
            ApplyQuality();
            DuelSettings.Govern();
            post.Tick(dt);
        }

        /// <summary>
        /// Reads the followed fighter's motion from its on-screen position: ground speed drives the footstep bob
        /// and the sprint FOV kick; the fastest fall since leaving the ground sets the size of the landing dip.
        /// </summary>
        private void Body(Vector3 localPosition, float dt)
        {
            Vector3 step = dt > 1e-5f ? (localPosition - lastLocal) / dt : Vector3.zero;
            if ((localPosition - lastLocal).sqrMagnitude > 9f) step = Vector3.zero;      // teleport / respawn
            lastLocal = localPosition;
            bodyVelocity = Vector3.Lerp(bodyVelocity, step, 1f - Mathf.Exp(-12f * dt));
            float ground = new Vector2(bodyVelocity.x, bodyVelocity.z).magnitude;
            bool airborne = Mathf.Abs(bodyVelocity.y) > 0.6f;

            float moving = airborne ? 0f : Mathf.InverseLerp(0.4f, 3f, ground);
            bobAmount = Mathf.Lerp(bobAmount, moving, 1f - Mathf.Exp(-8f * dt));
            // Cadence rises with speed: about 2.6 strides a second jogging, 3.2 sprinting.
            bobPhase = Mathf.Repeat(bobPhase + dt * Mathf.PI * (1.6f + 0.22f * ground), Mathf.PI * 2f);
            float sprinting = Mathf.InverseLerp(DuelRules.MoveSpeed + 0.3f, DuelRules.SprintSpeed - 0.4f, ground);
            sprintAmount = Mathf.Lerp(sprintAmount, sprinting, 1f - Mathf.Exp(-4f * dt));

            if (step.y < fallPeak) fallPeak = step.y;
            if (fallPeak < -2.2f && step.y > -0.3f)
            {
                // Touchdown: kick the spring down in proportion to the impact speed.
                dipVelocity -= Mathf.Clamp(-fallPeak - 2f, 0f, 6f) * 0.32f;
                fallPeak = 0f;
            }
            else if (step.y >= 0f)
                fallPeak = Mathf.Min(0f, fallPeak * 0.9f);
            // Damped spring back to rest.
            dipVelocity += (-140f * dip - 15f * dipVelocity) * dt;
            dip = Mathf.Clamp(dip + dipVelocity * dt, -0.3f, 0.1f);
        }

        /// <summary>
        /// Keeps the lens inside the perimeter wall. The wall's piers, beacons and caps rise above its low
        /// collider, so the sphere cast alone let the camera sink into bright stone at the spawn pads.
        /// </summary>
        private static float InsideCourt(Vector3 origin, Vector3 direction, float length)
        {
            const float margin = 0.45f;
            float limitX = ArenaLayout.Width * 0.5f - margin;
            float limitZ = ArenaLayout.Depth * 0.5f - margin;
            float best = length;
            if (Mathf.Abs(direction.x) > 1e-4f)
            {
                float t = (Mathf.Sign(direction.x) * limitX - origin.x) / direction.x;
                if (t >= 0f) best = Mathf.Min(best, t);
            }
            if (Mathf.Abs(direction.z) > 1e-4f)
            {
                float t = (Mathf.Sign(direction.z) * limitZ - origin.z) / direction.z;
                if (t >= 0f) best = Mathf.Min(best, t);
            }
            return Mathf.Max(0.6f, best);
        }

        /// <summary>Shortens the arm so the lens stops before entering the rival's capsule.</summary>
        private static float ClearOfFighter(Vector3 origin, Vector3 direction, float length, Vector3 rival)
        {
            Vector3 end = origin + direction * length;
            if (end.y < rival.y - 0.2f || end.y > rival.y + 2.2f)
                return length;
            // Horizontal ray / circle intersection.
            Vector2 o = new Vector2(origin.x - rival.x, origin.z - rival.z);
            Vector2 d = new Vector2(direction.x, direction.z);
            float a = Vector2.Dot(d, d);
            if (a < 1e-5f) return length;
            float b = 2f * Vector2.Dot(o, d);
            float c = Vector2.Dot(o, o) - OpponentRadius * OpponentRadius;
            float disc = b * b - 4f * a * c;
            if (disc < 0f) return length;
            float t = (-b - Mathf.Sqrt(disc)) / (2f * a);
            if (c < 0f) return length;                                       // focus already inside: nothing sensible to do
            if (t < 0f || t > length) return length;
            return Mathf.Max(1.1f, t - 0.15f);
        }

        private void AimKicker(float viewYaw)
        {
            // Travels from behind the subject toward the lens, a little to the side and slightly downward.
            kicker.transform.rotation = Quaternion.Euler(7f, viewYaw + 180f + 24f, 0f);
        }

        private void ApplyQuality()
        {
            if (appliedQuality == DuelSettings.Graphics)
                return;
            appliedQuality = DuelSettings.Graphics;
            cameraData.antialiasing = DuelSettings.Graphics == 2
                ? AntialiasingMode.None
                : AntialiasingMode.FastApproximateAntialiasing;
        }
    }
}
