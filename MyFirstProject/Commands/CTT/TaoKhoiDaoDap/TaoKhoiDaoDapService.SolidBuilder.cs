using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core;

using CadDBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using CadRegion = Autodesk.AutoCAD.DatabaseServices.Region;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    internal static partial class TaoKhoiDaoDapService
    {
        internal sealed class BuiltSolidItem
        {
            public Solid3d Solid;
            public int ZoneIndex;
            public int TriangleCount;

            public BuiltSolidItem(Solid3d solid, int zoneIndex, int triangleCount)
            {
                Solid = solid;
                ZoneIndex = zoneIndex;
                TriangleCount = triangleCount;
            }
        }

        private static bool IsUserCancelled()
        {
            try
            {
                return HostApplicationServices.Current?.UserBreak() == true;
            }
            catch
            {
                return false;
            }
        }

        private static double BuildAndAppendTypeSolids(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            List<CutFillZoneMesh> zones,
            ObjectId layerId,
            int maxTrianglesPerChunk,
            CutFillSolidMergeMode mergeMode,
            int maxMergedTriangles,
            double maxMergeSeconds,
            List<ObjectId> createdIds,
            List<string> warnings,
            ref int failedChunks,
            out int preMergeCount,
            out bool cancelledInBuild,
            ref bool cancelledInMerge,
            ref bool mergeTimeLimitReached,
            ProgressMeter? progress = null)
        {
            cancelledInBuild = false;
            var builtItems = new List<BuiltSolidItem>();

            for (int z = 0; z < zones.Count; z++)
            {
                if (IsUserCancelled())
                {
                    cancelledInBuild = true;
                    DisposeBuiltItems(builtItems);
                    preMergeCount = 0;
                    return 0.0;
                }

                List<PolyhedronChunk> chunks = CutFillMeshBuilder.BuildChunks(zones[z], z, maxTrianglesPerChunk);
                for (int c = 0; c < chunks.Count; c++)
                {
                    if (IsUserCancelled())
                    {
                        cancelledInBuild = true;
                        DisposeBuiltItems(builtItems);
                        preMergeCount = 0;
                        return 0.0;
                    }

                    CreateSolidsRecursive(chunks[c], builtItems, warnings, ref failedChunks, ref cancelledInBuild);
                    if (cancelledInBuild)
                    {
                        DisposeBuiltItems(builtItems);
                        preMergeCount = 0;
                        return 0.0;
                    }
                    progress?.MeterProgress();
                }
            }

            preMergeCount = builtItems.Count;

            if (builtItems.Count > 1 && maxMergeSeconds > 0.05 && !cancelledInMerge && !mergeTimeLimitReached)
            {
                if (mergeMode == CutFillSolidMergeMode.UnionAdjacent)
                {
                    builtItems = UnionAdjacentSolids(
                        builtItems, 0.01, requireSingleBody: true, maxMergedTriangles, maxMergeSeconds,
                        warnings, ref cancelledInMerge, ref mergeTimeLimitReached, progress);
                }
                else if (mergeMode == CutFillSolidMergeMode.UnionAllByType)
                {
                    builtItems = UnionAllSolids(
                        builtItems, maxMergedTriangles, maxMergeSeconds,
                        warnings, ref cancelledInMerge, ref mergeTimeLimitReached, progress);
                }
            }

            double actualVolume = 0.0;
            for (int i = 0; i < builtItems.Count; i++)
            {
                BuiltSolidItem item = builtItems[i];
                Solid3d solid = item.Solid;
                try
                {
                    // Tránh gọi CleanBody trên khối TIN quá lớn để không làm chậm ACIS
                    if (item.TriangleCount <= 1500)
                    {
                        try { solid.CleanBody(); } catch { }
                    }
                    solid.SetDatabaseDefaults(db);
                    solid.LayerId = layerId;
                    solid.ColorIndex = 256;

                    try { actualVolume += solid.MassProperties.Volume; } catch { }

                    ObjectId id = modelSpace.AppendEntity(solid);
                    tr.AddNewlyCreatedDBObject(solid, true);
                    createdIds.Add(id);
                }
                catch (System.Exception ex)
                {
                    warnings.Add($"Không thể ghi khối Solid vào bản vẽ: {ex.Message}");
                    solid.Dispose();
                }
            }

            return actualVolume;
        }

        private static void DisposeBuiltItems(List<BuiltSolidItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                try { items[i].Solid.Dispose(); } catch { }
            }
            items.Clear();
        }

        private static void CreateSolidsRecursive(
            PolyhedronChunk chunk,
            List<BuiltSolidItem> output,
            List<string> warnings,
            ref int failedChunks,
            ref bool cancelled)
        {
            if (IsUserCancelled())
            {
                cancelled = true;
                return;
            }

            if (TryCreateSolidFromSubDMesh(chunk, out Solid3d? solid) && solid != null)
            {
                output.Add(new BuiltSolidItem(solid, chunk.ZoneIndex, chunk.SourceTriangles.Count));
                return;
            }

            if (chunk.SourceTriangles.Count > 1)
            {
                PolyhedronChunk nonPinched = CutFillMeshBuilder.CompileNonPinched(chunk, 0.001);
                if (TryCreateSolidFromSubDMesh(nonPinched, out Solid3d? skirtSolid) && skirtSolid != null)
                {
                    output.Add(new BuiltSolidItem(skirtSolid, chunk.ZoneIndex, chunk.SourceTriangles.Count));
                    return;
                }

                List<PolyhedronChunk> subChunks = CutFillMeshBuilder.SplitChunkIntoSubChunks(chunk);
                if (subChunks.Count > 0)
                {
                    for (int i = 0; i < subChunks.Count; i++)
                    {
                        CreateSolidsRecursive(subChunks[i], output, warnings, ref failedChunks, ref cancelled);
                        if (cancelled) return;
                    }
                    return;
                }
            }

            if (TryCreateSingleTrianglePrismBySlice(chunk, out Solid3d? sliced) && sliced != null)
            {
                output.Add(new BuiltSolidItem(sliced, chunk.ZoneIndex, 1));
                return;
            }

            failedChunks++;
            warnings.Add($"Bỏ qua 1 mảnh tam giác đơn tại vùng {chunk.ZoneIndex + 1} do không thể dựng 3D Solid kín.");
        }

        private static bool TryCreateSolidFromSubDMesh(PolyhedronChunk chunk, out Solid3d? solid)
        {
            solid = null;
            if (chunk.LocalVertices.Length < 4 || chunk.FaceStream.Length == 0) return false;

            ManifoldValidationResult validation = CutFillMeshBuilder.ValidateClosedManifold(chunk);
            if (!validation.IsValid) return false;

            var verts = new Point3dCollection();
            for (int i = 0; i < chunk.LocalVertices.Length; i++)
            {
                Pt3 p = chunk.LocalVertices[i];
                verts.Add(new Point3d(p.X, p.Y, p.Z));
            }

            var faces = new Int32Collection();
            for (int i = 0; i < chunk.FaceStream.Length; i++)
            {
                faces.Add(chunk.FaceStream[i]);
            }

            try
            {
                using var mesh = new SubDMesh();
                mesh.SetSubDMesh(verts, faces, 0);

                // Luôn dùng optimize = false để tránh ACIS chạy thuật toán gộp mặt O(F^2) gây treo trên lưới TIN cong.
                solid = mesh.ConvertToSolid(false, false);
                if (solid == null) return false;

                if (solid.MassProperties.Volume <= 1e-10)
                {
                    solid.Dispose();
                    solid = null;
                    return false;
                }

                solid.TransformBy(Matrix3d.Displacement(new Vector3d(chunk.Origin.X, chunk.Origin.Y, chunk.Origin.Z)));
                return true;
            }
            catch
            {
                solid?.Dispose();
                solid = null;
                return false;
            }
        }

        private static bool TryCreateSingleTrianglePrismBySlice(PolyhedronChunk chunk, out Solid3d? solid)
        {
            solid = null;
            if (chunk.SourceTriangles.Count != 1) return false;

            PrismTri t = chunk.SourceTriangles[0];
            PrismVertex a = chunk.SourceVertices[t.V0];
            PrismVertex b = chunk.SourceVertices[t.V1];
            PrismVertex c = chunk.SourceVertices[t.V2];

            double minZ = Math.Min(a.ZBot, Math.Min(b.ZBot, c.ZBot)) - 1.0;
            double maxZ = Math.Max(a.ZTop, Math.Max(b.ZTop, c.ZTop)) + 1.0;
            double extrudeHeight = maxZ - minZ;
            if (extrudeHeight <= 1e-3) return false;

            try
            {
                using var curves = new DBObjectCollection();
                using var l1 = new Line(new Point3d(a.X, a.Y, minZ), new Point3d(b.X, b.Y, minZ));
                using var l2 = new Line(new Point3d(b.X, b.Y, minZ), new Point3d(c.X, c.Y, minZ));
                using var l3 = new Line(new Point3d(c.X, c.Y, minZ), new Point3d(a.X, a.Y, minZ));
                curves.Add(l1);
                curves.Add(l2);
                curves.Add(l3);

                using DBObjectCollection regions = CadRegion.CreateFromCurves(curves);
                if (regions == null || regions.Count == 0 || regions[0] is not CadRegion reg)
                {
                    DisposeCollection(regions);
                    return false;
                }

                try
                {
                    solid = new Solid3d();
                    using var sweepOpts = new SweepOptions();
                    solid.CreateExtrudedSolid(reg, new Vector3d(0, 0, extrudeHeight), sweepOpts);

                    Point3d t0 = new Point3d(a.X, a.Y, a.ZTop);
                    Point3d t1 = new Point3d(b.X, b.Y, b.ZTop);
                    Point3d t2 = new Point3d(c.X, c.Y, c.ZTop);
                    Vector3d topN = (t1 - t0).CrossProduct(t2 - t0);
                    if (topN.Length <= 1e-12)
                    {
                        solid.Dispose();
                        solid = null;
                        return false;
                    }
                    if (topN.Z > 0.0) topN = -topN;
                    using var topPlane = new Plane(t0, topN.GetNormal());
                    solid.Slice(topPlane);

                    Point3d b0 = new Point3d(a.X, a.Y, a.ZBot);
                    Point3d b1 = new Point3d(b.X, b.Y, b.ZBot);
                    Point3d b2 = new Point3d(c.X, c.Y, c.ZBot);
                    Vector3d botN = (b1 - b0).CrossProduct(b2 - b0);
                    if (botN.Length <= 1e-12)
                    {
                        solid.Dispose();
                        solid = null;
                        return false;
                    }
                    if (botN.Z < 0.0) botN = -botN;
                    using var botPlane = new Plane(b0, botN.GetNormal());
                    solid.Slice(botPlane);

                    if (solid.MassProperties.Volume <= 1e-10)
                    {
                        solid.Dispose();
                        solid = null;
                        return false;
                    }
                    return true;
                }
                finally
                {
                    DisposeCollection(regions);
                }
            }
            catch
            {
                solid?.Dispose();
                solid = null;
                return false;
            }
        }

        private static void DisposeCollection(DBObjectCollection? col)
        {
            if (col == null) return;
            foreach (CadDBObject obj in col)
            {
                obj?.Dispose();
            }
        }
    }
}
