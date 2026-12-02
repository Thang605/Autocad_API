using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

using MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core;

using CadDBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using CadRegion = Autodesk.AutoCAD.DatabaseServices.Region;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    internal static partial class TaoKhoiDaoDapService
    {
        private static double BuildAndAppendTypeSolids(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            List<CutFillZoneMesh> zones,
            ObjectId layerId,
            int maxTrianglesPerChunk,
            CutFillSolidMergeMode mergeMode,
            List<ObjectId> createdIds,
            List<string> warnings,
            ref int failedChunks)
        {
            var allTypeSolids = new List<Solid3d>();

            for (int z = 0; z < zones.Count; z++)
            {
                List<PolyhedronChunk> chunks = CutFillMeshBuilder.BuildChunks(zones[z], z, maxTrianglesPerChunk);
                var zoneSolids = new List<Solid3d>(chunks.Count);

                for (int c = 0; c < chunks.Count; c++)
                {
                    CreateSolidsRecursive(chunks[c], zoneSolids, warnings, ref failedChunks);
                }

                if (mergeMode == CutFillSolidMergeMode.UnionPerZone && zoneSolids.Count > 1)
                {
                    zoneSolids = UnionSolidsBalanced(zoneSolids, warnings);
                }

                allTypeSolids.AddRange(zoneSolids);
            }

            if (mergeMode == CutFillSolidMergeMode.UnionAllByType && allTypeSolids.Count > 1)
            {
                allTypeSolids = UnionSolidsBalanced(allTypeSolids, warnings);
            }

            double actualVolume = 0.0;
            for (int i = 0; i < allTypeSolids.Count; i++)
            {
                Solid3d solid = allTypeSolids[i];
                try
                {
                    try { solid.CleanBody(); } catch { }
                    solid.SetDatabaseDefaults(db);
                    solid.LayerId = layerId;
                    solid.ColorIndex = 256;

                    try { actualVolume += solid.MassProperties.Volume; } catch { }

                    ObjectId id = modelSpace.AppendEntity(solid);
                    tr.AddNewlyCreatedDBObject(solid, true);
                    createdIds.Add(id);
                }
                catch (Exception ex)
                {
                    warnings.Add($"Không thể ghi khối Solid vào bản vẽ: {ex.Message}");
                    solid.Dispose();
                }
            }

            return actualVolume;
        }

        private static void CreateSolidsRecursive(
            PolyhedronChunk chunk,
            List<Solid3d> output,
            List<string> warnings,
            ref int failedChunks)
        {
            if (TryCreateSolidFromSubDMesh(chunk, out Solid3d? solid) && solid != null)
            {
                output.Add(solid);
                return;
            }

            if (chunk.SourceTriangles.Count > 1)
            {
                var (left, right) = CutFillMeshBuilder.BisectChunk(chunk);
                CreateSolidsRecursive(left, output, warnings, ref failedChunks);
                CreateSolidsRecursive(right, output, warnings, ref failedChunks);
                return;
            }

            if (TryCreateSingleTrianglePrismBySlice(chunk, out Solid3d? sliced) && sliced != null)
            {
                output.Add(sliced);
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

        private static List<Solid3d> UnionSolidsBalanced(List<Solid3d> solids, List<string> warnings)
        {
            if (solids.Count <= 1) return solids;

            List<Solid3d> current = solids;
            int unionFailures = 0;

            while (current.Count > 1)
            {
                var next = new List<Solid3d>((current.Count + 1) / 2);
                bool anyMerged = false;

                for (int i = 0; i < current.Count; i += 2)
                {
                    if (i + 1 >= current.Count)
                    {
                        next.Add(current[i]);
                        continue;
                    }

                    Solid3d a = current[i];
                    Solid3d b = current[i + 1];
                    Solid3d? aBackup = null;
                    try
                    {
                        aBackup = a.Clone() as Solid3d;
                        a.BooleanOperation(BooleanOperationType.BoolUnite, b);
                        b.Dispose();
                        aBackup?.Dispose();
                        next.Add(a);
                        anyMerged = true;
                    }
                    catch
                    {
                        unionFailures++;
                        a.Dispose();
                        if (aBackup != null) next.Add(aBackup);
                        next.Add(b);
                    }
                }

                current = next;
                if (!anyMerged) break;
            }

            if (unionFailures > 0)
            {
                warnings.Add($"Có {unionFailures} cặp mảnh không thể Boolean Union; hệ thống đã tự giữ nguyên các mảnh riêng để bảo toàn đủ khối lượng.");
            }
            return current;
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
