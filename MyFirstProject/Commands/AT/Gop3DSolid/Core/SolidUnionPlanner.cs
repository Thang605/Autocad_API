using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.AT.Gop3DSolid.Core
{
    /// <summary>Vector dịch tọa độ 3D thuần C# để tránh mất độ chính xác ACIS ở tọa độ lớn (VN-2000).</summary>
    public readonly struct ShiftVector3D
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public ShiftVector3D(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool IsZero => X == 0.0 && Y == 0.0 && Z == 0.0;
    }

    /// <summary>Hộp bao AABB 3D thuần C# dùng cho Sweep-and-Prune và tính dịch tọa độ cục bộ.</summary>
    public readonly struct SolidBounds3D
    {
        public double MinX { get; }
        public double MinY { get; }
        public double MinZ { get; }
        public double MaxX { get; }
        public double MaxY { get; }
        public double MaxZ { get; }

        public SolidBounds3D(double minX, double minY, double minZ, double maxX, double maxY, double maxZ)
        {
            MinX = minX;
            MinY = minY;
            MinZ = minZ;
            MaxX = maxX;
            MaxY = maxY;
            MaxZ = maxZ;
        }

        public bool IsValid =>
            double.IsFinite(MinX) && double.IsFinite(MinY) && double.IsFinite(MinZ) &&
            double.IsFinite(MaxX) && double.IsFinite(MaxY) && double.IsFinite(MaxZ) &&
            MinX <= MaxX && MinY <= MaxY && MinZ <= MaxZ;

        public double CenterX => MinX + (MaxX - MinX) * 0.5;
        public double CenterY => MinY + (MaxY - MinY) * 0.5;
        public double CenterZ => MinZ + (MaxZ - MinZ) * 0.5;

        public double BoxMeasure
        {
            get
            {
                if (!IsValid) return 1.0;
                double dx = Math.Max(0.01, MaxX - MinX);
                double dy = Math.Max(0.01, MaxY - MinY);
                double dz = Math.Max(0.01, MaxZ - MinZ);
                return dx * dy * dz;
            }
        }

        public bool TouchesYZ(SolidBounds3D other, double tol)
        {
            if (!IsValid || !other.IsValid) return false;
            return MinY <= other.MaxY + tol && MaxY >= other.MinY - tol &&
                   MinZ <= other.MaxZ + tol && MaxZ >= other.MinZ - tol;
        }

        public bool Touches(SolidBounds3D other, double tol)
        {
            if (!IsValid || !other.IsValid) return false;
            return MinX <= other.MaxX + tol && MaxX >= other.MinX - tol &&
                   TouchesYZ(other, tol);
        }

        public SolidBounds3D Shift(ShiftVector3D v)
        {
            if (!IsValid || v.IsZero) return this;
            return new SolidBounds3D(MinX + v.X, MinY + v.Y, MinZ + v.Z, MaxX + v.X, MaxY + v.Y, MaxZ + v.Z);
        }

        public SolidBounds3D UnionWith(SolidBounds3D other)
        {
            if (!IsValid) return other;
            if (!other.IsValid) return this;
            return new SolidBounds3D(
                Math.Min(MinX, other.MinX),
                Math.Min(MinY, other.MinY),
                Math.Min(MinZ, other.MinZ),
                Math.Max(MaxX, other.MaxX),
                Math.Max(MaxY, other.MaxY),
                Math.Max(MaxZ, other.MaxZ));
        }
    }

    public readonly struct MergePairCandidate
    {
        public int IndexA { get; }
        public int IndexB { get; }
        public double CombinedWeight { get; }
        public double CombinedMeasure { get; }

        public MergePairCandidate(int indexA, int indexB, double combinedWeight, double combinedMeasure)
        {
            IndexA = indexA;
            IndexB = indexB;
            CombinedWeight = combinedWeight;
            CombinedMeasure = combinedMeasure;
        }
    }

    public sealed class SolidGroupPartition
    {
        public string GroupName { get; }
        public List<int> ItemIndices { get; }

        public SolidGroupPartition(string groupName, List<int> itemIndices)
        {
            GroupName = groupName;
            ItemIndices = itemIndices;
        }
    }

    /// <summary>
    /// Thuật toán lập lịch ghép cây nhị phân cân bằng cho nhiều khối 3D Solid (thuần C#, không mở Transaction).
    /// </summary>
    public static class SolidUnionPlanner
    {
        public static (int, int) PairKey(int idA, int idB) => idA <= idB ? (idA, idB) : (idB, idA);

        public static ShiftVector3D ComputeGroupShift(IReadOnlyList<SolidBounds3D> bounds, double threshold = 1000.0)
        {
            SolidBounds3D total = default;
            bool hasValid = false;
            for (int i = 0; i < bounds.Count; i++)
            {
                if (!bounds[i].IsValid) continue;
                total = hasValid ? total.UnionWith(bounds[i]) : bounds[i];
                hasValid = true;
            }
            if (!hasValid) return default;

            double cx = total.CenterX;
            double cy = total.CenterY;
            double cz = total.CenterZ;
            if (!double.IsFinite(cx) || !double.IsFinite(cy) || !double.IsFinite(cz)) return default;

            if (Math.Max(Math.Abs(cx), Math.Max(Math.Abs(cy), Math.Abs(cz))) < threshold)
                return default;

            return new ShiftVector3D(-Math.Round(cx), -Math.Round(cy), -Math.Round(cz));
        }

        public static ShiftVector3D ComputePairShift(SolidBounds3D a, SolidBounds3D b, double threshold = 500.0)
        {
            if (!a.IsValid && !b.IsValid) return default;
            SolidBounds3D combined = a.UnionWith(b);
            if (!combined.IsValid) return default;

            double cx = combined.CenterX;
            double cy = combined.CenterY;
            double cz = combined.CenterZ;
            if (!double.IsFinite(cx) || !double.IsFinite(cy) || !double.IsFinite(cz)) return default;

            if (Math.Max(Math.Abs(cx), Math.Max(Math.Abs(cy), Math.Abs(cz))) < threshold)
                return default;

            return new ShiftVector3D(-cx, -cy, -cz);
        }

        /// <summary>
        /// Pha 1: Dùng Sweep-and-Prune trục X tìm cặp chạm/chồng AABB, ưu tiên ghép cặp nhẹ trước để cân bằng cây Boolean.
        /// </summary>
        public static List<MergePairCandidate> FindTouchingMatching(
            IReadOnlyList<SolidBounds3D> bounds,
            IReadOnlyList<double> weights,
            IReadOnlyList<int> nodeIds,
            IReadOnlySet<(int, int)> failedPairs,
            double touchTol)
        {
            int count = bounds.Count;
            var result = new List<MergePairCandidate>();
            if (count <= 1) return result;

            double tol = Math.Max(0.0, touchTol);
            var sortedX = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                if (bounds[i].IsValid) sortedX.Add(i);
            }
            sortedX.Sort((ia, ib) => bounds[ia].MinX.CompareTo(bounds[ib].MinX));

            var candidates = new List<MergePairCandidate>(count);
            for (int i = 0; i < sortedX.Count; i++)
            {
                int idxA = sortedX[i];
                SolidBounds3D a = bounds[idxA];
                double aMaxX = a.MaxX + tol;

                for (int j = i + 1; j < sortedX.Count; j++)
                {
                    int idxB = sortedX[j];
                    SolidBounds3D b = bounds[idxB];
                    if (b.MinX > aMaxX) break;
                    if (!a.TouchesYZ(b, tol)) continue;
                    if (failedPairs.Contains(PairKey(nodeIds[idxA], nodeIds[idxB]))) continue;

                    candidates.Add(new MergePairCandidate(
                        idxA,
                        idxB,
                        weights[idxA] + weights[idxB],
                        a.BoxMeasure + b.BoxMeasure));
                }
            }

            return SelectDisjointMatching(candidates, count);
        }

        /// <summary>
        /// Pha 2: Tìm matching song song các cặp hoàn toàn rời nhau (AABB không chạm nhau) để ghép O(1) trên ACIS.
        /// </summary>
        public static List<MergePairCandidate> FindDisjointMatching(
            IReadOnlyList<SolidBounds3D> bounds,
            IReadOnlyList<double> weights,
            IReadOnlyList<int> nodeIds,
            IReadOnlySet<(int, int)> failedPairs,
            double gapTol)
        {
            int count = bounds.Count;
            var result = new List<MergePairCandidate>();
            if (count <= 1) return result;

            double tol = Math.Max(0.0, gapTol);
            var order = CreateWeightSortedIndices(weights, bounds);
            var used = new bool[count];

            for (int oi = 0; oi < order.Length; oi++)
            {
                int idxA = order[oi];
                if (used[idxA]) continue;

                for (int oj = oi + 1; oj < order.Length; oj++)
                {
                    int idxB = order[oj];
                    if (used[idxB]) continue;
                    if (bounds[idxA].Touches(bounds[idxB], tol)) continue;
                    if (failedPairs.Contains(PairKey(nodeIds[idxA], nodeIds[idxB]))) continue;

                    used[idxA] = true;
                    used[idxB] = true;
                    result.Add(new MergePairCandidate(
                        idxA,
                        idxB,
                        weights[idxA] + weights[idxB],
                        bounds[idxA].BoxMeasure + bounds[idxB].BoxMeasure));
                    break;
                }
            }

            return result;
        }

        /// <summary>
        /// Pha 3: Ghép phần dư còn lại bất kể khoảng cách (dùng khi Pha 1/Pha 2 vẫn còn > 1 khối).
        /// </summary>
        public static List<MergePairCandidate> FindFallbackMatching(
            IReadOnlyList<SolidBounds3D> bounds,
            IReadOnlyList<double> weights,
            IReadOnlyList<int> nodeIds,
            IReadOnlySet<(int, int)> failedPairs)
        {
            int count = bounds.Count;
            var result = new List<MergePairCandidate>();
            if (count <= 1) return result;

            var order = CreateWeightSortedIndices(weights, bounds);
            var used = new bool[count];

            for (int oi = 0; oi < order.Length; oi++)
            {
                int idxA = order[oi];
                if (used[idxA]) continue;

                for (int oj = oi + 1; oj < order.Length; oj++)
                {
                    int idxB = order[oj];
                    if (used[idxB]) continue;
                    if (failedPairs.Contains(PairKey(nodeIds[idxA], nodeIds[idxB]))) continue;

                    used[idxA] = true;
                    used[idxB] = true;
                    result.Add(new MergePairCandidate(
                        idxA,
                        idxB,
                        weights[idxA] + weights[idxB],
                        bounds[idxA].BoxMeasure + bounds[idxB].BoxMeasure));
                    break;
                }
            }

            return result;
        }

        public static List<SolidGroupPartition> PartitionGroups(IReadOnlyList<string> layerNames, bool groupByLayer)
        {
            if (layerNames.Count == 0) return new List<SolidGroupPartition>();

            if (!groupByLayer)
            {
                var all = new List<int>(layerNames.Count);
                for (int i = 0; i < layerNames.Count; i++) all.Add(i);
                return new List<SolidGroupPartition> { new SolidGroupPartition("Tất cả Solid", all) };
            }

            var map = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            var displayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < layerNames.Count; i++)
            {
                string raw = string.IsNullOrWhiteSpace(layerNames[i]) ? "0" : layerNames[i].Trim();
                if (!map.TryGetValue(raw, out List<int>? list))
                {
                    list = new List<int>();
                    map[raw] = list;
                    displayNames[raw] = raw;
                }
                list.Add(i);
            }

            var keys = new List<string>(displayNames.Values);
            keys.Sort(StringComparer.OrdinalIgnoreCase);

            var groups = new List<SolidGroupPartition>(keys.Count);
            foreach (string key in keys)
            {
                groups.Add(new SolidGroupPartition(key, map[key]));
            }
            return groups;
        }

        private static List<MergePairCandidate> SelectDisjointMatching(List<MergePairCandidate> candidates, int nodeCount)
        {
            if (candidates.Count == 0) return candidates;

            candidates.Sort((p1, p2) =>
            {
                int cmp = p1.CombinedWeight.CompareTo(p2.CombinedWeight);
                return cmp != 0 ? cmp : p1.CombinedMeasure.CompareTo(p2.CombinedMeasure);
            });

            var used = new bool[nodeCount];
            var selected = new List<MergePairCandidate>(Math.Min(candidates.Count, nodeCount / 2));
            for (int i = 0; i < candidates.Count; i++)
            {
                MergePairCandidate c = candidates[i];
                if (used[c.IndexA] || used[c.IndexB]) continue;
                used[c.IndexA] = true;
                used[c.IndexB] = true;
                selected.Add(c);
            }
            return selected;
        }

        private static int[] CreateWeightSortedIndices(IReadOnlyList<double> weights, IReadOnlyList<SolidBounds3D> bounds)
        {
            var order = new int[weights.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;

            Array.Sort(order, (ia, ib) =>
            {
                int cmp = weights[ia].CompareTo(weights[ib]);
                return cmp != 0 ? cmp : bounds[ia].BoxMeasure.CompareTo(bounds[ib].BoxMeasure);
            });
            return order;
        }
    }
}
