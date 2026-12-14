using System;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DCsharp
{
    public partial class Sampleline
    {
        // [GHI CHÚ]: Lệnh CTS_PhatSinhCoc_TheoBang đã được nâng cấp toàn diện và chuyển sang:
        // Civil Tool/46.CTS_PhatSinhCoc_TheoBang.cs kèm Form PhatSinhCocTheoBangForm.cs


        [CommandMethod("CTS_Copy_Be_Rong_Sample_Line")]
        public static void CTSCopyBeRongSampleLine()
        {
            // start transantion
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                UserInput UI = new();
                UtilitiesCAD CAD = new();
                UtilitiesC3D C3D = new();
                //start here

                ObjectId sampleLineId = UserInput.GSampleLineId("Chọn sampleLine GỐC cần sao chép bề rộng:");
                double offsetLeft = new();
                double offsetRight = new();
                Point3d point3dLeft = new();
                Point3d point3dRight = new();
                Point3d point3dCenter = new();
                SampleLine? sampleLine = tr.GetObject(sampleLineId, OpenMode.ForWrite) as SampleLine;
#pragma warning disable CS8604 // Possible null reference argument.
                ObjectId alignmentId = sampleLine.GetParentAlignmentId();
#pragma warning restore CS8604 // Possible null reference argument.
                Alignment? alignment = tr.GetObject(alignmentId, OpenMode.ForWrite) as Alignment;
                if (sampleLine.Vertices.Count > 3)
                {
                    A.Ok("Kiểm tra lại sampleline có nhiều hơn 3 điểm");
                }
                foreach (SampleLineVertex vertex in sampleLine.Vertices)
                {

                    if (vertex.Side == SampleLineVertexSideType.Left)
                    {
                        point3dLeft = vertex.Location;
                    }
                    if (vertex.Side == SampleLineVertexSideType.Right)
                    {
                        point3dRight = vertex.Location;
                    }
                    if (vertex.Side == SampleLineVertexSideType.Center)
                    {
                        point3dCenter = vertex.Location;
                    }
                    offsetLeft = point3dCenter.DistanceTo(point3dLeft);
                    offsetRight = point3dCenter.DistanceTo(point3dRight);
                }
                double station = new();
                double offset = new();
                double easting = new();
                double northing = new();
                ObjectIdCollection sampleLineIds = UserInput.GSelectionSetWithType("Chọn các sample cần copy bề rộng: \n", "AECC_SAMPLE_LINE");
                A.OkHere();
                foreach (ObjectId SLineId in sampleLineIds)
                {
                    SampleLine? sampleLine1 = tr.GetObject(SLineId, OpenMode.ForWrite) as SampleLine;
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                    if (sampleLine1.Vertices.Count > 3)
                    {
                        A.Ok("Kiểm tra lại sampleline có nhiều hơn 3 điểm");
                    }
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                    foreach (SampleLineVertex vertex in sampleLine1.Vertices)
                    {
                        if (vertex.Side == SampleLineVertexSideType.Center)
                        {
                            point3dCenter = vertex.Location;
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                            alignment.StationOffset(point3dCenter.X, point3dCenter.Y, ref station, ref offset);
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                        }
                    }
                    foreach (SampleLineVertex vertex in sampleLine1.Vertices)
                    {
                        if (vertex.Side == SampleLineVertexSideType.Left)
                        {
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                            alignment.PointLocation(station, -offsetLeft, ref easting, ref northing);
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                            vertex.Location = new Point3d(easting, northing, 0);
                        }
                    }
                    foreach (SampleLineVertex vertex in sampleLine1.Vertices)
                    {
                        if (vertex.Side == SampleLineVertexSideType.Right)
                        {
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                            alignment.PointLocation(station, offsetRight, ref easting, ref northing);
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                            vertex.Location = new Point3d(easting, northing, 0);
                        }
                    }
                }






                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage(e.Message);
            }
        }

        [CommandMethod("CTS_Offset_Be_Rong_Sample_Line")]
        public static void CTSOffsetBeRongSampleLine()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var db = doc.Database;
            var ed = doc.Editor;

            try
            {
                var selOpts = new PromptSelectionOptions { MessageForAdding = "\nChọn các sample lines:" };
                var filter = new SelectionFilter([new TypedValue(0, "AECC_SAMPLE_LINE")]);
                var selRes = ed.GetSelection(selOpts, filter);
                if (selRes.Status != PromptStatus.OK) return;

                // Show the new form
                var form = new SampleLineOffsetPolylineForm();
                if (Application.ShowModalDialog(form) != DialogResult.OK) return;

                using var tr = db.TransactionManager.StartTransaction();
                Polyline? plLeft = form.LeftPolylineId != ObjectId.Null ? (Polyline)tr.GetObject(form.LeftPolylineId, OpenMode.ForRead) : null;
                Polyline? plRight = form.RightPolylineId != ObjectId.Null ? (Polyline)tr.GetObject(form.RightPolylineId, OpenMode.ForRead) : null;

                double leftExcess = form.LeftExcess;
                double rightExcess = form.RightExcess;

                int updated = 0, noCenter = 0, noLeft = 0, noRight = 0, missLeft = 0, missRight = 0;

                foreach (ObjectId id in selRes.Value.GetObjectIds())
                {
                    var sl = tr.GetObject(id, OpenMode.ForWrite) as SampleLine;
                    if (sl == null) continue;

                    var centerV = sl.Vertices.Cast<SampleLineVertex>().FirstOrDefault(v => v.Side == SampleLineVertexSideType.Center);
                    if (centerV == null) { noCenter++; continue; }

                    Point3d centerPt = centerV.Location;
                    bool sampleLineUpdated = false;

                    // Xử lý bên trái
                    if (plLeft != null)
                    {
                        var leftV = sl.Vertices.Cast<SampleLineVertex>().FirstOrDefault(v => v.Side == SampleLineVertexSideType.Left);
                        if (leftV != null)
                        {
                            Vector3d dirLeft = (leftV.Location - centerPt);
                            if (dirLeft.Length < 1e-6) dirLeft = new Vector3d(-1, 0, 0);
                            dirLeft = dirLeft.GetNormal();

                            Point3d? hitLeft = IntersectOneDirection(centerPt, dirLeft, plLeft);
                            if (hitLeft != null)
                            {
                                Point3d newLoc = hitLeft.Value + dirLeft * leftExcess;
                                leftV.Location = new(newLoc.X, newLoc.Y, leftV.Location.Z);
                                sampleLineUpdated = true;
                            }
                            else { missLeft++; }
                        }
                        else { noLeft++; }
                    }

                    // Xử lý bên phải
                    if (plRight != null)
                    {
                        var rightV = sl.Vertices.Cast<SampleLineVertex>().FirstOrDefault(v => v.Side == SampleLineVertexSideType.Right);
                        if (rightV != null)
                        {
                            Vector3d dirRight = (rightV.Location - centerPt);
                            if (dirRight.Length < 1e-6) dirRight = new Vector3d(1, 0, 0);
                            dirRight = dirRight.GetNormal();

                            Point3d? hitRight = IntersectOneDirection(centerPt, dirRight, plRight);
                            if (hitRight != null)
                            {
                                Point3d newLoc = hitRight.Value + dirRight * rightExcess;
                                rightV.Location = new(newLoc.X, newLoc.Y, rightV.Location.Z);
                                sampleLineUpdated = true;
                            }
                            else { missRight++; }
                        }
                        else { noRight++; }
                    }

                    if (sampleLineUpdated) updated++;
                }

                tr.Commit();
                ed.WriteMessage($"\nCập nhật xong: {updated} sample lines. Không center: {noCenter}, không left vtx: {noLeft}, không right vtx: {noRight}, không giao trái: {missLeft}, không giao phải: {missRight}.");
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage("\nLỗi: " + ex.Message);
            }
        }

        private static Point3d? IntersectOneDirection(Point3d origin, Vector3d dir, Polyline boundary)
        {
            const double maxLen = 100000.0; // 100 km để đủ dài
            using var ray = new Line(origin, origin + dir * maxLen);
            var pts = new Point3dCollection();
            try { boundary.IntersectWith(ray, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero); }
            catch { return null; }
            if (pts.Count == 0) return null;
            double best = double.MaxValue; Point3d bestPt = Point3d.Origin;
            for (int i = 0; i < pts.Count; i++)
            {
                double d = (pts[i] - origin).DotProduct(dir);
                if (d > 1e-6 && d < best) { best = d; bestPt = pts[i]; }
            }
            return best == double.MaxValue ? null : bestPt;
        }
    }
}
