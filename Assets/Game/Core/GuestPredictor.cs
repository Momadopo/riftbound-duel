using System;
using System.Numerics;

namespace Riftbound
{
    /// <summary>
    /// Client-side prediction for the joining player's own fighter.
    ///
    /// The host stays authoritative. The guest runs a replica of its own fighter on the same deterministic motor
    /// (FighterMotion, collision, jumps, dodges) and feeds it the same inputs it sends, one per 60 Hz tick, so its
    /// stick, jumps and dodges respond instantly instead of one round trip later. Every host snapshot carries the
    /// sequence of the newest movement input the host has simulated; the replica's recorded state for that input is
    /// compared with the host's, and the difference is folded into the replica and every later history entry
    /// (rewind-free reconciliation, exact for pure movement because the host consumes one input per tick).
    /// The renderer hides corrections behind a short smoothing offset. Hits, hitstun and knockback come from the
    /// host and are adopted as they arrive.
    /// </summary>
    internal sealed class GuestPredictor
    {
        private const int History = 256;
        /// <summary>Beyond this error the replica is snapped instead of corrected (teleport, round reset, desync).</summary>
        public const float SnapDistance = 2.5f;

        private readonly uint[] historySequence = new uint[History];
        private readonly Vector2[] historyPosition = new Vector2[History];
        private readonly float[] historyHeight = new float[History];
        private Fighter replica;
        private int seat;
        private int tick;
        private int head;
        private int count;
        private uint actionSequence;
        private CombatAction? pendingAction;
        private Vector2 pendingAim;
        private int lastHitsTaken;

        public bool Active => replica != null;
        public Vector2 Position => replica?.Position ?? Vector2.Zero;
        public float Height => replica?.Motion.Height ?? 0f;
        public Vector2 Facing => replica?.Facing ?? Vector2.UnitX;
        public bool Sprinting => replica != null && replica.Motion.Sprinting;
        /// <summary>Size of the last correction (metres), for diagnostics.</summary>
        public float LastCorrection { get; private set; }
        public int Corrections { get; private set; }
        public int Snaps { get; private set; }

        /// <summary>Starts (or restarts) prediction from the host's state, e.g. when a round begins.</summary>
        public void Reset(FighterSnapshot state, int seatIndex)
        {
            seat = seatIndex;
            replica = new Fighter(state.Hero, seat) { Position = state.Position, Facing = state.Aim, Aim = state.Aim };
            replica.Kit.Type=state.Element.Type;
            replica.Motion.Correct(state.Height, state.VerticalSpeed, state.Jumps, 0);
            tick = 0;
            head = count = 0;
            pendingAction = null;
            lastHitsTaken = state.HitsTaken;
            LastCorrection = 0f;
        }

        public void Stop() => replica = null;

        /// <summary>Queues a jump or dodge; it is applied on the next Step, matching the host's input order.</summary>
        public void Action(CombatAction action, Vector2 aim)
        {
            if (replica == null || (action != CombatAction.Jump && action != CombatAction.Dodge))
                return;
            pendingAction = action;
            pendingAim = aim;
        }

        /// <summary>Advances the replica one 60 Hz tick with the movement input sent this tick.</summary>
        public void Step(uint sequence, (Vector2 Move, Vector2 Aim, bool Sprint) axes, Vector2 rival)
        {
            if (replica == null)
                return;
            tick++;
            if (pendingAction.HasValue)
            {
                replica.AcceptAction(++actionSequence, pendingAction.Value, pendingAim);
                pendingAction = null;
            }
            replica.AcceptMovement(sequence, axes, tick);
            replica.AdvanceAction(tick, rival);
            replica.Move(tick, rival);

            head = (head + 1) % History;
            historySequence[head] = sequence;
            historyPosition[head] = replica.Position;
            historyHeight[head] = replica.Motion.Height;
            if (count < History) count++;
        }

        /// <summary>
        /// Applies a host snapshot of this fighter. Returns the horizontal correction applied to the replica so the
        /// renderer can smooth it out.
        /// </summary>
        public Vector2 Reconcile(FighterSnapshot host)
        {
            if (replica == null)
                return Vector2.Zero;

            replica.Kit.Slow=host.Element.Has(Effect.Slow)?tick+4:0;
            replica.Kit.Guard=host.Element.Has(Effect.Guard)?tick+4:0;
            // Host-driven reactions the replica cannot know about.
            if (host.StunTicks > 0)
                replica.StunUntil = Math.Max(replica.StunUntil, tick + host.StunTicks);
            bool struck = host.HitsTaken != lastHitsTaken;
            lastHitsTaken = host.HitsTaken;

            int index = Find(host.MoveAck);
            if (index < 0)
            {
                // The host has not simulated any input we still remember: adopt its state if it is far off.
                if (Vector2.Distance(host.Position, replica.Position) > SnapDistance)
                    return Snap(host);
                return Vector2.Zero;
            }

            Vector2 error = host.Position - historyPosition[index];
            float heightError = host.Height - historyHeight[index];
            LastCorrection = error.Length();
            if (LastCorrection > SnapDistance)
                return Snap(host);

            if (struck || MathF.Abs(heightError) > 0.3f)
                replica.Motion.Correct(MathF.Max(0f, replica.Motion.Height + heightError), host.VerticalSpeed, host.Jumps, tick);

            if (LastCorrection < 0.0005f)
                return Vector2.Zero;

            Corrections++;
            // Fold the error into the replica and into every state recorded after the acknowledged input.
            replica.Position = ArenaLayout.ClampToCourt(replica.Position + error, DuelRules.FighterRadius);
            for (int i = index; ; i = (i + 1) % History)
            {
                historyPosition[i] += error;
                if (i == head) break;
            }
            return error;
        }

        private Vector2 Snap(FighterSnapshot host)
        {
            Snaps++;
            Vector2 before = replica.Position;
            replica.Position = host.Position;
            replica.Motion.Correct(host.Height, host.VerticalSpeed, host.Jumps, tick);
            count = 0;
            return host.Position - before;
        }

        private int Find(uint sequence)
        {
            for (int n = 0, i = head; n < count; n++, i = (i - 1 + History) % History)
            {
                if (historySequence[i] == sequence) return i;
                if (historySequence[i] < sequence) return -1;
            }
            return -1;
        }
    }
}
