using System;
using System.Numerics;

namespace Riftbound
{
    internal static class ArenaRoute
    {
        private static readonly Vector2[] Corners = CoverCorners();
        private static readonly float[,] Routes = CornerDistances();

        public static Vector2 Toward(Vector2 from, Vector2 target, int decisionTicks)
        {
            if (Clear(from, target))
                return Vector2.Normalize(target - from);

            float shortest = float.PositiveInfinity;
            var waypoint = target;
            for (int i = 0; i < Corners.Length; i++)
            {
                if (Vector2.DistanceSquared(from, Corners[i]) < 0.01f || !Clear(from, Corners[i]))
                    continue;
                float distance = Vector2.Distance(from, Corners[i]) + DistanceToTarget(i, target);
                if (distance >= shortest)
                    continue;
                shortest = distance;
                waypoint = Corners[i];
            }
            // Stop at the corner if it is closer than a full decision interval.
            var offset = waypoint - from;
            float stride = DuelRules.MoveSpeed * decisionTicks / DuelRules.TicksPerSecond;
            return offset / MathF.Max(stride, offset.Length());
        }

        private static float DistanceToTarget(int start, Vector2 target)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < Corners.Length; i++)
                if (Clear(Corners[i], target))
                    best = MathF.Min(best, Routes[start, i] + Vector2.Distance(Corners[i], target));
            return best;
        }

        private static bool Clear(Vector2 from, Vector2 to) =>
            float.IsPositiveInfinity(ArenaLayout.CoverContact(from, to, DuelRules.FighterRadius));

        private static Vector2[] CoverCorners()
        {
            var half = ArenaLayout.CoverSize / 2 + new Vector2(DuelRules.FighterRadius + 0.35f);
            var rotation = Matrix3x2.CreateRotation(-ArenaLayout.CoverAngle * MathF.PI / 180);
            var corners = new Vector2[8];
            int index = 0;
            foreach (var center in new[] { ArenaLayout.NorthCover, ArenaLayout.SouthCover })
                for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        corners[index++] = center + Vector2.Transform(half * new Vector2(x, y), rotation);
            return corners;
        }

        private static float[,] CornerDistances()
        {
            // The cover never moves, so solve paths between the eight corners only once.
            int count = Corners.Length;
            var paths = new float[count, count];
            for (int i = 0; i < count; i++)
                for (int j = 0; j < count; j++)
                    paths[i, j] = Clear(Corners[i], Corners[j])
                        ? Vector2.Distance(Corners[i], Corners[j]) : float.PositiveInfinity;

            for (int via = 0; via < count; via++)
                for (int i = 0; i < count; i++)
                    for (int j = 0; j < count; j++)
                        paths[i, j] = MathF.Min(paths[i, j], paths[i, via] + paths[via, j]);
            return paths;
        }
    }
}
