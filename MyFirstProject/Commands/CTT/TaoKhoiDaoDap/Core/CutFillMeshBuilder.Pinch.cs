using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core
{
    public static partial class CutFillMeshBuilder
    {
        /// <summary>
        /// Tách các đỉnh kẹp (pinch vertex: nhiều quạt tam giác độc lập chạm chung 1 đỉnh trên biên)
        /// bằng cách nhân bản đỉnh và dịch nhẹ vào trong quạt thứ 2 trở đi ở mức dưới-milimet.
        /// Giữ nguyên toàn vùng thành 1 khối 2-manifold liên thông thay vì chặt đôi vùng lớn.
        /// </summary>
        internal static void ResolvePinchVerticesInPlace(List<PrismVertex> vertices, List<PrismTri> triangles)
        {
            if (triangles.Count <= 1 || vertices.Count < 3) return;

            for (int pass = 0; pass < 4; pass++)
            {
                var directedEdges = new HashSet<DirectedEdge>(triangles.Count * 3);
                var vertToTris = new Dictionary<int, List<int>>(vertices.Count);

                for (int ti = 0; ti < triangles.Count; ti++)
                {
                    PrismTri t = triangles[ti];
                    directedEdges.Add(new DirectedEdge(t.V0, t.V1));
                    directedEdges.Add(new DirectedEdge(t.V1, t.V2));
                    directedEdges.Add(new DirectedEdge(t.V2, t.V0));

                    AddTriToVertMap(vertToTris, t.V0, ti);
                    AddTriToVertMap(vertToTris, t.V1, ti);
                    AddTriToVertMap(vertToTris, t.V2, ti);
                }

                var outBoundaryDegree = new Dictionary<int, int>();
                var pinchVerts = new List<int>();
                foreach (DirectedEdge e in directedEdges)
                {
                    if (!directedEdges.Contains(new DirectedEdge(e.To, e.From)))
                    {
                        outBoundaryDegree.TryGetValue(e.From, out int deg);
                        outBoundaryDegree[e.From] = deg + 1;
                        if (deg == 1)
                        {
                            pinchVerts.Add(e.From);
                        }
                    }
                }

                if (pinchVerts.Count == 0) break;

                bool changed = false;
                for (int pi = 0; pi < pinchVerts.Count; pi++)
                {
                    int v = pinchVerts[pi];
                    if (!vertToTris.TryGetValue(v, out List<int>? incidentTris) || incidentTris.Count <= 1)
                        continue;

                    List<List<int>> fans = GroupIncidentFans(triangles, vertices, v, incidentTris);
                    if (fans.Count <= 1) continue;

                    // Giữ nguyên Fan[0] tại đỉnh v; dịch nhẹ từng Fan[j] (j >= 1) vào lòng quạt.
                    for (int fj = 1; fj < fans.Count; fj++)
                    {
                        if (TrySplitFanVertex(vertices, triangles, v, fans[fj]))
                        {
                            changed = true;
                        }
                    }
                }

                if (!changed) break;
            }
        }

        private static void AddTriToVertMap(Dictionary<int, List<int>> map, int vertIdx, int triIdx)
        {
            if (!map.TryGetValue(vertIdx, out var list))
            {
                list = new List<int>(6);
                map[vertIdx] = list;
            }
            list.Add(triIdx);
        }

        private static List<List<int>> GroupIncidentFans(
            List<PrismTri> triangles,
            List<PrismVertex> vertices,
            int centerVert,
            List<int> incidentTris)
        {
            int n = incidentTris.Count;
            var edgeToLocal = new Dictionary<int, List<int>>(n * 2);

            for (int i = 0; i < n; i++)
            {
                PrismTri t = triangles[incidentTris[i]];
                (int a, int b) = OtherTwoVertices(t, centerVert);
                if (IsConnectableEdge(vertices, centerVert, a))
                {
                    AddTriToVertMap(edgeToLocal, a, i);
                }
                if (IsConnectableEdge(vertices, centerVert, b))
                {
                    AddTriToVertMap(edgeToLocal, b, i);
                }
            }

            var visited = new bool[n];
            var queue = new Queue<int>();
            var fans = new List<List<int>>(2);

            for (int i = 0; i < n; i++)
            {
                if (visited[i]) continue;
                visited[i] = true;
                queue.Enqueue(i);

                var fan = new List<int>();
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    int triIdx = incidentTris[cur];
                    fan.Add(triIdx);

                    PrismTri t = triangles[triIdx];
                    (int a, int b) = OtherTwoVertices(t, centerVert);

                    EnqueueIncident(centerVert, a, vertices, edgeToLocal, visited, queue);
                    EnqueueIncident(centerVert, b, vertices, edgeToLocal, visited, queue);
                }
                fans.Add(fan);
            }

            return fans;
        }

        private static void EnqueueIncident(
            int centerVert,
            int otherVert,
            List<PrismVertex> vertices,
            Dictionary<int, List<int>> edgeToLocal,
            bool[] visited,
            Queue<int> queue)
        {
            if (!IsConnectableEdge(vertices, centerVert, otherVert)) return;
            if (!edgeToLocal.TryGetValue(otherVert, out var list)) return;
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

        private static bool TrySplitFanVertex(
            List<PrismVertex> vertices,
            List<PrismTri> triangles,
            int oldVertIdx,
            List<int> fanTris)
        {
            PrismVertex vOld = vertices[oldVertIdx];
            double dirX = 0.0;
            double dirY = 0.0;
            double minEdgeLen = double.MaxValue;

            for (int i = 0; i < fanTris.Count; i++)
            {
                PrismTri t = triangles[fanTris[i]];
                (int aIdx, int bIdx) = OtherTwoVertices(t, oldVertIdx);
                PrismVertex pa = vertices[aIdx];
                PrismVertex pb = vertices[bIdx];

                double dax = pa.X - vOld.X;
                double day = pa.Y - vOld.Y;
                double dbx = pb.X - vOld.X;
                double dby = pb.Y - vOld.Y;
                double lenA = Math.Sqrt(dax * dax + day * day);
                double lenB = Math.Sqrt(dbx * dbx + dby * dby);
                if (lenA < minEdgeLen) minEdgeLen = lenA;
                if (lenB < minEdgeLen) minEdgeLen = lenB;

                double cx = (pa.X + pb.X) * 0.5 - vOld.X;
                double cy = (pa.Y + pb.Y) * 0.5 - vOld.Y;
                double cLen = Math.Sqrt(cx * cx + cy * cy);
                if (cLen > 1e-9)
                {
                    dirX += cx / cLen;
                    dirY += cy / cLen;
                }
            }

            double dirLen = Math.Sqrt(dirX * dirX + dirY * dirY);
            if (dirLen <= 1e-9 || minEdgeLen <= 1e-4) return false;
            dirX /= dirLen;
            dirY /= dirLen;

            double step = Math.Min(2e-4, 0.05 * minEdgeLen);
            if (step < 1e-6) return false;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                var vNew = new PrismVertex(vOld.X + dirX * step, vOld.Y + dirY * step, vOld.ZTop, vOld.ZBot);
                if (AllFanTrianglesValid(vertices, triangles, oldVertIdx, vNew, fanTris))
                {
                    int newIdx = vertices.Count;
                    vertices.Add(vNew);
                    for (int i = 0; i < fanTris.Count; i++)
                    {
                        int ti = fanTris[i];
                        PrismTri t = triangles[ti];
                        triangles[ti] = ReplaceTriVertex(t, oldVertIdx, newIdx);
                    }
                    return true;
                }
                step *= 0.5;
            }

            return false;
        }

        private static bool AllFanTrianglesValid(
            List<PrismVertex> vertices,
            List<PrismTri> triangles,
            int oldVertIdx,
            PrismVertex vNew,
            List<int> fanTris)
        {
            for (int i = 0; i < fanTris.Count; i++)
            {
                PrismTri t = triangles[fanTris[i]];
                PrismVertex p0 = t.V0 == oldVertIdx ? vNew : vertices[t.V0];
                PrismVertex p1 = t.V1 == oldVertIdx ? vNew : vertices[t.V1];
                PrismVertex p2 = t.V2 == oldVertIdx ? vNew : vertices[t.V2];

                double cross = (p1.X - p0.X) * (p2.Y - p0.Y) - (p1.Y - p0.Y) * (p2.X - p0.X);
                if (cross <= 1e-10) return false;

                double e0 = Math.Sqrt((p1.X - p0.X) * (p1.X - p0.X) + (p1.Y - p0.Y) * (p1.Y - p0.Y));
                double e1 = Math.Sqrt((p2.X - p1.X) * (p2.X - p1.X) + (p2.Y - p1.Y) * (p2.Y - p1.Y));
                double e2 = Math.Sqrt((p0.X - p2.X) * (p0.X - p2.X) + (p0.Y - p2.Y) * (p0.Y - p2.Y));
                double maxEdge = Math.Max(e0, Math.Max(e1, e2));
                if (maxEdge <= 1e-8 || (cross / maxEdge) <= 1e-5) return false;
            }
            return true;
        }

        private static (int A, int B) OtherTwoVertices(PrismTri t, int centerVert)
        {
            if (t.V0 == centerVert) return (t.V1, t.V2);
            if (t.V1 == centerVert) return (t.V2, t.V0);
            return (t.V0, t.V1);
        }

        private static PrismTri ReplaceTriVertex(PrismTri t, int oldVert, int newVert) =>
            new PrismTri(
                t.V0 == oldVert ? newVert : t.V0,
                t.V1 == oldVert ? newVert : t.V1,
                t.V2 == oldVert ? newVert : t.V2);
    }
}
