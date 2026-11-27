using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.Geometry;

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    /// <summary>Đa giác / đường gấp khúc 2D thuần hình học phục vụ kiểm tra bao vùng và giao cắt.</summary>
    internal sealed class BoundaryPolygon2D
    {
        public IReadOnlyList<Point2d> Vertices { get; }
        public bool CloseEdges { get; }
        private readonly double _minX, _minY, _maxX, _maxY;

        public BoundaryPolygon2D(IReadOnlyList<Point2d> vertices, bool closeEdges)
        {
            Vertices = vertices;
            CloseEdges = closeEdges;
            if (vertices.Count > 0) ComputeBounds(vertices, out _minX, out _minY, out _maxX, out _maxY);
        }

        public bool ContainsOrOnBoundary(Point2d pt, double eps) =>
            Vertices.Count >= 2 &&
            pt.X >= _minX - eps && pt.X <= _maxX + eps && pt.Y >= _minY - eps && pt.Y <= _maxY + eps &&
            IsPointInOrOnRing(pt, Vertices, CloseEdges, eps);

        public bool IntersectsSegment(Point2d p1, Point2d p2, double eps)
        {
            if (Vertices.Count < 2) return false;
            if (Math.Max(p1.X, p2.X) < _minX - eps || Math.Min(p1.X, p2.X) > _maxX + eps ||
                Math.Max(p1.Y, p2.Y) < _minY - eps || Math.Min(p1.Y, p2.Y) > _maxY + eps)
                return false;

            int edgeCount = CloseEdges ? Vertices.Count : 1;
            for (int i = 0; i < edgeCount; i++)
                if (SegmentsIntersect(p1, p2, Vertices[i], Vertices[(i + 1) % Vertices.Count], eps)) return true;
            return false;
        }

        public double DistanceToAabb(double minX, double minY, double maxX, double maxY)
        {
            if (Vertices.Count == 0) return double.MaxValue;
            double dx = maxX < _minX ? _minX - maxX : (minX > _maxX ? minX - _maxX : 0.0);
            double dy = maxY < _minY ? _minY - maxY : (minY > _maxY ? minY - _maxY : 0.0);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public double DistanceToPoint(Point2d pt) => DistanceToAabb(pt.X, pt.Y, pt.X, pt.Y);

        public static void ComputeBounds(IReadOnlyList<Point2d> pts, out double minX, out double minY, out double maxX, out double maxY)
        {
            minX = double.MaxValue; minY = double.MaxValue;
            maxX = double.MinValue; maxY = double.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                Point2d p = pts[i];
                if (p.X < minX) minX = p.X; if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X; if (p.Y > maxY) maxY = p.Y;
            }
        }

        public static bool IsPointInOrOnRing(Point2d pt, IReadOnlyList<Point2d> ring, bool closeEdges, double eps)
        {
            int n = ring.Count;
            if (n < 2) return false;
            if (!closeEdges) return IsPointOnSegment(pt, ring[0], ring[1], eps);
            for (int i = 0; i < n; i++)
                if (IsPointOnSegment(pt, ring[i], ring[(i + 1) % n], eps)) return true;

            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double yi = ring[i].Y, yj = ring[j].Y;
                if ((yi > pt.Y) != (yj > pt.Y) &&
                    pt.X < (ring[j].X - ring[i].X) * (pt.Y - yi) / (yj - yi) + ring[i].X)
                    inside = !inside;
            }
            return inside;
        }

        public static bool IsPointOnSegment(Point2d p, Point2d a, Point2d b, double eps)
        {
            if (p.X < Math.Min(a.X, b.X) - eps || p.X > Math.Max(a.X, b.X) + eps ||
                p.Y < Math.Min(a.Y, b.Y) - eps || p.Y > Math.Max(a.Y, b.Y) + eps)
                return false;

            double dx = b.X - a.X, dy = b.Y - a.Y, lenSq = dx * dx + dy * dy;
            if (lenSq <= eps * eps)
                return (p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y) <= eps * eps;

            double len = Math.Sqrt(lenSq);
            if (Math.Abs(dx * (p.Y - a.Y) - dy * (p.X - a.X)) / len > eps) return false;
            double proj = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len;
            return proj >= -eps && proj <= len + eps;
        }

        public static bool SegmentsIntersect(Point2d a, Point2d b, Point2d c, Point2d d, double eps)
        {
            if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) - eps || Math.Min(a.X, b.X) > Math.Max(c.X, d.X) + eps ||
                Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) - eps || Math.Min(a.Y, b.Y) > Math.Max(c.Y, d.Y) + eps)
                return false;

            if (IsPointOnSegment(a, c, d, eps) || IsPointOnSegment(b, c, d, eps) ||
                IsPointOnSegment(c, a, b, eps) || IsPointOnSegment(d, a, b, eps))
                return true;

            double d1 = Cross(a, b, c), d2 = Cross(a, b, d), d3 = Cross(c, d, a), d4 = Cross(c, d, b);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        private static double Cross(Point2d o, Point2d a, Point2d b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    }
}
