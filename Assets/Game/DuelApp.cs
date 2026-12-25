using UnityEngine;
using WorldPoint = System.Numerics.Vector2;

namespace Riftbound
{
    internal sealed class DuelApp : MonoBehaviour
    {
        private LanDuelSession session;
        private DuelMenus menus;
        private DuelArena arena;
        private DuelCamera cameraRig;
        private DuelInput input;
        private DuelPage page;
        private bool acceptingInput;
        private int cameraRound = -1;
        private int lastHitSerial;
        private (WorldPoint Move, WorldPoint Aim) axes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            new GameObject("Riftbound: Duel").AddComponent<DuelApp>();
        }

        private void Awake()
        {
            Application.runInBackground = true;
            DuelSettings.Load();
            QualitySettings.vSyncCount = 0;
            Time.fixedDeltaTime = 1f / DuelRules.TicksPerSecond;
            session = gameObject.AddComponent<LanDuelSession>();
            var court = new GameObject("Gate of the Rift");
            court.transform.SetParent(transform);
            arena = new DuelArena(court.transform);
            cameraRig = new DuelCamera(transform);
            input = new DuelInput();
            menus = new DuelMenus(transform, session, Navigate);
            Navigate(DuelPage.Home);
            if (DuelBenchmark.Requested(out var args))
                gameObject.AddComponent<DuelBenchmark>().Begin(session, args);
            else if (DuelNetTest.Requested(out args))
                gameObject.AddComponent<DuelNetTest>().Begin(session, args);
        }

        private void Update()
        {
            DuelSnapshot snapshot = session.Snapshot;
            Navigate(PageForSession(snapshot));
            MenuShortcuts(snapshot);
            UpdateOwnerInput(snapshot);
            menus.Refresh(snapshot, input.UsesPad, input.ControllerNotice);
        }

        private Vector2 predictionOffset;
        private System.Numerics.Vector2 predictedPrevious, predictedCurrent;
        private float predictedHeightPrevious, predictedHeightCurrent;

        private void FixedUpdate()
        {
            // Every simulation tick: halving the rate added up to 33 ms of input latency and steppy steering.
            if (acceptingInput)
                session.SendMovement(axes.Move, axes.Aim, input.Sprinting);
            var prediction = session.Prediction;
            predictedPrevious = predictedCurrent;
            predictedHeightPrevious = predictedHeightCurrent;
            predictedCurrent = prediction.Position;
            predictedHeightCurrent = prediction.Height;
        }

        /// <summary>
        /// The guest's own fighter is drawn at its predicted pose, blended between fixed ticks for any frame rate.
        /// Host corrections are absorbed into an offset that decays over ~0.1 s, so they never pop.
        /// </summary>
        private void ApplyPrediction()
        {
            var prediction = session.Prediction;
            if (session.IsHost || !prediction.Active)
            {
                predictionOffset = Vector2.zero;
                predictedPrevious = predictedCurrent = prediction.Position;
                return;
            }
            predictionOffset -= session.ConsumeCorrection();
            if (predictionOffset.sqrMagnitude > 9f) predictionOffset = Vector2.zero;
            predictionOffset *= Mathf.Exp(-Time.unscaledDeltaTime / 0.09f);
            float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            var blended = System.Numerics.Vector2.Lerp(predictedPrevious, predictedCurrent, alpha);
            float height = Mathf.Lerp(predictedHeightPrevious, predictedHeightCurrent, alpha);
            var facing = prediction.Facing;
            arena.Predict(session.Seat, new Vector2(blended.X, blended.Y) + predictionOffset, height, new Vector2(facing.X, facing.Y));
        }

        private void LateUpdate()
        {
            DuelSnapshot snapshot = session.Snapshot;
            ApplyPrediction();
            arena.Show(snapshot);
            if (arena.HitSerial != lastHitSerial)
            {
                lastHitSerial = arena.HitSerial;
                bool mine = arena.HitSeat == session.Seat;
                float weight = arena.HitWeight;
                cameraRig.AddTrauma(mine ? 0.38f + 0.35f * weight : 0.16f + 0.22f * weight);
                input.Rumble(mine ? 0.5f + 0.45f * weight : 0.15f + 0.25f * weight,
                    mine ? 0.75f : 0.4f + 0.3f * weight, 0.08f + 0.09f * weight);
            }
            if (snapshot.Phase == DuelPhase.Lobby)
            {
                menus.Numbers.Reset();
                cameraRig.Preview();
                cameraRound = -1;
                return;
            }

            Vector3 local = arena.LocalPosition(session.Seat);
            if (cameraRound != snapshot.Round)
            {
                cameraRound = snapshot.Round;
                cameraRig.Reset(local, session.Seat);
            }
            else
            {
                Vector3 rival = arena.LocalPosition(snapshot.Rival(session.Seat));
                cameraRig.Follow(local, Vector3.Distance(local, rival), rival);
            }
            menus.Numbers.Show(snapshot, session.Seat, cameraRig.View, arena, page == DuelPage.Fight || page == DuelPage.Results);
        }

        private void OnDestroy()
        {
            input?.Dispose();
            menus?.Dispose();
            arena?.Dispose();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private int linkUntil = -1, previousAssist=-1;
        private void UpdateOwnerInput(DuelSnapshot snapshot)
        {
            input.RefreshController();
            bool active = page == DuelPage.Fight &&
                (snapshot.Phase == DuelPhase.Fighting || snapshot.Phase == DuelPhase.Countdown) &&
                Application.isFocused && !DuelNetTest.Driving;
            input.SetGameplay(active);
            if (!active || snapshot.Phase != DuelPhase.Fighting) linkUntil = -1;
            if (!active)
            {
                if (acceptingInput && snapshot.Phase == DuelPhase.Fighting)
                    session.SendMovement(WorldPoint.Zero, axes.Aim);
                acceptingInput = false;
                return;
            }

            cameraRig.ApplyLook(input.Look);
            axes = cameraRig.Axes(input.Move);
            if (snapshot.Phase == DuelPhase.Countdown)
            {
                acceptingInput = false;
                return;
            }
            int assist=DuelInput.AssistEnabled?(input.UsesPad?2:1):0;
            if(previousAssist!=assist || !acceptingInput) { session.Assist((byte)assist); previousAssist=assist; }
            var command = input.ElementPressed() ?? (input.JumpPressed ? CombatAction.Jump : input.ActionPressed);
            if (command is CombatAction action)
            {
                var local = snapshot.FighterAt(session.Seat);
                if (snapshot.Tick <= linkUntil && !input.Sprinting && local.Jumps == 0 && local.StunTicks == 0)
                    action = FightingStyles.Follow(action);
                linkUntil = action == CombatAction.Strike && local.Jumps == 0
                    ? snapshot.Tick + FightingStyles.Window : -1;
                session.SendAction(action, axes.Aim);
            }
            acceptingInput = true;
        }

        private void MenuShortcuts(DuelSnapshot snapshot)
        {
            if (DuelNetTest.Driving)
                return;                                                       // automated test: ignore stray keys/pads
            switch (page)
            {
                case DuelPage.Settings:
                    if (input.BackPressed || input.OptionsPressed)
                        Navigate(session.State == SessionPhase.Lobby ? DuelPage.Pause : DuelPage.Home);
                    break;
                case DuelPage.Lobby:
                    HandleLobbyShortcuts(snapshot);
                    break;
                case DuelPage.Fight:
                    if (input.OptionsPressed) Navigate(DuelPage.Pause);
                    break;
                case DuelPage.Pause:
                    if (input.OptionsPressed || input.BackPressed) Navigate(DuelPage.Fight);
                    break;
                case DuelPage.Connecting:
                case DuelPage.Results:
                    if (input.BackPressed || input.EscapePressed) session.Leave();
                    break;
                case DuelPage.Host:
                case DuelPage.Join:
                    if (input.BackPressed || input.EscapePressed) Navigate(DuelPage.Friend);
                    break;
                case DuelPage.Friend:
                    if (input.BackPressed || input.EscapePressed) Navigate(DuelPage.Home);
                    break;
            }
        }

        private void HandleLobbyShortcuts(DuelSnapshot snapshot)
        {

            if (input.PreviousPressed || input.NextPressed)
            {
                int pick = (int)snapshot.FighterAt(session.Seat).Hero;
                int step = input.NextPressed ? 1 : -1;
                session.Select((Hero)((pick + step + DuelRules.HeroCount) % DuelRules.HeroCount));
            }
            if (input.OptionsOnPad)
                session.Ready();
            if (input.BackPressed || input.EscapePressed)
                session.Leave();
        }

        private DuelPage PageForSession(DuelSnapshot snapshot)
        {
            if (session.State == SessionPhase.Connecting)
                return DuelPage.Connecting;
            if (session.State == SessionPhase.Lobby)
            {
                if (snapshot.Phase == DuelPhase.Lobby)
                    return DuelPage.Lobby;
                if (snapshot.Phase == DuelPhase.Results)
                    return DuelPage.Results;
                return page == DuelPage.Pause || page == DuelPage.Settings ? page : DuelPage.Fight;
            }

            if (page == DuelPage.Connecting)
                return connectFrom;
            return page == DuelPage.Join || page == DuelPage.Host || page == DuelPage.Friend || page == DuelPage.Settings ? page : DuelPage.Home;
        }

        private DuelPage connectFrom = DuelPage.Join;

        private void Navigate(DuelPage next)
        {
            if (next == DuelPage.Connecting && page != DuelPage.Connecting)
                connectFrom = page == DuelPage.Host ? page : DuelPage.Join;
            page = next;
            session.SetSoloPaused(page == DuelPage.Pause || page == DuelPage.Settings);
            menus.Show(page);
            bool locked = page == DuelPage.Fight;
            CursorLockMode desired = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != desired)
                Cursor.lockState = desired;
            Cursor.visible = !locked;
        }
    }
}
