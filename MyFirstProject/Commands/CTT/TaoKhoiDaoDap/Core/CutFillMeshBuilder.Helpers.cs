using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core
{
    public static partial class CutFillMeshBuilder
    {
        public static List<List<int>> CoalesceSmallAdjacentChunks(
            List<PrismVertex> vertices,
            List<PrismTri> triangles,
            List<List<int>> chunks,
            int maxTrianglesPerChunk)
        {
            if (chunks.Count <= 1) return chunks;

            int smallThreshold = Math.Max(80, maxTrianglesPerChunk / 4);
            var active = new List<List<int>>(chunks.Count);
            for (int i = 0; i < chunks.Count; i++)
            {
                if (chunks[i].Count > 0) active.Add(new List<int>(chunks[i]));
            }
            if (active.Count <= 1) return active;

            var triToChunk = new Dictionary<int, int>(triangles.Count);
            for (int c = 0; c < active.Count; c++)
            {
                foreach (int tIdx in active[c]) triToChunk[tIdx] = c;
            }

            var edgeMap = new Dictionary<UndirectedEdge, int>(triangles.Count * 2);
            var neighbors = new Dictionary<int, HashSet<int>>(active.Count);
            for (int c = 0; c < active.Count; c++) neighbors[c] = new HashSet<int>();

            void LinkEdge(int a, int b, int chunkIdx)
            {
                if (!IsConnectableEdge(vertices, a, b)) return;
                var key = new UndirectedEdge(a, b);
                if (edgeMap.TryGetValue(key, out int otherChunk))
                {
                    if (otherChunk != chunkIdx)
                    {
                        neighbors[chunkIdx].Add(otherChunk);
                        neighbors[otherChunk].Add(chunkIdx);
                    }
                }
                else
                {
                    edgeMap[key] = chunkIdx;
                }
            }

            for (int c = 0; c < active.Count; c++)
            {
                foreach (int tIdx in active[c])
                {
                    PrismTri t = triangles[tIdx];
                    LinkEdge(t.V0, t.V1, c);
                    LinkEdge(t.V1, t.V2, c);
                    LinkEdge(t.V2, t.V0, c);
                }
            }

            var alive = new bool[active.Count];
            Array.Fill(alive, true);

            for (int pass = 0; pass < 8; pass++)
            {
                var order = new List<int>(active.Count);
                for (int c = 0; c < active.Count; c++)
                {
                    if (alive[c]) order.Add(c);
                }
                order.Sort((x, y) => active[x].Count.CompareTo(active[y].Count));

                bool anyMerged = false;
                for (int oi = 0; oi < order.Count; oi++)
                {
                    int a = order[oi];
                    if (!alive[a] || active[a].Count >= smallThreshold) continue;

                    int bestB = -1;
                    int bestCount = int.MaxValue;
                    foreach (int b in neighbors[a])
                    {
                        if (!alive[b] || b == a) continue;
                        int total = active[a].Count + active[b].Count;
                        if (total > maxTrianglesPerChunk) continue;
                        if (active[b].Count < bestCount)
                        {
                            var combined = new List<int>(total);
                            combined.AddRange(active[a]);
                            combined.AddRange(active[b]);
                            if (!HasPinchVertex(triangles, combined))
                            {
                                bestCount = active[b].Count;
                                bestB = b;
                            }
                        }
                    }

                    if (bestB < 0) continue;

                    active[a].AddRange(active[bestB]);
                    alive[bestB] = false;
                    foreach (int nb in neighbors[bestB])
                    {
                        if (nb != a && alive[nb])
                        {
                            neighbors[a].Add(nb);
                            neighbors[nb].Remove(bestB);
                            neighbors[nb].Add(a);
                        }
                    }
                    neighbors[a].Remove(bestB);
                    neighbors[bestB].Clear();
                    anyMerged = true;
                }

                if (!anyMerged) break;
            }

            var result = new List<List<int>>(active.Count);
            for (int c = 0; c < active.Count; c++)
            {
                if (alive[c] && active[c].Count > 0) result.Add(active[c]);
            }
            return result;
        }
    }
}
