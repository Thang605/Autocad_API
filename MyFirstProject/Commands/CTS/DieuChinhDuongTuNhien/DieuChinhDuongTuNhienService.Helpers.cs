using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;
using Civil3DCsharp;
using MyFirstProject.Extensions;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;
using Section = Autodesk.Civil.DatabaseServices.Section;

namespace MyFirstProject.Commands.CTS.DieuChinhDuongTuNhien
{
    internal static partial class DieuChinhDuongTuNhienService
    {
        private static void ProcessSectionToBreakline(Transaction tr, Section section, SampleLine sampleLine,
            SectionView sectionView, CivSurface sourceSurface, Alignment alignment, BlockTable bt)
        {
            try
            {
                // Create polyline from section points
                SectionPointCollection sectionPoints = section.SectionPoints;
                if (sectionPoints.Count < 2)
                {
                    A.Ed.WriteMessage($"\nSection tại station {sampleLine.Station:F3} không có đủ điểm để tạo polyline.");
                    return;
                }

                // Create polyline from section points using the same method as AT_PolylineFromSection
                Polyline? sectionPolyline = CreatePolylineFromSection(sectionView, sectionPoints);
                if (sectionPolyline == null)
                {
                    A.Ed.WriteMessage($"\nKhông thể tạo polyline từ section tại station {sampleLine.Station:F3}.");
                    return;
                }

                // Transform polyline vertices to world coordinates
                double station = sampleLine.Station;
                List<Point3d> adjustedPoints = TransformPolylineVertices(sectionView, sectionPolyline, station, alignment);

                if (adjustedPoints.Count < 2)
                {
                    A.Ed.WriteMessage($"\nKhông đủ điểm để tạo 3D polyline tại station {station:F3}.");
                    sectionPolyline.Dispose();
                    return;
                }

                // Create 3D Polyline from adjusted points
                Point3dCollection point3dCollection = new Point3dCollection();
                foreach (Point3d point in adjustedPoints)
                {
                    point3dCollection.Add(point);
                }

                Polyline3d polyline3d = new Polyline3d(Poly3dType.SimplePoly, point3dCollection, false);
                polyline3d.ColorIndex = 3; // Green color for reference sections
                polyline3d.Layer = "0";

                // Add 3D polyline to drawing
                BlockTableRecord? modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;
                if (modelSpace == null)
                {
                    A.Ed.WriteMessage("\nKhông thể truy cập Model Space để ghi.");
                    sectionPolyline.Dispose();
                    polyline3d.Dispose();
                    return;
                }

                ObjectId polyline3dId = modelSpace.AppendEntity(polyline3d);
                tr.AddNewlyCreatedDBObject(polyline3d, true);

                A.Ed.WriteMessage($"\nĐã tạo 3D polyline tại station {station:F3} với {adjustedPoints.Count} điểm.");

                // Add 3D polyline as breakline to surface
                try
                {
                    ObjectIdCollection breaklineIds = new ObjectIdCollection();
                    breaklineIds.Add(polyline3dId);

                    sourceSurface.BreaklinesDefinition.AddStandardBreaklines(breaklineIds, 15.0, 100.0, 1.0, 0.0);

                    A.Ed.WriteMessage($"\nĐã thêm 3D polyline tại station {station:F3} làm breakline vào surface '{sourceSurface.Name}'.");
                }
                catch (System.Exception ex)
                {
                    A.Ed.WriteMessage($"\nLỗi khi thêm breakline tại station {station:F3}: {ex.Message}");
                }

                // Clean up the temporary 2D polyline
                sectionPolyline.Dispose();
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi xử lý section tại station {sampleLine.Station:F3}: {ex.Message}");
            }
        }

        private static Polyline? CreatePolylineFromSection(SectionView sectionView, SectionPointCollection sectionPoints)
        {
            try
            {
                // Get section view location
                Point3d sectionViewLocation = sectionView.Location;

                // Temporarily disable automatic elevation range to get proper datum
                bool wasElevationAutomatic = sectionView.IsElevationRangeAutomatic;
                try
                {
                    sectionView.IsElevationRangeAutomatic = false;
                    double elevationDatum = sectionView.ElevationMin;

                    Polyline polyline = new();
                    int vertexIndex = 0;

                    foreach (SectionPoint sectionPoint in sectionPoints)
                    {
                        Point3d sectionLocation = sectionPoint.Location;

                        // Convert section coordinates to drawing coordinates
                        double x = sectionViewLocation.X + sectionLocation.X;
                        double y = sectionViewLocation.Y + (sectionLocation.Y - elevationDatum);

                        polyline.AddVertexAt(vertexIndex, new Point2d(x, y), 0, 0, 0);
                        vertexIndex++;
                    }

                    return polyline;
                }
                finally
                {
                    // Restore original elevation range setting
                    sectionView.IsElevationRangeAutomatic = wasElevationAutomatic;
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi tạo polyline từ section: {ex.Message}");
                return null;
            }
        }

        private static List<Point3d> TransformPolylineVertices(SectionView sectionView, Polyline polyline,
            double station, Alignment alignment)
        {
            if (sectionView == null || polyline == null || alignment == null)
            {
                throw new ArgumentNullException("Invalid parameters for coordinate transformation");
            }

            var worldPoints = new List<Point3d>();

            try
            {
                // Get section view location and datum elevation
                Point3d sectionViewLocation = sectionView.Location;
                bool wasElevationAutomatic = sectionView.IsElevationRangeAutomatic;

                try
                {
                    sectionView.IsElevationRangeAutomatic = false;
                    double elevationDatum = sectionView.ElevationMin;

                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        Point2d vertex = polyline.GetPoint2dAt(i);

                        // Calculate offset and elevation from section view coordinates
                        double offset = vertex.X - sectionViewLocation.X;
                        double elevation = vertex.Y - sectionViewLocation.Y + elevationDatum;

                        // Transform to world coordinates using alignment
                        double easting = 0, northing = 0;
                        alignment.PointLocation(station, offset, ref easting, ref northing);

                        worldPoints.Add(new Point3d(easting, northing, elevation));
                    }
                }
                finally
                {
                    // Restore original elevation range setting
                    sectionView.IsElevationRangeAutomatic = wasElevationAutomatic;
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi trong quá trình chuyển đổi tọa độ: {ex.Message}");
                throw;
            }

            return worldPoints;
        }
    }
}
