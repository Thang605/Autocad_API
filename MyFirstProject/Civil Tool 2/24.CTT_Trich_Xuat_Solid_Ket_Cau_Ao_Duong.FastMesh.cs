using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;

using AcadSurface = Autodesk.AutoCAD.DatabaseServices.Surface;
using CadDBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using CadRegion = Autodesk.AutoCAD.DatabaseServices.Region;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;

namespace MyFirstProject.Civil_Tool_2
{
    public partial class CTT_Trich_Xuat_Solid_Ket_Cau_Ao_Duong_Command
    {
        private const int MaxTrianglesPerSolidChunk = 800;
        private const int MaxTrianglesPerSurfaceChunk = 1500;
        private const int MinSplitChunkSize = 16;

        private readonly struct TinTri
        {
            public readonly Point3d P0;
            public readonly Point3d P1;
            public readonly Point3d P2;

            public TinTri(Point3d p0, Point3d p1, Point3d p2)
            {
                P0 = p0;
                P1 = p1;
                P2 = p2;
            }
        }

        private readonly struct IndexedTri
        {
            public readonly int V0;
            public readonly int V1;
            public readonly int V2;

            public IndexedTri(int v0, int v1, int v2)
            {
                V0 = v0;
                V1 = v1;
                V2 = v2;
            }
        }

        private readonly struct QuantizedPoint3D : IEquatable<QuantizedPoint3D>
        {
            public readonly long QX;
            public readonly long QY;
            public readonly long QZ;

            public QuantizedPoint3D(Point3d pt)
            {
                QX = (long)Math.Round(pt.X * 100000.0);
                QY = (long)Math.Round(pt.Y * 100000.0);
                QZ = (long)Math.Round(pt.Z * 100000.0);
            }

            public bool Equals(QuantizedPoint3D other) => QX == other.QX && QY == other.QY && QZ == other.QZ;
            public override bool Equals(object? obj) => obj is QuantizedPoint3D other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(QX, QY, QZ);
        }

        private readonly struct UndirectedEdgeKey : IEquatable<UndirectedEdgeKey>
        {
            public readonly int U;
            public readonly int V;

            public UndirectedEdgeKey(int a, int b)
            {
                if (a <= b) { U = a; V = b; }
                else { U = b; V = a; }
            }

            public bool Equals(UndirectedEdgeKey other) => U == other.U && V == other.V;
            public override bool Equals(object? obj) => obj is UndirectedEdgeKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(U, V);
        }

        private readonly struct DirectedEdgeKey : IEquatable<DirectedEdgeKey>
        {
            public readonly int From;
            public readonly int To;

            public DirectedEdgeKey(int from, int to)
            {
                From = from;
                To = to;
            }

            public bool Equals(DirectedEdgeKey other) => From == other.From && To == other.To;
            public override bool Equals(object? obj) => obj is DirectedEdgeKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(From, To);
        }

        private sealed class TinMeshData
        {
            public string SurfaceName { get; init; } = string.Empty;
            public List<Point3d> Vertices { get; init; } = new List<Point3d>();
            public List<IndexedTri> Triangles { get; init; } = new List<IndexedTri>();
            public double MinZ { get; init; }
            public double MaxZ { get; init; }
        }

        private sealed class CompiledChunkTemplate
        {
            public Point3d Origin { get; init; }
            public Point3d[] LocalBaseVertices { get; init; } = Array.Empty<Point3d>();
            public List<IndexedTri> LocalTriangles { get; init; } = new List<IndexedTri>();
            public Int32Collection SolidFaceArray { get; init; } = new Int32Collection();
            public Int32Collection SurfaceFaceArray { get; init; } = new Int32Collection();
        }

        private static (double ZTop, double ZBot) ComputeLayerZBounds(
            PavementSolidStackMode stackMode,
            double cumulativeDepth,
            double thickness)
        {
            return stackMode switch
            {
                PavementSolidStackMode.StackDownFromTopSurface => (-cumulativeDepth, -(cumulativeDepth + thickness)),
                PavementSolidStackMode.StackUpFromBottomSurface => (cumulativeDepth + thickness, cumulativeDepth),
                _ => (0.0, -thickness)
            };
        }

        private static TinMeshData ExtractTinSurfaceMeshData(CivSurface tinSurf)
        {
            int estimatedTris = 256;
            try
            {
                int count = (int)tinSurf.GetTinProperties().NumberOfTriangles;
                if (count > 0) estimatedTris = count;
            }
            catch { }

            var vertices = new List<Point3d>(Math.Max(64, estimatedTris / 2));
            var triangles = new List<IndexedTri>(estimatedTris);
            var vertexMap = new Dictionary<QuantizedPoint3D, int>(Math.Max(64, estimatedTris / 2));

            double minZ = double.MaxValue;
            double maxZ = double.MinValue;

            int GetOrAddVertex(Point3d pt)
            {
                var key = new QuantizedPoint3D(pt);
                if (vertexMap.TryGetValue(key, out int idx)) return idx;

                idx = vertices.Count;
                vertexMap[key] = idx;
                vertices.Add(pt);
                if (pt.Z < minZ) minZ = pt.Z;
                if (pt.Z > maxZ) maxZ = pt.Z;
                return idx;
            }

            TinSurfaceTriangleCollection rawTris = tinSurf.GetTriangles(false);
            foreach (TinSurfaceTriangle? tri in rawTris)
            {
                if (tri == null || !tri.IsVisible) continue;

                Point3d p0 = tri.Vertex1.Location;
                Point3d p1 = tri.Vertex2.Location;
                Point3d p2 = tri.Vertex3.Location;

                if (!double.IsFinite(p0.X) || !double.IsFinite(p0.Y) || !double.IsFinite(p0.Z) ||
                    !double.IsFinite(p1.X) || !double.IsFinite(p1.Y) || !double.IsFinite(p1.Z) ||
                    !double.IsFinite(p2.X) || !double.IsFinite(p2.Y) || !double.IsFinite(p2.Z))
                {
                    continue;
                }

                double crossZ = (p1.X - p0.X) * (p2.Y - p0.Y) - (p1.Y - p0.Y) * (p2.X - p0.X);
                if (Math.Abs(crossZ) <= 1e-8)
                {
                    continue;
                }

                int i0 = GetOrAddVertex(p0);
                int i1 = GetOrAddVertex(p1);
                int i2 = GetOrAddVertex(p2);

                if (i0 == i1 || i1 == i2 || i2 == i0)
                {
                    continue;
                }

                // Chuẩn hóa thứ tự đỉnh ngược chiều kim đồng hồ (CCW) trên mặt phẳng XY để pháp tuyến hướng +Z
                if (crossZ < 0.0)
                {
                    (i1, i2) = (i2, i1);
                }

                triangles.Add(new IndexedTri(i0, i1, i2));
            }

            if (vertices.Count == 0)
            {
                minZ = 0.0;
                maxZ = 0.0;
            }

            return new TinMeshData
            {
                SurfaceName = tinSurf.Name,
                Vertices = vertices,
                Triangles = triangles,
                MinZ = minZ,
                MaxZ = maxZ
            };
        }

        private static List<CompiledChunkTemplate> BuildCompiledChunks(
            TinMeshData meshData,
            int maxTrianglesPerChunk,
            bool splitPinchVertices)
        {
            var compiled = new List<CompiledChunkTemplate>();
            if (meshData.Triangles.Count == 0) return compiled;

            var allIndices = new List<int>(meshData.Triangles.Count);
            for (int i = 0; i < meshData.Triangles.Count; i++)
            {
                allIndices.Add(i);
            }

            List<List<int>> components = PartitionEdgeConnectedIndexedComponents(meshData.Triangles, allIndices);
            var boundedChunks = new List<List<int>>(components.Count);

            foreach (List<int> comp in components)
            {
                if (comp.Count <= maxTrianglesPerChunk)
                {
                    boundedChunks.Add(comp);
                }
                else
                {
                    SplitComponentSpatially(meshData, comp, maxTrianglesPerChunk, boundedChunks, depth: 0);
                }
            }

            if (splitPinchVertices)
            {
                var cleanChunks = new List<List<int>>(boundedChunks.Count);
                foreach (List<int> chunk in boundedChunks)
                {
                    SplitPinchVerticesRecursive(meshData, chunk, cleanChunks, depth: 0);
                }
                boundedChunks = cleanChunks;
            }

            foreach (List<int> chunk in boundedChunks)
            {
                if (chunk.Count == 0) continue;
                compiled.Add(CompileChunkTemplate(meshData, chunk));
            }

            return compiled;
        }

        private static List<List<int>> PartitionEdgeConnectedIndexedComponents(
            List<IndexedTri> triangles,
            List<int> subsetIndices)
        {
            var components = new List<List<int>>();
            if (subsetIndices.Count == 0) return components;

            int n = subsetIndices.Count;
            var edgeToLocal = new Dictionary<UndirectedEdgeKey, List<int>>(n * 2);

            void RegisterEdge(int a, int b, int localIdx)
            {
                var key = new UndirectedEdgeKey(a, b);
                if (!edgeToLocal.TryGetValue(key, out var list))
                {
                    list = new List<int>(2);
                    edgeToLocal[key] = list;
                }
                list.Add(localIdx);
            }

            for (int i = 0; i < n; i++)
            {
                IndexedTri t = triangles[subsetIndices[i]];
                RegisterEdge(t.V0, t.V1, i);
                RegisterEdge(t.V1, t.V2, i);
                RegisterEdge(t.V2, t.V0, i);
            }

            var visited = new bool[n];
            var queue = new Queue<int>();

            void EnqueueNeighbors(int a, int b)
            {
                if (!edgeToLocal.TryGetValue(new UndirectedEdgeKey(a, b), out var list)) return;
                foreach (int nb in list)
                {
                    if (!visited[nb])
                    {
                        visited[nb] = true;
                        queue.Enqueue(nb);
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (visited[i]) continue;
                visited[i] = true;
                queue.Enqueue(i);

                var comp = new List<int>();
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    comp.Add(subsetIndices[cur]);
                    IndexedTri t = triangles[subsetIndices[cur]];
                    EnqueueNeighbors(t.V0, t.V1);
                    EnqueueNeighbors(t.V1, t.V2);
                    EnqueueNeighbors(t.V2, t.V0);
                }
                components.Add(comp);
            }

            return components;
        }

        private static void SplitComponentSpatially(
            TinMeshData meshData,
            List<int> comp,
            int maxTrianglesPerChunk,
            List<List<int>> output,
            int depth)
        {
            if (comp.Count <= maxTrianglesPerChunk || depth >= 12)
            {
                output.Add(comp);
                return;
            }

            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            var centroids = new (int TriIdx, double CX, double CY)[comp.Count];

            for (int i = 0; i < comp.Count; i++)
            {
                int triIdx = comp[i];
                IndexedTri t = meshData.Triangles[triIdx];
                Point3d p0 = meshData.Vertices[t.V0];
                Point3d p1 = meshData.Vertices[t.V1];
                Point3d p2 = meshData.Vertices[t.V2];

                double cx = (p0.X + p1.X + p2.X) / 3.0;
                double cy = (p0.Y + p1.Y + p2.Y) / 3.0;
                centroids[i] = (triIdx, cx, cy);

                if (cx < minX) minX = cx;
                if (cx > maxX) maxX = cx;
                if (cy < minY) minY = cy;
                if (cy > maxY) maxY = cy;
            }

            bool sortByX = (maxX - minX) >= (maxY - minY);
            Array.Sort(centroids, (a, b) => sortByX ? a.CX.CompareTo(b.CX) : a.CY.CompareTo(b.CY));

            int numStrips = Math.Max(2, (int)Math.Ceiling((double)comp.Count / maxTrianglesPerChunk));
            int stripSize = (int)Math.Ceiling((double)comp.Count / numStrips);

            for (int offset = 0; offset < centroids.Length; offset += stripSize)
            {
                int count = Math.Min(stripSize, centroids.Length - offset);
                var stripIndices = new List<int>(count);
                for (int k = 0; k < count; k++)
                {
                    stripIndices.Add(centroids[offset + k].TriIdx);
                }

                List<List<int>> subComps = PartitionEdgeConnectedIndexedComponents(meshData.Triangles, stripIndices);
                foreach (List<int> sub in subComps)
                {
                    if (sub.Count <= maxTrianglesPerChunk)
                    {
                        output.Add(sub);
                    }
                    else if (sub.Count < comp.Count)
                    {
                        SplitComponentSpatially(meshData, sub, maxTrianglesPerChunk, output, depth + 1);
                    }
                    else
                    {
                        // Hiếm khi một dải vẫn giữ nguyên kích thước: cắt đều trực tiếp để đảm bảo hội tụ
                        for (int j = 0; j < sub.Count; j += maxTrianglesPerChunk)
                        {
                            output.Add(sub.GetRange(j, Math.Min(maxTrianglesPerChunk, sub.Count - j)));
                        }
                    }
                }
            }
        }

        private static void SplitPinchVerticesRecursive(
            TinMeshData meshData,
            List<int> chunk,
            List<List<int>> output,
            int depth)
        {
            if (chunk.Count <= MinSplitChunkSize || depth >= 8 || !HasPinchVertex(meshData, chunk))
            {
                output.Add(chunk);
                return;
            }

            var (firstHalf, secondHalf) = SplitConnectedChunkInHalf(meshData.Triangles, chunk);
            if (firstHalf.Count == 0 || secondHalf.Count == 0)
            {
                output.Add(chunk);
                return;
            }

            foreach (List<int> sub in PartitionEdgeConnectedIndexedComponents(meshData.Triangles, firstHalf))
            {
                SplitPinchVerticesRecursive(meshData, sub, output, depth + 1);
            }
            foreach (List<int> sub in PartitionEdgeConnectedIndexedComponents(meshData.Triangles, secondHalf))
            {
                SplitPinchVerticesRecursive(meshData, sub, output, depth + 1);
            }
        }

        private static bool HasPinchVertex(TinMeshData meshData, List<int> chunk)
        {
            var directedEdges = new HashSet<DirectedEdgeKey>(chunk.Count * 3);
            foreach (int triIdx in chunk)
            {
                IndexedTri t = meshData.Triangles[triIdx];
                directedEdges.Add(new DirectedEdgeKey(t.V0, t.V1));
                directedEdges.Add(new DirectedEdgeKey(t.V1, t.V2));
                directedEdges.Add(new DirectedEdgeKey(t.V2, t.V0));
            }

            var outBoundaryDegree = new Dictionary<int, int>();
            foreach (DirectedEdgeKey edge in directedEdges)
            {
                if (!directedEdges.Contains(new DirectedEdgeKey(edge.To, edge.From)))
                {
                    outBoundaryDegree.TryGetValue(edge.From, out int deg);
                    if (deg >= 1)
                    {
                        return true;
                    }
                    outBoundaryDegree[edge.From] = deg + 1;
                }
            }

            return false;
        }

        private static (List<int> FirstHalf, List<int> SecondHalf) SplitConnectedChunkInHalf(
            List<IndexedTri> triangles,
            List<int> chunk)
        {
            int n = chunk.Count;
            var edgeToLocal = new Dictionary<UndirectedEdgeKey, List<int>>(n * 2);
            void RegisterEdge(int a, int b, int localIdx)
            {
                var key = new UndirectedEdgeKey(a, b);
                if (!edgeToLocal.TryGetValue(key, out var list))
                {
                    list = new List<int>(2);
                    edgeToLocal[key] = list;
                }
                list.Add(localIdx);
            }

            for (int i = 0; i < n; i++)
            {
                IndexedTri t = triangles[chunk[i]];
                RegisterEdge(t.V0, t.V1, i);
                RegisterEdge(t.V1, t.V2, i);
                RegisterEdge(t.V2, t.V0, i);
            }

            var visited = new bool[n];
            var bfsOrder = new List<int>(n);
            var queue = new Queue<int>();

            void EnqueueNeighbors(int a, int b)
            {
                if (!edgeToLocal.TryGetValue(new UndirectedEdgeKey(a, b), out var list)) return;
                foreach (int nb in list)
                {
                    if (!visited[nb])
                    {
                        visited[nb] = true;
                        queue.Enqueue(nb);
                    }
                }
            }

            for (int start = 0; start < n; start++)
            {
                if (visited[start]) continue;
                visited[start] = true;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    bfsOrder.Add(chunk[cur]);
                    IndexedTri t = triangles[chunk[cur]];
                    EnqueueNeighbors(t.V0, t.V1);
                    EnqueueNeighbors(t.V1, t.V2);
                    EnqueueNeighbors(t.V2, t.V0);
                }
            }

            int mid = bfsOrder.Count / 2;
            return (bfsOrder.GetRange(0, mid), bfsOrder.GetRange(mid, bfsOrder.Count - mid));
        }

        private static CompiledChunkTemplate CompileChunkTemplate(TinMeshData meshData, List<int> chunkIndices)
        {
            var globalToLocal = new Dictionary<int, int>(chunkIndices.Count);
            var globalVertIndices = new List<int>(chunkIndices.Count);
            var localTriangles = new List<IndexedTri>(chunkIndices.Count);

            int GetLocalIndex(int globalVertIdx)
            {
                if (globalToLocal.TryGetValue(globalVertIdx, out int localIdx)) return localIdx;
                localIdx = globalVertIndices.Count;
                globalToLocal[globalVertIdx] = localIdx;
                globalVertIndices.Add(globalVertIdx);
                return localIdx;
            }

            double sumX = 0.0, sumY = 0.0, sumZ = 0.0;
            for (int i = 0; i < chunkIndices.Count; i++)
            {
                IndexedTri g = meshData.Triangles[chunkIndices[i]];
                int l0 = GetLocalIndex(g.V0);
                int l1 = GetLocalIndex(g.V1);
                int l2 = GetLocalIndex(g.V2);
                localTriangles.Add(new IndexedTri(l0, l1, l2));
            }

            int vCount = globalVertIndices.Count;
            for (int i = 0; i < vCount; i++)
            {
                Point3d pt = meshData.Vertices[globalVertIndices[i]];
                sumX += pt.X;
                sumY += pt.Y;
                sumZ += pt.Z;
            }

            Point3d origin = vCount > 0
                ? new Point3d(sumX / vCount, sumY / vCount, sumZ / vCount)
                : Point3d.Origin;

            var localBaseVertices = new Point3d[vCount];
            for (int i = 0; i < vCount; i++)
            {
                Point3d pt = meshData.Vertices[globalVertIndices[i]];
                localBaseVertices[i] = new Point3d(pt.X - origin.X, pt.Y - origin.Y, pt.Z - origin.Z);
            }

            return BuildCompiledTemplateFromLocal(origin, localBaseVertices, localTriangles);
        }

        private static CompiledChunkTemplate BuildCompiledTemplateFromLocal(
            Point3d origin,
            Point3d[] localBaseVertices,
            List<IndexedTri> localTriangles)
        {
            int vCount = localBaseVertices.Length;
            int tCount = localTriangles.Count;

            var surfaceFaceArray = new Int32Collection();
            var solidFaceArray = new Int32Collection();
            var directedEdges = new HashSet<DirectedEdgeKey>(tCount * 3);

            // 1. Mặt trên (+Z) cho cả Surface và Solid
            for (int i = 0; i < tCount; i++)
            {
                IndexedTri t = localTriangles[i];
                surfaceFaceArray.Add(3);
                surfaceFaceArray.Add(t.V0);
                surfaceFaceArray.Add(t.V1);
                surfaceFaceArray.Add(t.V2);

                solidFaceArray.Add(3);
                solidFaceArray.Add(t.V0);
                solidFaceArray.Add(t.V1);
                solidFaceArray.Add(t.V2);

                directedEdges.Add(new DirectedEdgeKey(t.V0, t.V1));
                directedEdges.Add(new DirectedEdgeKey(t.V1, t.V2));
                directedEdges.Add(new DirectedEdgeKey(t.V2, t.V0));
            }

            // 2. Mặt dưới (-Z) cho Solid
            for (int i = 0; i < tCount; i++)
            {
                IndexedTri t = localTriangles[i];
                solidFaceArray.Add(3);
                solidFaceArray.Add(vCount + t.V0);
                solidFaceArray.Add(vCount + t.V2);
                solidFaceArray.Add(vCount + t.V1);
            }

            // 3. Các mặt thành bên (tứ giác hướng ra ngoài) cho mọi cạnh biên không có cạnh đối
            foreach (DirectedEdgeKey edge in directedEdges)
            {
                if (!directedEdges.Contains(new DirectedEdgeKey(edge.To, edge.From)))
                {
                    solidFaceArray.Add(4);
                    solidFaceArray.Add(edge.From);
                    solidFaceArray.Add(vCount + edge.From);
                    solidFaceArray.Add(vCount + edge.To);
                    solidFaceArray.Add(edge.To);
                }
            }

            return new CompiledChunkTemplate
            {
                Origin = origin,
                LocalBaseVertices = localBaseVertices,
                LocalTriangles = localTriangles,
                SolidFaceArray = solidFaceArray,
                SurfaceFaceArray = surfaceFaceArray
            };
        }

        private static CompiledChunkTemplate BuildSubTemplateFromLocalSlice(
            CompiledChunkTemplate parent,
            int startIndex,
            int count)
        {
            var parentToSub = new Dictionary<int, int>(count * 2);
            var subVertices = new List<Point3d>(count * 2);
            var subTriangles = new List<IndexedTri>(count);

            int MapVertex(int parentIdx)
            {
                if (parentToSub.TryGetValue(parentIdx, out int subIdx)) return subIdx;
                subIdx = subVertices.Count;
                parentToSub[parentIdx] = subIdx;
                subVertices.Add(parent.LocalBaseVertices[parentIdx]);
                return subIdx;
            }

            for (int i = 0; i < count; i++)
            {
                IndexedTri t = parent.LocalTriangles[startIndex + i];
                subTriangles.Add(new IndexedTri(MapVertex(t.V0), MapVertex(t.V1), MapVertex(t.V2)));
            }

            return BuildCompiledTemplateFromLocal(parent.Origin, subVertices.ToArray(), subTriangles);
        }

        private static List<ObjectId> CreateSolidsFromChunkTemplates(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            List<CompiledChunkTemplate> chunks,
            ObjectId layerId,
            double zTop,
            double zBot,
            Action<int, int>? chunkProgress = null)
        {
            var createdIds = new List<ObjectId>(chunks.Count);
            if (chunks.Count == 0 || zTop <= zBot + 1e-6) return createdIds;

            for (int i = 0; i < chunks.Count; i++)
            {
                AppendSolidFromTemplateWithFallback(db, tr, modelSpace, chunks[i], layerId, zTop, zBot, createdIds);
                chunkProgress?.Invoke(i + 1, chunks.Count);
            }

            return createdIds;
        }

        private static void AppendSolidFromTemplateWithFallback(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            CompiledChunkTemplate chunk,
            ObjectId layerId,
            double zTop,
            double zBot,
            List<ObjectId> createdIds)
        {
            if (chunk.LocalTriangles.Count == 0) return;

            if (TryCreateSolidFromTemplate(db, tr, modelSpace, chunk, layerId, zTop, zBot, out ObjectId solidId))
            {
                createdIds.Add(solidId);
                return;
            }

            if (chunk.LocalTriangles.Count > 1)
            {
                int mid = chunk.LocalTriangles.Count / 2;
                CompiledChunkTemplate left = BuildSubTemplateFromLocalSlice(chunk, 0, mid);
                CompiledChunkTemplate right = BuildSubTemplateFromLocalSlice(chunk, mid, chunk.LocalTriangles.Count - mid);
                AppendSolidFromTemplateWithFallback(db, tr, modelSpace, left, layerId, zTop, zBot, createdIds);
                AppendSolidFromTemplateWithFallback(db, tr, modelSpace, right, layerId, zTop, zBot, createdIds);
                return;
            }

            if (TryCreateSingleTrianglePrismSolid(db, tr, modelSpace, chunk, layerId, zTop, zBot, out ObjectId prismId))
            {
                createdIds.Add(prismId);
            }
        }

        private static bool TryCreateSolidFromTemplate(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            CompiledChunkTemplate chunk,
            ObjectId layerId,
            double zTop,
            double zBot,
            out ObjectId solidId)
        {
            solidId = ObjectId.Null;
            if (chunk.SolidFaceArray.Count == 0 || chunk.LocalBaseVertices.Length < 3) return false;

            int vCount = chunk.LocalBaseVertices.Length;
            var vertices = new Point3dCollection();
            for (int i = 0; i < vCount; i++)
            {
                Point3d p = chunk.LocalBaseVertices[i];
                vertices.Add(new Point3d(p.X, p.Y, p.Z + zTop));
            }
            for (int i = 0; i < vCount; i++)
            {
                Point3d p = chunk.LocalBaseVertices[i];
                vertices.Add(new Point3d(p.X, p.Y, p.Z + zBot));
            }

            Solid3d? solid = null;
            try
            {
                using SubDMesh mesh = new SubDMesh();
                mesh.SetSubDMesh(vertices, chunk.SolidFaceArray, 0);
                solid = mesh.ConvertToSolid(false, false);
                if (solid == null) return false;

                solid.TransformBy(Matrix3d.Displacement(chunk.Origin.GetAsVector()));
                solid.SetDatabaseDefaults(db);
                solid.LayerId = layerId;
                solid.ColorIndex = 256;

                solidId = modelSpace.AppendEntity(solid);
                tr.AddNewlyCreatedDBObject(solid, true);
                solid = null;
                return true;
            }
            catch
            {
                solid?.Dispose();
                return false;
            }
        }

        private static bool TryCreateSingleTrianglePrismSolid(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            CompiledChunkTemplate chunk,
            ObjectId layerId,
            double zTop,
            double zBot,
            out ObjectId solidId)
        {
            solidId = ObjectId.Null;
            if (chunk.LocalTriangles.Count == 0) return false;

            IndexedTri t = chunk.LocalTriangles[0];
            Point3d orig = chunk.Origin;
            Point3d a = chunk.LocalBaseVertices[t.V0] + orig.GetAsVector() + new Vector3d(0, 0, zTop);
            Point3d b = chunk.LocalBaseVertices[t.V1] + orig.GetAsVector() + new Vector3d(0, 0, zTop);
            Point3d c = chunk.LocalBaseVertices[t.V2] + orig.GetAsVector() + new Vector3d(0, 0, zTop);

            Solid3d? solid = null;
            try
            {
                using var curves = new DBObjectCollection();
                using var l1 = new Line(a, b);
                using var l2 = new Line(b, c);
                using var l3 = new Line(c, a);
                curves.Add(l1);
                curves.Add(l2);
                curves.Add(l3);

                using DBObjectCollection regions = CadRegion.CreateFromCurves(curves);
                if (regions == null || regions.Count == 0) return false;

                try
                {
                    if (regions[0] is not CadRegion reg) return false;
                    solid = new Solid3d();
                    using var sweepOpts = new SweepOptions();
                    solid.CreateExtrudedSolid(reg, new Vector3d(0, 0, zBot - zTop), sweepOpts);
                    solid.SetDatabaseDefaults(db);
                    solid.LayerId = layerId;
                    solid.ColorIndex = 256;

                    solidId = modelSpace.AppendEntity(solid);
                    tr.AddNewlyCreatedDBObject(solid, true);
                    solid = null;
                    return true;
                }
                finally
                {
                    foreach (CadDBObject obj in regions)
                    {
                        obj?.Dispose();
                    }
                }
            }
            catch
            {
                solid?.Dispose();
                return false;
            }
        }

        private static List<ObjectId> CloneSolidLayerWithZOffset(
            Transaction tr,
            BlockTableRecord modelSpace,
            List<ObjectId> sourceSolidIds,
            ObjectId targetLayerId,
            double deltaZ)
        {
            var clonedIds = new List<ObjectId>(sourceSolidIds.Count);
            bool needShift = Math.Abs(deltaZ) > 1e-6;
            Matrix3d disp = needShift ? Matrix3d.Displacement(new Vector3d(0, 0, deltaZ)) : Matrix3d.Identity;

            foreach (ObjectId srcId in sourceSolidIds)
            {
                if (srcId.IsNull || !srcId.IsValid || srcId.IsErased) continue;
                if (tr.GetObject(srcId, OpenMode.ForRead) is not CadEntity srcEnt) continue;

                CadEntity? cloned = null;
                try
                {
                    cloned = srcEnt.Clone() as CadEntity;
                    if (cloned == null) continue;

                    if (needShift)
                    {
                        cloned.TransformBy(disp);
                    }
                    cloned.LayerId = targetLayerId;
                    cloned.ColorIndex = 256;

                    ObjectId newId = modelSpace.AppendEntity(cloned);
                    tr.AddNewlyCreatedDBObject(cloned, true);
                    cloned = null;
                    clonedIds.Add(newId);
                }
                catch
                {
                    cloned?.Dispose();
                }
            }

            return clonedIds;
        }

        private static List<ObjectId> CreateSurfacesFromChunkTemplates(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            List<CompiledChunkTemplate> chunks,
            ObjectId layerId,
            double zOffset)
        {
            var createdIds = new List<ObjectId>(chunks.Count);
            if (chunks.Count == 0) return createdIds;

            foreach (CompiledChunkTemplate chunk in chunks)
            {
                AppendSurfaceFromTemplateWithFallback(db, tr, modelSpace, chunk, layerId, zOffset, createdIds);
            }

            return createdIds;
        }

        private static void AppendSurfaceFromTemplateWithFallback(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            CompiledChunkTemplate chunk,
            ObjectId layerId,
            double zOffset,
            List<ObjectId> createdIds)
        {
            if (chunk.LocalTriangles.Count == 0) return;

            if (TryCreateSurfaceFromTemplate(db, tr, modelSpace, chunk, layerId, zOffset, out ObjectId surfId))
            {
                createdIds.Add(surfId);
                return;
            }

            if (chunk.LocalTriangles.Count > 1)
            {
                int mid = chunk.LocalTriangles.Count / 2;
                CompiledChunkTemplate left = BuildSubTemplateFromLocalSlice(chunk, 0, mid);
                CompiledChunkTemplate right = BuildSubTemplateFromLocalSlice(chunk, mid, chunk.LocalTriangles.Count - mid);
                AppendSurfaceFromTemplateWithFallback(db, tr, modelSpace, left, layerId, zOffset, createdIds);
                AppendSurfaceFromTemplateWithFallback(db, tr, modelSpace, right, layerId, zOffset, createdIds);
                return;
            }

            IndexedTri t = chunk.LocalTriangles[0];
            Vector3d shift = chunk.Origin.GetAsVector() + new Vector3d(0, 0, zOffset);
            var singleTri = new TinTri(
                chunk.LocalBaseVertices[t.V0] + shift,
                chunk.LocalBaseVertices[t.V1] + shift,
                chunk.LocalBaseVertices[t.V2] + shift);

            if (TryCreateSurfaceFromSingleFace(db, tr, modelSpace, singleTri, layerId, out ObjectId faceSurfId))
            {
                createdIds.Add(faceSurfId);
            }
        }

        private static bool TryCreateSurfaceFromTemplate(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            CompiledChunkTemplate chunk,
            ObjectId layerId,
            double zOffset,
            out ObjectId surfaceId)
        {
            surfaceId = ObjectId.Null;
            if (chunk.SurfaceFaceArray.Count == 0 || chunk.LocalBaseVertices.Length < 3) return false;

            int vCount = chunk.LocalBaseVertices.Length;
            var vertices = new Point3dCollection();
            for (int i = 0; i < vCount; i++)
            {
                Point3d p = chunk.LocalBaseVertices[i];
                vertices.Add(new Point3d(p.X, p.Y, p.Z + zOffset));
            }

            AcadSurface? surf = null;
            try
            {
                using SubDMesh mesh = new SubDMesh();
                mesh.SetSubDMesh(vertices, chunk.SurfaceFaceArray, 0);
                surf = mesh.ConvertToSurface(false, false);
                if (surf == null) return false;

                surf.TransformBy(Matrix3d.Displacement(chunk.Origin.GetAsVector()));
                surf.SetDatabaseDefaults(db);
                surf.LayerId = layerId;
                surf.ColorIndex = 256;

                surfaceId = modelSpace.AppendEntity(surf);
                tr.AddNewlyCreatedDBObject(surf, true);
                surf = null;
                return true;
            }
            catch
            {
                surf?.Dispose();
                return false;
            }
        }

        private static bool TryCreateSurfaceFromSingleFace(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            TinTri tri,
            ObjectId layerId,
            out ObjectId surfaceId)
        {
            surfaceId = ObjectId.Null;
            AcadSurface? surf = null;
            try
            {
                using Face face = new Face(tri.P0, tri.P1, tri.P2, true, true, true, true);
                surf = AcadSurface.CreateFrom(face);
                if (surf == null) return false;

                surf.SetDatabaseDefaults(db);
                surf.LayerId = layerId;
                surf.ColorIndex = 256;

                surfaceId = modelSpace.AppendEntity(surf);
                tr.AddNewlyCreatedDBObject(surf, true);
                surf = null;
                return true;
            }
            catch
            {
                surf?.Dispose();
                return false;
            }
        }
    }
}
