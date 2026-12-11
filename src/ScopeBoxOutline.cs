using System;
using System.Collections.Generic;
using System.Linq;

namespace RevitScopeBoxCopy
{
    internal readonly struct ScopePoint
    {
        public ScopePoint(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double LengthSquared => X * X + Y * Y + Z * Z;

        public static ScopePoint operator +(ScopePoint a, ScopePoint b) => new ScopePoint(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static ScopePoint operator -(ScopePoint a, ScopePoint b) => new ScopePoint(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    internal sealed class ScopeBoxOutline
    {
        private const double Tolerance = 0.5 / 304.8;
        private const double ToleranceSquared = Tolerance * Tolerance;
        private const double EdgeComponentTolerance = 1e-8;
        private readonly List<ScopePoint> corners = new List<ScopePoint>(8);
        private readonly List<ScopePoint> horizontalEdges = new List<ScopePoint>(8);

        public ScopeBoxOutline(IEnumerable<(ScopePoint Start, ScopePoint End)> edges)
        {
            foreach (var edge in edges)
            {
                AddCorner(edge.Start);
                AddCorner(edge.End);

                ScopePoint direction = edge.End - edge.Start;
                if (Math.Abs(direction.Z) < EdgeComponentTolerance && direction.LengthSquared > ToleranceSquared)
                    horizontalEdges.Add(direction);
            }

            if (corners.Count != 8 || horizontalEdges.Count == 0)
                throw new InvalidOperationException("Не удалось прочитать восемь углов и горизонтальные рёбра области видимости.");

            Center = new ScopePoint(corners.Average(p => p.X), corners.Average(p => p.Y), corners.Average(p => p.Z));
        }

        public ScopePoint Center { get; }

        public bool MatchesPosition(ScopeBoxOutline target) => corners.All(corner => target.Contains(corner));

        public double RotationTo(ScopeBoxOutline target)
        {
            ScopePoint edge = horizontalEdges[0];
            var angles = new List<double>(1 + 2 * target.horizontalEdges.Count) { 0 };
            foreach (ScopePoint targetEdge in target.horizontalEdges)
            {
                double cross = edge.X * targetEdge.Y - edge.Y * targetEdge.X;
                double dot = edge.X * targetEdge.X + edge.Y * targetEdge.Y;
                angles.Add(Math.Atan2(cross, dot));
                angles.Add(Math.Atan2(-cross, -dot));
            }

            foreach (double angle in angles.OrderBy(Math.Abs))
            {
                double sin = Math.Sin(angle);
                double cos = Math.Cos(angle);
                if (corners.All(corner => target.Contains(Rotate(corner - Center, sin, cos) + target.Center)))
                    return angle;
            }

            throw new InvalidOperationException("Габариты или наклон копии нельзя совместить с исходной областью поворотом вокруг вертикали.");
        }

        private void AddCorner(ScopePoint corner)
        {
            if (!Contains(corner))
                corners.Add(corner);
        }

        private bool Contains(ScopePoint point) => corners.Any(corner => (corner - point).LengthSquared <= ToleranceSquared);

        private static ScopePoint Rotate(ScopePoint point, double sin, double cos) =>
            new ScopePoint(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos, point.Z);
    }
}
