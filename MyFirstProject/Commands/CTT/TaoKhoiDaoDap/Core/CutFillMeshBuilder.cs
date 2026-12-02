using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core
{
    /// <summary>
    /// Chia mảnh vùng Đào/Đắp lớn, tách đỉnh kẹp (pinch vertex), tạo đa diện kín 2-manifold
    /// quanh gốc cục bộ (hỗ trợ tọa độ VN-2000 lớn) và kiểm chứng tô-pô kín.
    /// </summary>
    public static partial class CutFillMeshBuilder
    {
        public const double ZeroHeightEps = 1e-4;
        public const double InteriorMinHeight = 2e-4;

        private readonly struct UndirectedEdge : IEquatable<UndirectedEdge>
        {
            public readonly int U;
            public readonly int V;

            public UndirectedEdge(int a, int b)
            {
                if (a <= b) { U = a; V = b; }
                else { U = b; V = a; }
            }

            public bool Equals(UndirectedEdge other) => U == other.U && V == other.V;
            public override bool Equals(object? obj) => obj is UndirectedEdge other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(U, V);
        }

        private readonly struct DirectedEdge : IEquatable<DirectedEdge>
        {
            public readonly int From;
            public readonly int To;

            public DirectedEdge(int from, int to)
            {
                From = from;
                To = to;
            }

            public bool Equals(DirectedEdge other) => From == other.From && To == other.To;
            public override bool Equals(object? obj) => obj is DirectedEdge other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(From, To);
        }

        public static List<PolyhedronChunk> BuildChunks(
            CutFillZoneMesh zone,
            int zoneIndex,
            int maxTrianglesPerChunk = 600,
            bool preventZeroPinch = false,
            double minEdgeThickness = 0.001,
            bool resolvePinchByVertexSplit = true)
        {
            var chunks = new List<PolyhedronChunk>();
            if (zone.Triangles.Count == 0) return chunks;

            maxTrianglesPerChunk = Math.Max(1, maxTrianglesPerChunk);

            var workVerts = new List<PrismVertex>(zone.Vertices);
            var workTris = new List<PrismTri>(zone.Triangles);
            if (resolvePinchByVertexSplit)
            {
                ResolvePinchVerticesInPlace(workVerts, workTris);
            }

            var allIndices = new List<int>(workTris.Count);
            for (int i = 0; i < workTris.Count; i++) allIndices.Add(i);

            List<List<int>> components = PartitionEdgeConnected(workVerts, workTris, allIndices);
            var bounded = new List<List<int>>(components.Count);

            foreach (List<int> comp in components)
            {
                if (comp.Count <= maxTrianglesPerChunk)
                {
                    bounded.Add(comp);
                }
                else
                {
                    SplitSpatially(workVerts, workTris, comp, maxTrianglesPerChunk, bounded, depth: 0);
                }
            }

            var manifoldChunks = new List<List<int>>(bounded.Count);
            foreach (List<int> chunk in bounded)
            {
                SplitPinchVerticesRecursive(workVerts, workTris, chunk, manifoldChunks, depth: 0);
            }

            manifoldChunks = CoalesceSmallAdjacentChunks(
                workVerts, workTris, manifoldChunks, maxTrianglesPerChunk);

            foreach (List<int> triList in manifoldChunks)
            {
                if (triList.Count == 0) continue;
                chunks.Add(CompileChunk(
                    workVerts, workTris, triList, zone.IsCut, zoneIndex,
                    preventZeroPinch, minEdgeThickness));
            }

            return chunks;
        }

        public static PolyhedronChunk CompileNonPinched(PolyhedronChunk chunk, double minEdgeThickness = 0.001)
        {
            var all = new List<int>(chunk.SourceTriangles.Count);
            for (int i = 0; i < chunk.SourceTriangles.Count; i++) all.Add(i);

            return CompileChunk(
                chunk.SourceVertices,
                chunk.SourceTriangles,
                all,
                chunk.IsCut,
                chunk.ZoneIndex,
                preventZeroPinch: true,
                minEdgeThickness: minEdgeThickness);
        }

        public static List<PolyhedronChunk> SplitChunkIntoSubChunks(
            PolyhedronChunk chunk,
            bool preventZeroPinch = false,
            double minEdgeThickness = 0.001)
        {
            var result = new List<PolyhedronChunk>();
            int triCount = chunk.SourceTriangles.Count;
            if (triCount <= 1) return result;

            var all = new List<int>(triCount);
            for (int i = 0; i < triCount; i++) all.Add(i);

            var (firstHalf, secondHalf) = SplitConnectedInHalf(chunk.SourceVertices, chunk.SourceTriangles, all);
            if (firstHalf.Count == 0 || secondHalf.Count == 0)
            {
                int mid = Math.Max(1, triCount / 2);
                firstHalf = all.GetRange(0, mid);
                secondHalf = all.GetRange(mid, triCount - mid);
            }

            var subGroups = new List<List<int>>();
            foreach (List<int> comp in PartitionEdgeConnected(chunk.SourceVertices, chunk.SourceTriangles, firstHalf))
            {
                SplitPinchVerticesRecursive(chunk.SourceVertices, chunk.SourceTriangles, comp, subGroups, depth: 0);
            }
            foreach (List<int> comp in PartitionEdgeConnected(chunk.SourceVertices, chunk.SourceTriangles, secondHalf))
            {
                SplitPinchVerticesRecursive(chunk.SourceVertices, chunk.SourceTriangles, comp, subGroups, depth: 0);
            }

            foreach (List<int> triList in subGroups)
            {
                if (triList.Count == 0) continue;
                result.Add(CompileChunk(
                    chunk.SourceVertices, chunk.SourceTriangles, triList, chunk.IsCut, chunk.ZoneIndex,
                    preventZeroPinch, minEdgeThickness));
            }
            return result;
        }

        public static ManifoldValidationResult ValidateClosedManifold(PolyhedronChunk chunk)
        {
            int[] stream = chunk.FaceStream;
            Pt3[] verts = chunk.LocalVertices;
            if (stream.Length == 0 || verts.Length < 4)
            {
                return new ManifoldValidationResult { IsValid = false, Error = "Chunk rỗng hoặc thiếu đỉnh." };
            }

            var halfEdges = new HashSet<DirectedEdge>();
            double signedVolume6 = 0.0;
            int idx = 0;

            while (idx < stream.Length)
            {
                int count = stream[idx++];
                if (count < 3 || idx + count > stream.Length)
                {
                    return new ManifoldValidationResult { IsValid = false, Error = $"Số đỉnh mặt không hợp lệ: {count}." };
                }

                var f = new int[count];
                for (int k = 0; k < count; k++)
                {
                    int v = stream[idx++];
                    if (v < 0 || v >= verts.Length)
                    {
                        return new ManifoldValidationResult { IsValid = false, Error = $"Chỉ số đỉnh ngoài phạm vi: {v}." };
                    }
                    for (int p = 0; p < k; p++)
                    {
                        if (f[p] == v)
                        {
                            return new ManifoldValidationResult { IsValid = false, Error = "Mặt chứa đỉnh trùng lặp." };
                        }
                    }
                    f[k] = v;
                }

                for (int k = 0; k < count; k++)
                {
                    var edge = new DirectedEdge(f[k], f[(k + 1) % count]);
                    if (!halfEdges.Add(edge))
                    {
                        return new ManifoldValidationResult
                        {
                            IsValid = false,
                            Error = $"Nửa cạnh ({edge.From} -> {edge.To}) xuất hiện nhiều lần (non-manifold)."
                        };
                    }
                }

                for (int k = 1; k + 1 < count; k++)
                {
                    signedVolume6 += SignedTetraVolume6(verts[f[0]], verts[f[k]], verts[f[k + 1]]);
                }
            }

            int unpaired = 0;
            foreach (DirectedEdge e in halfEdges)
            {
                if (!halfEdges.Contains(new DirectedEdge(e.To, e.From)))
                {
                    unpaired++;
                }
            }

            if (unpaired > 0)
            {
                return new ManifoldValidationResult
                {
                    IsValid = false,
                    Error = $"Đa diện chưa kín: còn {unpaired} nửa cạnh biên chưa ghép đối.",
                    SignedVolume = signedVolume6 / 6.0,
                    BoundaryHalfEdgeErrors = unpaired
                };
            }

            double vol = signedVolume6 / 6.0;
            if (vol <= 1e-12)
            {
                return new ManifoldValidationResult
                {
                    IsValid = false,
                    Error = $"Thể tích có dấu không dương ({vol:E3}).",
                    SignedVolume = vol
                };
            }

            return new ManifoldValidationResult
            {
                IsValid = true,
                SignedVolume = vol,
                BoundaryHalfEdgeErrors = 0
            };
        }

        private static double SignedTetraVolume6(Pt3 a, Pt3 b, Pt3 c)
        {
            double cx = b.Y * c.Z - b.Z * c.Y;
            double cy = b.Z * c.X - b.X * c.Z;
            double cz = b.X * c.Y - b.Y * c.X;
            return a.X * cx + a.Y * cy + a.Z * cz;
        }

        private static bool IsConnectableEdge(List<PrismVertex> vertices, int a, int b) =>
            vertices[a].Height > ZeroHeightEps || vertices[b].Height > ZeroHeightEps;

        private static List<List<int>> PartitionEdgeConnected(
            List<PrismVertex> vertices,
            List<PrismTri> triangles,
            List<int> subsetIndices)
        {
            var components = new List<List<int>>();
            if (subsetIndices.Count == 0) return components;

            int n = subsetIndices.Count;
            var edgeToLocal = new Dictionary<UndirectedEdge, List<int>>(n * 2);

            void Register(int a, int b, int localIdx)
            {
                if (!IsConnectableEdge(vertices, a, b)) return;
                var key = new UndirectedEdge(a, b);
                if (!edgeToLocal.TryGetValue(key, out var list))
                {
                    list = new List<int>(2);
                    edgeToLocal[key] = list;
                }
                list.Add(localIdx);
            }

            for (int i = 0; i < n; i++)
            {
                PrismTri t = triangles[subsetIndices[i]];
                Register(t.V0, t.V1, i);
                Register(t.V1, t.V2, i);
                Register(t.V2, t.V0, i);
            }

            var visited = new bool[n];
            var queue = new Queue<int>();

            void EnqueueNeighbors(int a, int b)
            {
                if (!IsConnectableEdge(vertices, a, b)) return;
                if (!edgeToLocal.TryGetValue(new UndirectedEdge(a, b), out var list)) return;
                for (int i = 0; i < list.Count; i++)
                {
                    int nb = list[i];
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
                    PrismTri t = triangles[subsetIndices[cur]];
                    EnqueueNeighbors(t.V0, t.V1);
                    EnqueueNeighbors(t.V1, t.V2);
                    EnqueueNeighbors(t.V2, t.V0);
                }
                components.Add(comp);
            }

            return components;
        }

        private static void SplitSpatially(
            List<PrismVertex> vertices,
            List<PrismTri> triangles,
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
                PrismTri t = triangles[triIdx];
                PrismVertex p0 = vertices[t.V0];
                PrismVertex p1 = vertices[t.V1];
                PrismVertex p2 = vertices[t.V2];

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
                var strip = new List<int>(count);
                for (int k = 0; k < count; k++) strip.Add(centroids[offset + k].TriIdx);

                List<List<int>> subComps = PartitionEdgeConnected(vertices, triangles, strip);
                foreach (List<int> sub in subComps)
                {
                    if (sub.Count <= maxTrianglesPerChunk)
                    {
                        output.Add(sub);
                    }
                    else if (sub.Count < comp.Count)
                    {
                        SplitSpatially(vertices, triangles, sub, maxTrianglesPerChunk, output, depth + 1);
                    }
                    else
                    {
                        for (int j = 0; j < sub.Count; j += maxTrianglesPerChunk)
                        {
                            output.Add(sub.GetRange(j, Math.Min(maxTrianglesPerChunk, sub.Count - j)));
                        }
                    }
                }
            }
        }

        private static void SplitPinchVerticesRecursive(
            List<PrismVertex> vertices,
            List<PrismTri> triangles,
            List<int> chunk,
            List<List<int>> output,
            int depth)
        {
            if (chunk.Count <= 1 || depth >= 16 || !HasPinchVertex(triangles, chunk))
            {
                output.Add(chunk);
                return;
            }

            var (firstHalf, secondHalf) = SplitConnectedInHalf(vertices, triangles, chunk);
            if (firstHalf.Count == 0 || secondHalf.Count == 0)
            {
                output.Add(chunk);
                return;
            }

            foreach (List<int> sub in PartitionEdgeConnected(vertices, triangles, firstHalf))
            {
                SplitPinchVerticesRecursive(vertices, triangles, sub, output, depth + 1);
            }
            foreach (List<int> sub in PartitionEdgeConnected(vertices, triangles, secondHalf))
            {
                SplitPinchVerticesRecursive(vertices, triangles, sub, output, depth + 1);
            }
        }

        private static bool HasPinchVertex(List<PrismTri> triangles, List<int> chunk)
        {
            var directedEdges = new HashSet<DirectedEdge>(chunk.Count * 3);
            for (int i = 0; i < chunk.Count; i++)
            {
                PrismTri t = triangles[chunk[i]];
                directedEdges.Add(new DirectedEdge(t.V0, t.V1));
                directedEdges.Add(new DirectedEdge(t.V1, t.V2));
                directedEdges.Add(new DirectedEdge(t.V2, t.V0));
            }

            var outDegree = new Dictionary<int, int>();
            foreach (DirectedEdge e in directedEdges)
            {
                if (!directedEdges.Contains(new DirectedEdge(e.To, e.From)))
                {
                    outDegree.TryGetValue(e.From, out int deg);
                    if (deg >= 1) return true;
                    outDegree[e.From] = deg + 1;
                }
            }
            return false;
        }

        private static (List<int> FirstHalf, List<int> SecondHalf) SplitConnectedInHalf(
            List<PrismVertex> vertices,
            List<PrismTri> triangles,
            List<int> chunk)
        {
            int n = chunk.Count;
            var edgeToLocal = new Dictionary<UndirectedEdge, List<int>>(n * 2);

            void Register(int a, int b, int localIdx)
            {
                if (!IsConnectableEdge(vertices, a, b)) return;
                var key = new UndirectedEdge(a, b);
                if (!edgeToLocal.TryGetValue(key, out var list))
                {
                    list = new List<int>(2);
                    edgeToLocal[key] = list;
                }
                list.Add(localIdx);
            }

            for (int i = 0; i < n; i++)
            {
                PrismTri t = triangles[chunk[i]];
                Register(t.V0, t.V1, i);
                Register(t.V1, t.V2, i);
                Register(t.V2, t.V0, i);
            }

            var visited = new bool[n];
            var order = new List<int>(n);
            var queue = new Queue<int>();

            void EnqueueNeighbors(int a, int b)
            {
                if (!IsConnectableEdge(vertices, a, b)) return;
                if (!edgeToLocal.TryGetValue(new UndirectedEdge(a, b), out var list)) return;
                for (int i = 0; i < list.Count; i++)
                {
                    int nb = list[i];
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
                    order.Add(chunk[cur]);
                    PrismTri t = triangles[chunk[cur]];
                    EnqueueNeighbors(t.V0, t.V1);
                    EnqueueNeighbors(t.V1, t.V2);
                    EnqueueNeighbors(t.V2, t.V0);
                }
            }

            int mid = order.Count / 2;
            return (order.GetRange(0, mid), order.GetRange(mid, order.Count - mid));
        }

        private static PolyhedronChunk CompileChunk(
            List<PrismVertex> globalVertices,
            List<PrismTri> globalTriangles,
            List<int> triIndices,
            bool isCut,
            int zoneIndex,
            bool preventZeroPinch = false,
            double minEdgeThickness = 0.001)
        {
            var globalToLocal = new Dictionary<int, int>(triIndices.Count);
            var srcVertices = new List<PrismVertex>(triIndices.Count);
            var srcTriangles = new List<PrismTri>(triIndices.Count);

            int Map(int g)
            {
                if (globalToLocal.TryGetValue(g, out int l)) return l;
                l = srcVertices.Count;
                globalToLocal[g] = l;
                srcVertices.Add(globalVertices[g]);
                return l;
            }

            double analyticalVol = 0.0;
            for (int i = 0; i < triIndices.Count; i++)
            {
                PrismTri g = globalTriangles[triIndices[i]];
                int l0 = Map(g.V0);
                int l1 = Map(g.V1);
                int l2 = Map(g.V2);
                srcTriangles.Add(new PrismTri(l0, l1, l2));

                PrismVertex a = srcVertices[l0];
                PrismVertex b = srcVertices[l1];
                PrismVertex c = srcVertices[l2];
                double area2d = 0.5 * Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
                analyticalVol += area2d * ((a.Height + b.Height + c.Height) / 3.0);
            }

            int vCount = srcVertices.Count;
            double sumX = 0.0, sumY = 0.0, sumZ = 0.0;
            for (int i = 0; i < vCount; i++)
            {
                sumX += srcVertices[i].X;
                sumY += srcVertices[i].Y;
                sumZ += 0.5 * (srcVertices[i].ZTop + srcVertices[i].ZBot);
            }
            Pt3 origin = vCount > 0 ? new Pt3(sumX / vCount, sumY / vCount, sumZ / vCount) : new Pt3(0, 0, 0);

            var directedEdges = new HashSet<DirectedEdge>(srcTriangles.Count * 3);
            for (int i = 0; i < srcTriangles.Count; i++)
            {
                PrismTri t = srcTriangles[i];
                directedEdges.Add(new DirectedEdge(t.V0, t.V1));
                directedEdges.Add(new DirectedEdge(t.V1, t.V2));
                directedEdges.Add(new DirectedEdge(t.V2, t.V0));
            }

            var boundaryEdges = new List<DirectedEdge>();
            var isBoundaryVertex = new bool[vCount];
            var forceSplitZero = new bool[vCount];
            foreach (DirectedEdge edge in directedEdges)
            {
                if (!directedEdges.Contains(new DirectedEdge(edge.To, edge.From)))
                {
                    boundaryEdges.Add(edge);
                    isBoundaryVertex[edge.From] = true;
                    isBoundaryVertex[edge.To] = true;
                }
                else if (srcVertices[edge.From].Height <= ZeroHeightEps &&
                         srcVertices[edge.To].Height <= ZeroHeightEps)
                {
                    // Cạnh nội bộ có cả 2 đỉnh cao độ 0: tách nhẹ để không tạo cạnh non-manifold 4 mặt.
                    forceSplitZero[edge.From] = true;
                    forceSplitZero[edge.To] = true;
                }
            }

            var localVerts = new List<Pt3>(vCount * 2);
            var topIdx = new int[vCount];
            var botIdx = new int[vCount];
            var isPinchedZero = new bool[vCount];

            for (int i = 0; i < vCount; i++)
            {
                PrismVertex pv = srcVertices[i];
                double lx = pv.X - origin.X;
                double ly = pv.Y - origin.Y;
                double zTop = pv.ZTop;
                double zBot = pv.ZBot;

                if (preventZeroPinch)
                {
                    if (pv.Height < minEdgeThickness)
                    {
                        double zMid = 0.5 * (zTop + zBot);
                        zTop = zMid + 0.5 * minEdgeThickness;
                        zBot = zMid - 0.5 * minEdgeThickness;
                    }
                }
                else if (pv.Height <= ZeroHeightEps)
                {
                    double zMid = 0.5 * (zTop + zBot);
                    if (isBoundaryVertex[i] && !forceSplitZero[i])
                    {
                        int idx = localVerts.Count;
                        localVerts.Add(new Pt3(lx, ly, zMid - origin.Z));
                        topIdx[i] = idx;
                        botIdx[i] = idx;
                        isPinchedZero[i] = true;
                        continue;
                    }

                    zTop = zMid + 0.5 * InteriorMinHeight;
                    zBot = zMid - 0.5 * InteriorMinHeight;
                }

                topIdx[i] = localVerts.Count;
                localVerts.Add(new Pt3(lx, ly, zTop - origin.Z));
                botIdx[i] = localVerts.Count;
                localVerts.Add(new Pt3(lx, ly, zBot - origin.Z));
            }

            var faces = new List<int>(srcTriangles.Count * 8 + boundaryEdges.Count * 8);

            for (int i = 0; i < srcTriangles.Count; i++)
            {
                PrismTri t = srcTriangles[i];
                faces.Add(3);
                faces.Add(topIdx[t.V0]);
                faces.Add(topIdx[t.V1]);
                faces.Add(topIdx[t.V2]);
            }

            for (int i = 0; i < srcTriangles.Count; i++)
            {
                PrismTri t = srcTriangles[i];
                faces.Add(3);
                faces.Add(botIdx[t.V0]);
                faces.Add(botIdx[t.V2]);
                faces.Add(botIdx[t.V1]);
            }

            var boundaryEdgeKeys = new List<EdgeKey2D>(boundaryEdges.Count);
            for (int i = 0; i < boundaryEdges.Count; i++)
            {
                int u = boundaryEdges[i].From;
                int v = boundaryEdges[i].To;
                bool zU = isPinchedZero[u];
                bool zV = isPinchedZero[v];

                if (IsConnectableEdge(srcVertices, u, v))
                {
                    PrismVertex su = srcVertices[u];
                    PrismVertex sv = srcVertices[v];
                    boundaryEdgeKeys.Add(new EdgeKey2D(su.X, su.Y, sv.X, sv.Y));
                }

                if (!zU && !zV)
                {
                    // Mặt đứng tạo bởi cạnh biên nối 2 đoạn thẳng đứng song song luôn đồng phẳng tuyệt đối -> dùng 1 tứ giác để giảm nửa số mặt ACIS và bỏ đường chéo chữ X khi ghép.
                    faces.Add(4);
                    faces.Add(topIdx[u]);
                    faces.Add(botIdx[u]);
                    faces.Add(botIdx[v]);
                    faces.Add(topIdx[v]);
                }
                else if (!zU && zV)
                {
                    faces.Add(3);
                    faces.Add(topIdx[u]);
                    faces.Add(botIdx[u]);
                    faces.Add(topIdx[v]);
                }
                else if (zU && !zV)
                {
                    faces.Add(3);
                    faces.Add(topIdx[u]);
                    faces.Add(botIdx[v]);
                    faces.Add(topIdx[v]);
                }
            }

            return new PolyhedronChunk
            {
                IsCut = isCut,
                ZoneIndex = zoneIndex,
                Origin = origin,
                LocalVertices = localVerts.ToArray(),
                FaceStream = faces.ToArray(),
                BoundaryEdgeKeys = boundaryEdgeKeys.ToArray(),
                SourceVertices = srcVertices,
                SourceTriangles = srcTriangles,
                AnalyticalVolume = analyticalVol
            };
        }
    }
}
