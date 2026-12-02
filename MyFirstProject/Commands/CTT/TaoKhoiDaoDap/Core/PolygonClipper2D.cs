using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core
{
    public readonly struct OverlayVertex
    {
        public readonly double X;
        public readonly double Y;
        public readonly double ZBase;
        public readonly double ZComp;

        public OverlayVertex(double x, double y, double zBase, double zComp)
        {
            X = x;
            Y = y;
            ZBase = zBase;
            ZComp = zComp;
        }
    }

    /// <summary>
    /// Các phép cắt đa giác 2D lồi (Sutherland-Hodgman), tách theo đường đồng mức chênh cao 0 (ΔZ = 0)
    /// và tam giác hóa đa giác đơn (Ear-Clipping) cho đường bao mặt bằng.
    /// </summary>
    public static class PolygonClipper2D
    {
        private const double EdgeEps = 1e-10;
        private const double VertexMergeEps = 1e-8;

        public static void ClipTriangleByTriangle(
            in Tri3D baseTri,
            in Tri3D compTri,
            List<OverlayVertex> output)
        {
            output.Clear();
            var work = new List<OverlayVertex>(8)
            {
                new OverlayVertex(baseTri.P0.X, baseTri.P0.Y, baseTri.P0.Z, compTri.EvalZ(baseTri.P0.X, baseTri.P0.Y)),
                new OverlayVertex(baseTri.P1.X, baseTri.P1.Y, baseTri.P1.Z, compTri.EvalZ(baseTri.P1.X, baseTri.P1.Y)),
                new OverlayVertex(baseTri.P2.X, baseTri.P2.Y, baseTri.P2.Z, compTri.EvalZ(baseTri.P2.X, baseTri.P2.Y))
            };

            var next = new List<OverlayVertex>(8);
            ClipByEdge(work, next, compTri.P0.X, compTri.P0.Y, compTri.P1.X, compTri.P1.Y);
            if (next.Count < 3) return;

            work.Clear();
            ClipByEdge(next, work, compTri.P1.X, compTri.P1.Y, compTri.P2.X, compTri.P2.Y);
            if (work.Count < 3) return;

            ClipByEdge(work, output, compTri.P2.X, compTri.P2.Y, compTri.P0.X, compTri.P0.Y);
            DeduplicateAdjacent(output);
        }

        public static void ClipOverlayByTriangle2D(
            IReadOnlyList<OverlayVertex> poly,
            Pt2 a,
            Pt2 b,
            Pt2 c,
            List<OverlayVertex> output)
        {
            output.Clear();
            if (poly.Count < 3) return;

            var bufA = new List<OverlayVertex>(poly.Count + 4);
            var bufB = new List<OverlayVertex>(poly.Count + 4);

            ClipByEdge(poly, bufA, a.X, a.Y, b.X, b.Y);
            if (bufA.Count < 3) return;

            ClipByEdge(bufA, bufB, b.X, b.Y, c.X, c.Y);
            if (bufB.Count < 3) return;

            ClipByEdge(bufB, output, c.X, c.Y, a.X, a.Y);
            DeduplicateAdjacent(output);
        }

        public static void SplitByZeroDeltaZ(
            IReadOnlyList<OverlayVertex> poly,
            double snapEps,
            List<OverlayVertex> fillOut,
            List<OverlayVertex> cutOut)
        {
            fillOut.Clear();
            cutOut.Clear();
            if (poly.Count < 3) return;

            var snapped = new List<OverlayVertex>(poly.Count);
            bool hasPos = false;
            bool hasNeg = false;

            for (int i = 0; i < poly.Count; i++)
            {
                OverlayVertex v = poly[i];
                double d = v.ZComp - v.ZBase;
                if (Math.Abs(d) <= snapEps)
                {
                    double mid = 0.5 * (v.ZBase + v.ZComp);
                    snapped.Add(new OverlayVertex(v.X, v.Y, mid, mid));
                }
                else
                {
                    snapped.Add(v);
                    if (d > 0.0) hasPos = true;
                    else hasNeg = true;
                }
            }

            if (!hasPos && !hasNeg) return;

            if (!hasNeg)
            {
                fillOut.AddRange(snapped);
                return;
            }
            if (!hasPos)
            {
                cutOut.AddRange(snapped);
                return;
            }

            ClipHalfPlaneDeltaZ(snapped, keepPositive: true, fillOut);
            ClipHalfPlaneDeltaZ(snapped, keepPositive: false, cutOut);
        }

        public static double ComputePolygonArea2D(IReadOnlyList<OverlayVertex> poly)
        {
            if (poly.Count < 3) return 0.0;
            double area2 = 0.0;
            double ox = poly[0].X;
            double oy = poly[0].Y;
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                double ax = poly[i].X - ox;
                double ay = poly[i].Y - oy;
                double bx = poly[i + 1].X - ox;
                double by = poly[i + 1].Y - oy;
                area2 += ax * by - ay * bx;
            }
            return Math.Abs(0.5 * area2);
        }

        public static List<(Pt2 A, Pt2 B, Pt2 C)> TriangulateSimplePolygon2D(IReadOnlyList<Pt2> rawRing)
        {
            var result = new List<(Pt2 A, Pt2 B, Pt2 C)>();
            List<Pt2> pts = CleanRing(rawRing);
            if (pts.Count < 3) return result;

            if (SignedArea(pts) < 0.0) pts.Reverse();

            var indices = new List<int>(pts.Count);
            for (int i = 0; i < pts.Count; i++) indices.Add(i);

            int guard = 0;
            bool allowCollinear = false;
            while (indices.Count >= 3 && guard < pts.Count * pts.Count + 16)
            {
                guard++;
                bool clipped = false;
                for (int i = 0; i < indices.Count; i++)
                {
                    int iPrev = indices[(i - 1 + indices.Count) % indices.Count];
                    int iCurr = indices[i];
                    int iNext = indices[(i + 1) % indices.Count];

                    Pt2 a = pts[iPrev];
                    Pt2 b = pts[iCurr];
                    Pt2 c = pts[iNext];

                    double cross = Cross(a, b, c);
                    if (!allowCollinear ? cross <= EdgeEps : cross < -EdgeEps) continue;
                    if (ContainsAnyPoint(pts, indices, iPrev, iCurr, iNext, a, b, c)) continue;

                    if (cross > EdgeEps)
                    {
                        result.Add((a, b, c));
                    }
                    indices.RemoveAt(i);
                    clipped = true;
                    allowCollinear = false;
                    break;
                }

                if (!clipped)
                {
                    if (!allowCollinear)
                    {
                        allowCollinear = true;
                        continue;
                    }
                    break;
                }
            }

            return result;
        }

        private static void ClipByEdge(
            IReadOnlyList<OverlayVertex> input,
            List<OverlayVertex> output,
            double ax,
            double ay,
            double bx,
            double by)
        {
            output.Clear();
            int count = input.Count;
            if (count == 0) return;

            double ex = bx - ax;
            double ey = by - ay;
            double len = Math.Sqrt(ex * ex + ey * ey);
            if (len <= 1e-12) return;
            double tol = -EdgeEps * len;

            OverlayVertex prev = input[count - 1];
            double prevDist = ex * (prev.Y - ay) - ey * (prev.X - ax);
            bool prevInside = prevDist >= tol;

            for (int i = 0; i < count; i++)
            {
                OverlayVertex curr = input[i];
                double currDist = ex * (curr.Y - ay) - ey * (curr.X - ax);
                bool currInside = currDist >= tol;

                if (currInside != prevInside)
                {
                    double denom = prevDist - currDist;
                    double t = Math.Abs(denom) > 1e-30 ? Math.Clamp(prevDist / denom, 0.0, 1.0) : 0.5;
                    output.Add(Lerp(prev, curr, t));
                }

                if (currInside)
                {
                    output.Add(curr);
                }

                prev = curr;
                prevDist = currDist;
                prevInside = currInside;
            }
        }

        private static void ClipHalfPlaneDeltaZ(
            IReadOnlyList<OverlayVertex> input,
            bool keepPositive,
            List<OverlayVertex> output)
        {
            output.Clear();
            int count = input.Count;
            if (count < 3) return;

            double sign = keepPositive ? 1.0 : -1.0;
            OverlayVertex prev = input[count - 1];
            double prevVal = sign * (prev.ZComp - prev.ZBase);
            bool prevIn = prevVal >= 0.0;

            for (int i = 0; i < count; i++)
            {
                OverlayVertex curr = input[i];
                double currVal = sign * (curr.ZComp - curr.ZBase);
                bool currIn = currVal >= 0.0;

                if (currIn != prevIn)
                {
                    double denom = prevVal - currVal;
                    double t = Math.Abs(denom) > 1e-30 ? Math.Clamp(prevVal / denom, 0.0, 1.0) : 0.5;
                    OverlayVertex mid = Lerp(prev, curr, t);
                    double zZero = 0.5 * (mid.ZBase + mid.ZComp);
                    output.Add(new OverlayVertex(mid.X, mid.Y, zZero, zZero));
                }

                if (currIn)
                {
                    output.Add(curr);
                }

                prev = curr;
                prevVal = currVal;
                prevIn = currIn;
            }

            DeduplicateAdjacent(output);
        }

        private static OverlayVertex Lerp(OverlayVertex a, OverlayVertex b, double t)
        {
            return new OverlayVertex(
                a.X + t * (b.X - a.X),
                a.Y + t * (b.Y - a.Y),
                a.ZBase + t * (b.ZBase - a.ZBase),
                a.ZComp + t * (b.ZComp - a.ZComp));
        }

        private static void DeduplicateAdjacent(List<OverlayVertex> poly)
        {
            if (poly.Count < 2) return;
            for (int i = poly.Count - 1; i >= 1; i--)
            {
                if (IsSameXY(poly[i], poly[i - 1])) poly.RemoveAt(i);
            }
            if (poly.Count >= 2 && IsSameXY(poly[0], poly[poly.Count - 1]))
            {
                poly.RemoveAt(poly.Count - 1);
            }
        }

        private static bool IsSameXY(OverlayVertex a, OverlayVertex b) =>
            Math.Abs(a.X - b.X) < VertexMergeEps && Math.Abs(a.Y - b.Y) < VertexMergeEps;

        private static List<Pt2> CleanRing(IReadOnlyList<Pt2> raw)
        {
            var pts = new List<Pt2>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                Pt2 p = raw[i];
                if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) continue;
                if (pts.Count > 0 && IsNear(pts[pts.Count - 1], p)) continue;
                pts.Add(p);
            }
            if (pts.Count > 1 && IsNear(pts[0], pts[pts.Count - 1]))
            {
                pts.RemoveAt(pts.Count - 1);
            }
            return pts;
        }

        private static bool IsNear(Pt2 a, Pt2 b) =>
            Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;

        private static double SignedArea(IReadOnlyList<Pt2> pts)
        {
            double sum = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                Pt2 a = pts[i];
                Pt2 b = pts[(i + 1) % pts.Count];
                sum += a.X * b.Y - b.X * a.Y;
            }
            return 0.5 * sum;
        }

        private static double Cross(Pt2 a, Pt2 b, Pt2 c) =>
            (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        private static bool ContainsAnyPoint(
            List<Pt2> pts,
            List<int> indices,
            int iPrev,
            int iCurr,
            int iNext,
            Pt2 a,
            Pt2 b,
            Pt2 c)
        {
            for (int k = 0; k < indices.Count; k++)
            {
                int idx = indices[k];
                if (idx == iPrev || idx == iCurr || idx == iNext) continue;
                Pt2 p = pts[idx];
                if (PointInTriangle(p, a, b, c)) return true;
            }
            return false;
        }

        private static bool PointInTriangle(Pt2 p, Pt2 a, Pt2 b, Pt2 c)
        {
            double c0 = Cross(a, b, p);
            double c1 = Cross(b, c, p);
            double c2 = Cross(c, a, p);
            return c0 >= -1e-10 && c1 >= -1e-10 && c2 >= -1e-10;
        }
    }
}
