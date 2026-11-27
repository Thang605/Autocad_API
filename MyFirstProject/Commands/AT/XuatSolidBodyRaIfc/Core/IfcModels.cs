using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core
{
    public readonly struct Vec3
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    }

    public readonly struct TriIndex
    {
        public readonly int A;
        public readonly int B;
        public readonly int C;

        public TriIndex(int a, int b, int c)
        {
            A = a;
            B = b;
            C = c;
        }
    }

    public sealed class IfcMeshData
    {
        public List<Vec3> Vertices { get; } = new List<Vec3>();
        public List<TriIndex> Triangles { get; } = new List<TriIndex>();

        public double ComputeSignedVolume()
        {
            double vol6 = 0.0;
            foreach (TriIndex t in Triangles)
            {
                Vec3 p0 = Vertices[t.A];
                Vec3 p1 = Vertices[t.B];
                Vec3 p2 = Vertices[t.C];

                double cx = p1.Y * p2.Z - p1.Z * p2.Y;
                double cy = p1.Z * p2.X - p1.X * p2.Z;
                double cz = p1.X * p2.Y - p1.Y * p2.X;
                vol6 += p0.X * cx + p0.Y * cy + p0.Z * cz;
            }
            return Math.Abs(vol6 / 6.0);
        }

        public bool ComputeBounds(out Vec3 min, out Vec3 max)
        {
            if (Vertices.Count == 0)
            {
                min = default;
                max = default;
                return false;
            }

            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;

            foreach (Vec3 v in Vertices)
            {
                if (v.X < minX) minX = v.X;
                if (v.Y < minY) minY = v.Y;
                if (v.Z < minZ) minZ = v.Z;
                if (v.X > maxX) maxX = v.X;
                if (v.Y > maxY) maxY = v.Y;
                if (v.Z > maxZ) maxZ = v.Z;
            }

            min = new Vec3(minX, minY, minZ);
            max = new Vec3(maxX, maxY, maxZ);
            return true;
        }
    }

    public readonly struct IfcColorRgba : IEquatable<IfcColorRgba>
    {
        public readonly byte R;
        public readonly byte G;
        public readonly byte B;
        /// <summary>0.0 = đặc hoàn toàn, 1.0 = trong suốt hoàn toàn.</summary>
        public readonly double Transparency;

        public IfcColorRgba(byte r, byte g, byte b, double transparency = 0.0)
        {
            R = r;
            G = g;
            B = b;
            Transparency = Math.Clamp(Math.Round(transparency, 3), 0.0, 1.0);
        }

        public bool Equals(IfcColorRgba other) =>
            R == other.R && G == other.G && B == other.B &&
            Math.Abs(Transparency - other.Transparency) < 1e-4;

        public override bool Equals(object? obj) => obj is IfcColorRgba other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(R, G, B, Math.Round(Transparency, 3));
    }

    public enum IfcPropertyKind
    {
        Text,
        Real,
        Integer,
        Boolean
    }

    public sealed class IfcPropertyEntry
    {
        public string Name { get; }
        public object? Value { get; }
        public IfcPropertyKind Kind { get; }

        public IfcPropertyEntry(string name, object? value, IfcPropertyKind kind)
        {
            Name = name;
            Value = value;
            Kind = kind;
        }
    }

    public sealed class IfcPropertySetData
    {
        public string Name { get; }
        public List<IfcPropertyEntry> Properties { get; }

        public IfcPropertySetData(string name, List<IfcPropertyEntry>? properties = null)
        {
            Name = name;
            Properties = properties ?? new List<IfcPropertyEntry>();
        }
    }

    public sealed class IfcExportItem
    {
        public string GlobalId { get; set; } = IfcGuid.NewGuid();
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Tag { get; set; } = "";
        public string LayerName { get; set; } = "0";
        public string EntityType { get; set; } = "Solid3d";
        public string IfcClass { get; set; } = "IfcBuildingElementProxy";
        public IfcMeshData Mesh { get; set; } = new IfcMeshData();
        public IfcColorRgba? Color { get; set; }
        public double? VolumeM3 { get; set; }
        public List<IfcPropertySetData> PropertySets { get; } = new List<IfcPropertySetData>();
    }

    public sealed class IfcExportResult
    {
        public string OutputPath { get; set; } = "";
        public int ExportedCount { get; set; }
        public int SolidCount { get; set; }
        public int BodyCount { get; set; }
        public int SurfaceCount { get; set; }
        public int OtherCount { get; set; }
        public int SkippedCount { get; set; }
        public int ItemsWithAecPsets { get; set; }
        public int TotalAecPsets { get; set; }
        public int ItemsWithoutAecPsets { get; set; }
        public long TotalTriangles { get; set; }
        public long FileSizeBytes { get; set; }
        public Vec3 AppliedOffset { get; set; }
        public Vec3 WorldMin { get; set; }
        public Vec3 WorldMax { get; set; }
        public double UnitScale { get; set; } = 1.0;
        public string DrawingInsunits { get; set; } = "";
        public List<string> Warnings { get; } = new List<string>();
    }
}
