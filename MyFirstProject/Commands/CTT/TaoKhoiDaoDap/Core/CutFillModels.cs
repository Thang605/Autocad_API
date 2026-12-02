using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core
{
    public readonly struct Pt2
    {
        public readonly double X;
        public readonly double Y;

        public Pt2(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public readonly struct Pt3
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Pt3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>
    /// Tam giác 3D chuẩn hóa thứ tự đỉnh ngược chiều kim đồng hồ (CCW) trên mặt phẳng XY,
    /// lưu sẵn độ dốc mặt phẳng (DzDx, DzDy) tương đối theo P0 để nội suy cao độ chính xác cao ở tọa độ lớn.
    /// </summary>
    public readonly struct Tri3D
    {
        public readonly Pt3 P0;
        public readonly Pt3 P1;
        public readonly Pt3 P2;
        public readonly double MinX;
        public readonly double MinY;
        public readonly double MaxX;
        public readonly double MaxY;
        public readonly double Cross2D;
        private readonly double _dzDx;
        private readonly double _dzDy;

        private Tri3D(Pt3 p0, Pt3 p1, Pt3 p2, double cross2D)
        {
            P0 = p0;
            P1 = p1;
            P2 = p2;
            Cross2D = cross2D;

            MinX = Math.Min(p0.X, Math.Min(p1.X, p2.X));
            MaxX = Math.Max(p0.X, Math.Max(p1.X, p2.X));
            MinY = Math.Min(p0.Y, Math.Min(p1.Y, p2.Y));
            MaxY = Math.Max(p0.Y, Math.Max(p1.Y, p2.Y));

            double dx1 = p1.X - p0.X;
            double dy1 = p1.Y - p0.Y;
            double dz1 = p1.Z - p0.Z;
            double dx2 = p2.X - p0.X;
            double dy2 = p2.Y - p0.Y;
            double dz2 = p2.Z - p0.Z;

            _dzDx = (dy2 * dz1 - dy1 * dz2) / cross2D;
            _dzDy = (dx1 * dz2 - dx2 * dz1) / cross2D;
        }

        public static bool TryCreate(Pt3 p0, Pt3 p1, Pt3 p2, out Tri3D tri)
        {
            if (!IsFinite(p0) || !IsFinite(p1) || !IsFinite(p2))
            {
                tri = default;
                return false;
            }

            double cross = (p1.X - p0.X) * (p2.Y - p0.Y) - (p1.Y - p0.Y) * (p2.X - p0.X);
            if (Math.Abs(cross) <= 1e-8)
            {
                tri = default;
                return false;
            }

            if (cross < 0.0)
            {
                (p1, p2) = (p2, p1);
                cross = -cross;
            }

            tri = new Tri3D(p0, p1, p2, cross);
            return true;
        }

        public double EvalZ(double x, double y) => P0.Z + _dzDx * (x - P0.X) + _dzDy * (y - P0.Y);

        private static bool IsFinite(Pt3 p) =>
            double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);
    }

    public readonly struct PrismVertex
    {
        public readonly double X;
        public readonly double Y;
        public readonly double ZTop;
        public readonly double ZBot;

        public PrismVertex(double x, double y, double zTop, double zBot)
        {
            X = x;
            Y = y;
            ZTop = zTop;
            ZBot = zBot;
        }

        public double Height => ZTop - ZBot;
    }

    public readonly struct PrismTri
    {
        public readonly int V0;
        public readonly int V1;
        public readonly int V2;

        public PrismTri(int v0, int v1, int v2)
        {
            V0 = v0;
            V1 = v1;
            V2 = v2;
        }
    }

    /// <summary>
    /// Khóa cạnh biên 2D vô hướng lượng tử hóa (độ phân giải 0.1 mm) dùng để khớp nhanh các mảnh Solid liền kề.
    /// </summary>
    public readonly struct EdgeKey2D : IEquatable<EdgeKey2D>
    {
        private const double Scale = 10000.0;

        public readonly long Ax;
        public readonly long Ay;
        public readonly long Bx;
        public readonly long By;

        public EdgeKey2D(double x0, double y0, double x1, double y1)
        {
            long qx0 = (long)Math.Round(x0 * Scale);
            long qy0 = (long)Math.Round(y0 * Scale);
            long qx1 = (long)Math.Round(x1 * Scale);
            long qy1 = (long)Math.Round(y1 * Scale);

            if (qx0 < qx1 || (qx0 == qx1 && qy0 <= qy1))
            {
                Ax = qx0;
                Ay = qy0;
                Bx = qx1;
                By = qy1;
            }
            else
            {
                Ax = qx1;
                Ay = qy1;
                Bx = qx0;
                By = qy0;
            }
        }

        public bool Equals(EdgeKey2D other) => Ax == other.Ax && Ay == other.Ay && Bx == other.Bx && By == other.By;
        public override bool Equals(object? obj) => obj is EdgeKey2D other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Ax, Ay, Bx, By);
    }

    public sealed class CutFillZoneMesh
    {
        public bool IsCut { get; init; }
        public List<PrismVertex> Vertices { get; init; } = new List<PrismVertex>();
        public List<PrismTri> Triangles { get; init; } = new List<PrismTri>();
        public double AnalyticalVolume { get; init; }
        public double Area2D { get; init; }
        public double MaxThickness { get; init; }
    }

    public sealed class PolyhedronChunk
    {
        public bool IsCut { get; init; }
        public int ZoneIndex { get; init; }
        public Pt3 Origin { get; init; }
        public Pt3[] LocalVertices { get; init; } = Array.Empty<Pt3>();
        public int[] FaceStream { get; init; } = Array.Empty<int>();
        public EdgeKey2D[] BoundaryEdgeKeys { get; init; } = Array.Empty<EdgeKey2D>();
        public List<PrismVertex> SourceVertices { get; init; } = new List<PrismVertex>();
        public List<PrismTri> SourceTriangles { get; init; } = new List<PrismTri>();
        public double AnalyticalVolume { get; init; }
    }

    public sealed class ManifoldValidationResult
    {
        public bool IsValid { get; init; }
        public string Error { get; init; } = string.Empty;
        public double SignedVolume { get; init; }
        public int BoundaryHalfEdgeErrors { get; init; }
    }

    public sealed class CutFillAnalysisResult
    {
        public List<CutFillZoneMesh> CutZones { get; init; } = new List<CutFillZoneMesh>();
        public List<CutFillZoneMesh> FillZones { get; init; } = new List<CutFillZoneMesh>();
        public double TotalCutVolume { get; init; }
        public double TotalFillVolume { get; init; }
        public double TotalCutArea { get; init; }
        public double TotalFillArea { get; init; }
        public double NetVolume => TotalFillVolume - TotalCutVolume;
        public int OverlapTrianglePairs { get; init; }
        public int FilteredMicroZoneCount { get; init; }
        public double FilteredMicroVolume { get; init; }
    }
}
