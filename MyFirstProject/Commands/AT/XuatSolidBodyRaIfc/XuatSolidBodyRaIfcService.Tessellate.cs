using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.BoundaryRepresentation;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core;
using AcadFace = Autodesk.AutoCAD.DatabaseServices.Face;
using AcadSurface = Autodesk.AutoCAD.DatabaseServices.Surface;
using CadBody = Autodesk.AutoCAD.DatabaseServices.Body;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    internal static partial class XuatSolidBodyRaIfcService
    {
        private static IfcMeshData? TessellateEntity(Entity ent, Matrix3d transform, double unitScale, IfcMeshQuality quality)
        {
            IfcMeshData? raw = null;

            if (ent is Solid3d || ent is CadBody || ent is AcadSurface)
            {
                raw = TryTessellateViaSubDMesh(ent, quality);
                if ((raw == null || raw.Triangles.Count == 0) && ent is CadBody body)
                {
                    raw = TryTessellateBodyViaSolid(body, quality);
                }
                if (raw == null || raw.Triangles.Count == 0)
                {
                    raw = TryTessellateViaBrep(ent);
                }
            }
            else if (ent is SubDMesh subd)
            {
                raw = ReadSubDMesh(subd);
            }
            else if (ent is PolyFaceMesh pfm && ent.Database != null)
            {
                raw = ReadPolyFaceMesh(pfm);
            }
            else if (ent is AcadFace face3d)
            {
                raw = ReadFace3d(face3d);
            }

            if (raw == null || raw.Vertices.Count < 3 || raw.Triangles.Count == 0)
                return null;

            return TransformAndWeld(raw, transform, unitScale);
        }

        private static IfcMeshData? TryTessellateViaSubDMesh(Entity ent, IfcMeshQuality quality)
        {
            try
            {
                MeshFaceterData faceter = BuildFaceterData(quality);
                MeshDataCollection mdc = SubDMesh.GetObjectMesh(ent, faceter);
                if (mdc.VertexArray == null || mdc.FaceArray == null) return null;

                var mesh = new IfcMeshData();
                foreach (Point3d pt in mdc.VertexArray)
                {
                    mesh.Vertices.Add(new Vec3(pt.X, pt.Y, pt.Z));
                }

                Int32Collection faces = mdc.FaceArray;
                int idx = 0;
                while (idx < faces.Count)
                {
                    int n = faces[idx++];
                    if (n < 3 || idx + n > faces.Count)
                    {
                        idx += Math.Max(0, n);
                        continue;
                    }

                    int v0 = faces[idx];
                    for (int k = 1; k < n - 1; k++)
                    {
                        int v1 = faces[idx + k];
                        int v2 = faces[idx + k + 1];
                        if (v0 != v1 && v1 != v2 && v0 != v2)
                        {
                            mesh.Triangles.Add(new TriIndex(v0, v1, v2));
                        }
                    }
                    idx += n;
                }

                return mesh;
            }
            catch
            {
                return null;
            }
        }

        private static IfcMeshData? TryTessellateBodyViaSolid(CadBody body, IfcMeshQuality quality)
        {
            try
            {
                using var tempSolid = new Solid3d();
                tempSolid.CreateFrom(body);
                return TryTessellateViaSubDMesh(tempSolid, quality);
            }
            catch
            {
                return null;
            }
        }

        private static IfcMeshData? TryTessellateViaBrep(Entity ent)
        {
            try
            {
                using var brep = new Brep(ent);
                using var ctrl = new Mesh2dControl
                {
                    ElementShape = Element2dShape.AllTriangles
                };
                using var filter = new Mesh2dFilter();
                filter.Insert(brep, ctrl);
                using var mesh2d = new Mesh2d(filter);

                var mesh = new IfcMeshData();
                foreach (Element2d elem in mesh2d.Element2ds)
                {
                    var poly = new List<int>(4);
                    foreach (Node node in elem.Nodes)
                    {
                        Point3d pt = node.Point;
                        poly.Add(mesh.Vertices.Count);
                        mesh.Vertices.Add(new Vec3(pt.X, pt.Y, pt.Z));
                    }

                    for (int k = 1; k < poly.Count - 1; k++)
                    {
                        mesh.Triangles.Add(new TriIndex(poly[0], poly[k], poly[k + 1]));
                    }
                }
                return mesh;
            }
            catch
            {
                return null;
            }
        }

        private static IfcMeshData? ReadSubDMesh(SubDMesh subd)
        {
            try
            {
                var mesh = new IfcMeshData();
                foreach (Point3d pt in subd.Vertices)
                {
                    mesh.Vertices.Add(new Vec3(pt.X, pt.Y, pt.Z));
                }

                int[] faces = subd.FaceArray.ToArray();
                int idx = 0;
                while (idx < faces.Length)
                {
                    int n = faces[idx++];
                    if (n < 3 || idx + n > faces.Length)
                    {
                        idx += Math.Max(0, n);
                        continue;
                    }
                    int v0 = faces[idx];
                    for (int k = 1; k < n - 1; k++)
                    {
                        mesh.Triangles.Add(new TriIndex(v0, faces[idx + k], faces[idx + k + 1]));
                    }
                    idx += n;
                }
                return mesh;
            }
            catch
            {
                return null;
            }
        }

        private static IfcMeshData? ReadPolyFaceMesh(PolyFaceMesh pfm)
        {
            try
            {
                Transaction? tr = pfm.Database?.TransactionManager?.TopTransaction;
                if (tr == null) return null;

                var mesh = new IfcMeshData();
                var faces = new List<FaceRecord>();

                foreach (ObjectId id in pfm)
                {
                    if (!id.IsValid || id.IsErased) continue;
                    var obj = tr.GetObject(id, OpenMode.ForRead);
                    if (obj is PolyFaceMeshVertex v)
                    {
                        mesh.Vertices.Add(new Vec3(v.Position.X, v.Position.Y, v.Position.Z));
                    }
                    else if (obj is FaceRecord fr)
                    {
                        faces.Add(fr);
                    }
                }

                foreach (FaceRecord fr in faces)
                {
                    var idx = new List<int>(4);
                    for (short corner = 0; corner < 4; corner++)
                    {
                        int vi = Math.Abs(fr.GetVertexAt(corner));
                        if (vi > 0 && vi <= mesh.Vertices.Count) idx.Add(vi - 1);
                    }
                    for (int k = 1; k < idx.Count - 1; k++)
                    {
                        mesh.Triangles.Add(new TriIndex(idx[0], idx[k], idx[k + 1]));
                    }
                }

                return mesh;
            }
            catch
            {
                return null;
            }
        }

        private static IfcMeshData? ReadFace3d(AcadFace face3d)
        {
            try
            {
                var mesh = new IfcMeshData();
                for (short i = 0; i < 4; i++)
                {
                    Point3d pt = face3d.GetVertexAt(i);
                    mesh.Vertices.Add(new Vec3(pt.X, pt.Y, pt.Z));
                }
                mesh.Triangles.Add(new TriIndex(0, 1, 2));
                if (mesh.Vertices[3].X != mesh.Vertices[2].X
                    || mesh.Vertices[3].Y != mesh.Vertices[2].Y
                    || mesh.Vertices[3].Z != mesh.Vertices[2].Z)
                {
                    mesh.Triangles.Add(new TriIndex(0, 2, 3));
                }
                return mesh;
            }
            catch
            {
                return null;
            }
        }

        private static MeshFaceterData BuildFaceterData(IfcMeshQuality quality)
        {
            return quality switch
            {
                IfcMeshQuality.Coarse => new MeshFaceterData(0.0, 25.0 * Math.PI / 180.0, 0.0, 0.0, 64, 0, 0, 0),
                IfcMeshQuality.Fine => new MeshFaceterData(0.0, 8.0 * Math.PI / 180.0, 0.0, 0.0, 256, 0, 0, 0),
                IfcMeshQuality.VeryFine => new MeshFaceterData(0.0, 4.0 * Math.PI / 180.0, 0.0, 0.0, 512, 0, 0, 0),
                _ => new MeshFaceterData(0.0, 15.0 * Math.PI / 180.0, 0.0, 0.0, 128, 0, 0, 0)
            };
        }

        private static IfcMeshData TransformAndWeld(IfcMeshData raw, Matrix3d transform, double unitScale)
        {
            var result = new IfcMeshData();
            var weldMap = new Dictionary<(long, long, long), int>(raw.Vertices.Count);
            var remap = new int[raw.Vertices.Count];
            bool hasTransform = !transform.IsEqualTo(Matrix3d.Identity);
            bool flipWinding = hasTransform && HasNegativeDeterminant(transform);

            for (int i = 0; i < raw.Vertices.Count; i++)
            {
                Vec3 v = raw.Vertices[i];
                if (hasTransform)
                {
                    Point3d p = new Point3d(v.X, v.Y, v.Z).TransformBy(transform);
                    v = new Vec3(p.X * unitScale, p.Y * unitScale, p.Z * unitScale);
                }
                else if (Math.Abs(unitScale - 1.0) > 1e-12)
                {
                    v = new Vec3(v.X * unitScale, v.Y * unitScale, v.Z * unitScale);
                }

                var key = (
                    (long)Math.Round(v.X * 1_000_000.0),
                    (long)Math.Round(v.Y * 1_000_000.0),
                    (long)Math.Round(v.Z * 1_000_000.0));

                if (!weldMap.TryGetValue(key, out int newIdx))
                {
                    newIdx = result.Vertices.Count;
                    weldMap[key] = newIdx;
                    result.Vertices.Add(v);
                }
                remap[i] = newIdx;
            }

            foreach (TriIndex t in raw.Triangles)
            {
                int a = remap[t.A];
                int b = remap[t.B];
                int c = remap[t.C];
                if (a == b || b == c || a == c) continue;
                result.Triangles.Add(flipWinding ? new TriIndex(a, c, b) : new TriIndex(a, b, c));
            }

            return result;
        }

        private static bool HasNegativeDeterminant(Matrix3d m)
        {
            CoordinateSystem3d cs = m.CoordinateSystem3d;
            return cs.Xaxis.CrossProduct(cs.Yaxis).DotProduct(cs.Zaxis) < 0.0;
        }
    }
}
