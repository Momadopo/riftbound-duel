using System;
using System.Numerics;

namespace Riftbound
{
    public static class ArenaLayout
    {
        public const float Width = 44f;
        public const float Depth = 38f;
        public const float SpawnOffset = 13.5f;
        public const float CoverHeight = 1.2f;

        public static readonly Vector2 CoverSize = new Vector2(3f, 1.4f);
        public static readonly Vector2 NorthCover = new Vector2(-5f, 3.9f);
        public static readonly Vector2 SouthCover = -NorthCover;
        public const float CoverAngle = 20f;
        private static readonly Vector2[] Covers = { NorthCover, SouthCover };

        private static readonly Vector2 Bounds = new Vector2(Width, Depth) * 0.5f;
        private static readonly float CoverCos = MathF.Cos(CoverAngle * MathF.PI / 180f);
        private static readonly float CoverSin = MathF.Sin(CoverAngle * MathF.PI / 180f);

        public static Vector2 Spawn(int seat) => new Vector2((seat & 1) == 0 ? -SpawnOffset : SpawnOffset, seat >= 2 ? 7f : 0f);

        public static Vector2 ClampToCourt(Vector2 position, float radius)
        {
            var edge = Bounds - new Vector2(radius);
            return Vector2.Clamp(position, -edge, edge);
        }

        public static Vector2 Walk(Vector2 from, Vector2 displacement, Vector2 opponent)
            => Travel(from, displacement, (opponent, 0));

        public static float Floor(Vector2 position) =>
            float.IsPositiveInfinity(CoverContact(position, position, DuelRules.FighterRadius)) ? 0 : CoverHeight;

        /// <summary>
        /// Swept collide-and-slide: the fighter's circle advances to the first contact, then the remaining
        /// motion is projected onto the contact surface, up to four times. Nothing tunnels, and glancing
        /// contact with the angled cover or the opponent slides instead of stopping dead.
        /// </summary>
        public static Vector2 Travel(Vector2 from, Vector2 displacement, (Vector2 opponent, float height) contact)
        {
            const float radius = DuelRules.FighterRadius;
            const float skin = 0.002f;
            // Within LedgeAssist of the top, the cover no longer blocks: the landing snaps up onto it.
            bool coverSolid = contact.height < CoverHeight - DuelRules.LedgeAssist;
            var position = from;
            var remaining = displacement;
            for (int pass = 0; pass < 4 && remaining.LengthSquared() > 1e-12f; pass++)
            {
                float hit = 1f;
                var normal = Vector2.Zero;
                if (coverSolid)
                {
                    foreach (var center in Covers)
                    {
                        float t = SegmentCoverContact(position - center, position + remaining - center, radius);
                        if (t < hit)
                        {
                            hit = t;
                            normal = CoverNormal(position + remaining * t - center, radius);
                        }
                    }
                }

                float bump = CircleSweep(position, remaining, contact.opponent, 2 * radius);
                if (bump < hit)
                {
                    hit = bump;
                    normal = DuelRules.Facing(position + remaining * bump - contact.opponent, -remaining);
                }

                if (hit >= 1f)
                {
                    position += remaining;
                    break;
                }

                position += remaining * hit + normal * skin;
                var rest = remaining * (1f - hit);
                remaining = rest - normal * MathF.Min(0f, Vector2.Dot(rest, normal));
            }
            return ClampToCourt(position, radius);
        }

        public static float CoverContact(Vector2 from, Vector2 to, float radius)
        {
            return MathF.Min(
                SegmentCoverContact(from - NorthCover, to - NorthCover, radius),
                SegmentCoverContact(from - SouthCover, to - SouthCover, radius));
        }

        /// <summary>Outward surface normal of the radius-expanded cover box at a point near its boundary.</summary>
        private static Vector2 CoverNormal(Vector2 relative, float radius)
        {
            var local = CoverLocal(relative);
            var half = CoverSize * 0.5f + new Vector2(radius);
            // Pick the face whose expanded boundary the point lies on (largest normalised penetration axis).
            float x = MathF.Abs(local.X) / half.X;
            float z = MathF.Abs(local.Y) / half.Y;
            var localNormal = x > z ? new Vector2(MathF.Sign(local.X), 0) : new Vector2(0, MathF.Sign(local.Y));
            // Rotate back to world space (inverse of CoverLocal).
            return new Vector2(localNormal.X * CoverCos + localNormal.Y * CoverSin,
                -localNormal.X * CoverSin + localNormal.Y * CoverCos);
        }

        /// <summary>Fraction of the move at which a circle sweeping from start reaches the clearance around a point.</summary>
        private static float CircleSweep(Vector2 start, Vector2 move, Vector2 point, float clearance)
        {
            var offset = start - point;
            float outside = offset.LengthSquared() - clearance * clearance;
            float approach = Vector2.Dot(offset, move);
            if (outside <= 0)
                return approach < 0 ? 0f : float.PositiveInfinity; // overlapping: only separation is allowed
            float a = move.LengthSquared();
            float discriminant = approach * approach - a * outside;
            if (a < 1e-12f || approach >= 0 || discriminant < 0)
                return float.PositiveInfinity;
            return (-approach - MathF.Sqrt(discriminant)) / a;
        }

        private static float SegmentCoverContact(Vector2 start, Vector2 end, float radius)
        {
            Vector2 localStart = CoverLocal(start);
            Vector2 delta = CoverLocal(end) - localStart;
            Vector2 halfSize = CoverSize * 0.5f + new Vector2(radius);
            var x = ClipAxis(localStart.X, delta.X, halfSize.X);
            var z = ClipAxis(localStart.Y, delta.Y, halfSize.Y);
            float enter = MathF.Max(0, MathF.Max(x.Enter, z.Enter));
            float exit = MathF.Min(1, MathF.Min(x.Exit, z.Exit));
            return enter <= exit ? enter : float.PositiveInfinity;
        }

        private static Vector2 CoverLocal(Vector2 point) =>
            new Vector2(point.X * CoverCos - point.Y * CoverSin, point.X * CoverSin + point.Y * CoverCos);

        private static (float Enter, float Exit) ClipAxis(float from, float delta, float halfSize)
        {
            if (MathF.Abs(delta) < 0.000001f)
                return MathF.Abs(from) <= halfSize
                    ? (float.NegativeInfinity, float.PositiveInfinity)
                    : (float.PositiveInfinity, float.NegativeInfinity);

            float first = (-halfSize - from) / delta;
            float second = (halfSize - from) / delta;
            return (MathF.Min(first, second), MathF.Max(first, second));
        }
    }
}
