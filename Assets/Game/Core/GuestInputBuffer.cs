using System;
using System.Numerics;

namespace Riftbound
{
    internal enum IntentKind : byte { Move, Action, Select, Ready, Rematch, Skin, Assist }

    internal struct DuelIntent
    {
        public IntentKind Kind;
        public byte Choice;
        public int Round;
        public uint Sequence;
        public Vector2 Move;
        public Vector2 Aim;
        /// <summary>Redundant copy of the previous movement intent (0 = none), so one lost packet costs nothing.</summary>
        public uint PreviousSequence;
        public byte PreviousChoice;
        public Vector2 PreviousMove;
        public Vector2 PreviousAim;
    }

    /// <summary>
    /// Host-side buffer for the guest's gameplay input. Intents are ordered by sequence and consumed one movement
    /// per simulation tick, exactly as the guest simulated them for its own prediction. A short backlog from
    /// network jitter is played out; a long one is skipped to the newest input so latency never accumulates.
    /// Actions keep their place between movements; one that arrives after its slot is applied at once.
    /// A small playout backlog (2 ticks, growing to 4 on a jittery connection and shrinking again after 10 clean
    /// seconds) keeps uneven packet arrival from starving the simulation, and each movement carries the previous
    /// one so isolated losses are recovered.
    /// </summary>
    internal sealed class GuestInputBuffer
    {
        private const int Capacity = 64;
        private const int MaxBacklog = 4;
        private readonly DuelIntent[] queue = new DuelIntent[Capacity];
        private int count;
        private uint consumed;
        private bool buffering = true;
        private int target = 2;
        private int ticks, calm;

        public int Count => count;

        /// <summary>Current playout backlog in ticks (diagnostics).</summary>
        public int Target => target;

        public void Clear()
        {
            count = 0;
            consumed = 0;
            buffering = true;
            target = 2;
            ticks = calm = 0;
        }

        public void Add(DuelIntent intent, Action<DuelIntent> applyLate)
        {
            if (intent.Kind == IntentKind.Move && intent.PreviousSequence > consumed && !Contains(intent.PreviousSequence))
                Insert(new DuelIntent
                {
                    Kind = IntentKind.Move, Round = intent.Round, Sequence = intent.PreviousSequence,
                    Choice = intent.PreviousChoice, Move = intent.PreviousMove, Aim = intent.PreviousAim
                });
            if (intent.Sequence <= consumed)
            {
                if (intent.Kind == IntentKind.Action)
                    applyLate(intent);
                return;
            }
            Insert(intent);
        }

        private bool Contains(uint sequence)
        {
            for (int i = 0; i < count; i++)
                if (queue[i].Sequence == sequence) return true;
            return false;
        }

        private void Insert(DuelIntent intent)
        {
            if (count == Capacity)
            {
                Array.Copy(queue, 1, queue, 0, Capacity - 1);
                count--;
            }
            int at = count;
            while (at > 0 && queue[at - 1].Sequence > intent.Sequence)
                at--;
            if (at > 0 && queue[at - 1].Sequence == intent.Sequence)
                return;                                                       // duplicate
            if (intent.Sequence <= consumed)
                return;
            Array.Copy(queue, at, queue, at + 1, count - at);
            queue[at] = intent;
            count++;
        }

        /// <summary>Call once per simulation tick before stepping the match.</summary>
        public void Drain(Action<DuelIntent> apply)
        {
            ticks++;
            int moves = 0;
            for (int i = 0; i < count; i++)
                if (queue[i].Kind == IntentKind.Move) moves++;
            if (moves == 0)
            {
                if (!buffering && ticks > 1)
                {
                    buffering = true;                                         // ran dry: rebuild a cushion
                    target = Math.Min(MaxBacklog, target + 1);
                    calm = 0;
                }
                if (count == 0) return;
            }
            else if (++calm > 600 && target > 1)
            {
                target--;                                                     // ten clean seconds: trim latency
                calm = 0;
            }
            if (buffering)
            {
                if (moves < target) return;
                buffering = false;
            }
            int budget = moves > target + MaxBacklog ? moves - target : moves > 0 ? 1 : 0;
            int taken = 0;
            while (taken < count)
            {
                var intent = queue[taken];
                if (intent.Kind == IntentKind.Move)
                {
                    if (budget == 0) break;
                    budget--;
                }
                apply(intent);
                consumed = intent.Sequence;
                taken++;
            }
            if (taken > 0)
            {
                Array.Copy(queue, taken, queue, 0, count - taken);
                count -= taken;
            }
        }
    }
}
