using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Autodesk.AutoCAD.Runtime;
using Acad = Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;

using Civil = Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using Autodesk.Civil.Runtime;
using Autodesk.Civil.Settings;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Civil.ApplicationServices;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;
using Section = Autodesk.Civil.DatabaseServices.Section;
using Autodesk.Civil;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Civil3DCsharp;
using MyFirstProject.Extensions;

namespace MyFirstProject.Commands.CTS.DieuChinhDuongTuNhien
{
    internal static partial class DieuChinhDuongTuNhienService
    {
        public static void Execute()
        {
            // start transaction
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                UserInput UI = new();
                UtilitiesCAD CAD = new();
                UtilitiesC3D C3D = new();

                // Step 1: Choose section directly
                A.Ed.WriteMessage("\nChọn section của cọc cần hiệu chỉnh:");
                PromptEntityOptions peo = new("\nChọn section của cọc cần hiệu chỉnh: ");
                peo.SetRejectMessage("\nĐối tượng được chọn không phải là section.");
                peo.AddAllowedClass(typeof(Section), true);

                PromptEntityResult per = A.Ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK)
                {
                    A.Ed.WriteMessage("\nĐã hủy lệnh.");
                    return;
                }

                ObjectId sectionId = per.ObjectId;
                Section? section = tr.GetObject(sectionId, OpenMode.ForRead) as Section;
                if (section == null)
                {
                    A.Ed.WriteMessage("\nKhông thể lấy thông tin section.");
                    return;
                }

                // Step 2: Get section view from section and find source surface, sample line group
                BlockTable? bt = tr.GetObject(A.Db.BlockTableId, OpenMode.ForRead) as BlockTable;
                if (bt == null)
                {
                    A.Ed.WriteMessage("\nKhông thể truy cập Block Table.");
                    return;
                }

                FindTargetSectionViewContext(
                    tr,
                    sectionId,
                    out SectionView? sectionView,
                    out SampleLine? currentSampleLine,
                    out SampleLineGroup? sampleLineGroup,
                    out CivSurface? sourceSurface);

                if (sectionView == null || currentSampleLine == null || sampleLineGroup == null)
                {
                    A.Ed.WriteMessage("\nKhông tìm thấy section view chứa section này.");
                    return;
                }

                if (sourceSurface == null)
                {
                    A.Ed.WriteMessage("\nKhông tìm thấy surface nguồn của section này.");
                    A.Ed.WriteMessage("\nVui lòng sử dụng lệnh với surface được chọn thủ công.");
                    return;
                }

                // Get parent alignment
                ObjectId alignmentId = currentSampleLine.GetParentAlignmentId();
                Alignment? alignment = tr.GetObject(alignmentId, OpenMode.ForRead) as Alignment;
                if (alignment == null)
                {
                    A.Ed.WriteMessage("\nKhông thể lấy thông tin alignment.");
                    return;
                }

                // Step 2.1: Find previous and next sample lines/sections
                double currentStation = currentSampleLine.Station;
                A.Ed.WriteMessage($"\nStation hiện tại: {currentStation:F3}");

                SampleLine? previousSampleLine = null;
                SampleLine? nextSampleLine = null;
                Section? previousSection = null;
                Section? nextSection = null;

                // Get all sample lines in the group and sort by station
                ObjectIdCollection sampleLineIds = sampleLineGroup.GetSampleLineIds();
                var sampleLinesWithStations = new List<(ObjectId id, double station, SampleLine sampleLine)>();

                foreach (ObjectId slId in sampleLineIds)
                {
                    try
                    {
                        SampleLine? sl = tr.GetObject(slId, OpenMode.ForRead) as SampleLine;
                        if (sl != null)
                        {
                            sampleLinesWithStations.Add((slId, sl.Station, sl));
                        }
                    }
                    catch
                    {
                        continue;
                    }
                }

                // Sort by station
                sampleLinesWithStations.Sort((a, b) => a.station.CompareTo(b.station));

                // Find previous and next sample lines
                for (int i = 0; i < sampleLinesWithStations.Count; i++)
                {
                    if (Math.Abs(sampleLinesWithStations[i].station - currentStation) < 0.001)
                    {
                        // Found current sample line
                        if (i > 0)
                        {
                            previousSampleLine = sampleLinesWithStations[i - 1].sampleLine;
                            A.Ed.WriteMessage($"\nĐã tìm thấy sample line trước: Station {previousSampleLine.Station:F3}");
                        }
                        if (i < sampleLinesWithStations.Count - 1)
                        {
                            nextSampleLine = sampleLinesWithStations[i + 1].sampleLine;
                            A.Ed.WriteMessage($"\nĐã tìm thấy sample line sau: Station {nextSampleLine.Station:F3}");
                        }
                        break;
                    }
                }

                if (previousSampleLine == null && nextSampleLine == null)
                {
                    A.Ed.WriteMessage("\nKhông tìm thấy sample line trước hoặc sau để tham chiếu.");
                    return;
                }

                // Get sections for previous and next sample lines
                SectionSourceCollection sources = sampleLineGroup.GetSectionSources();
                foreach (SectionSource source in sources)
                {
                    try
                    {
                        if (sourceSurface != null && source.SourceId == sourceSurface.ObjectId)
                        {
                            if (previousSampleLine != null)
                            {
                                try
                                {
                                    ObjectId prevSectionId = previousSampleLine.GetSectionId(source.SourceId);
                                    previousSection = tr.GetObject(prevSectionId, OpenMode.ForRead) as Section;
                                    if (previousSection != null)
                                    {
                                        A.Ed.WriteMessage($"\nĐã tìm thấy section trước với {previousSection.SectionPoints.Count} điểm.");
                                    }
                                }
                                catch
                                {
                                    A.Ed.WriteMessage("\nKhông thể lấy section của sample line trước.");
                                }
                            }

                            if (nextSampleLine != null)
                            {
                                try
                                {
                                    ObjectId nextSectionId = nextSampleLine.GetSectionId(source.SourceId);
                                    nextSection = tr.GetObject(nextSectionId, OpenMode.ForRead) as Section;
                                    if (nextSection != null)
                                    {
                                        A.Ed.WriteMessage($"\nĐã tìm thấy section sau với {nextSection.SectionPoints.Count} điểm.");
                                    }
                                }
                                catch
                                {
                                    A.Ed.WriteMessage("\nKhông thể lấy section của sample line sau.");
                                }
                            }
                            break;
                        }
                    }
                    catch
                    {
                        continue;
                    }
                }

                // Step 2.2: Create polylines from previous and next sections and add to surface
                if (previousSection != null && previousSampleLine != null)
                {
                    A.Ed.WriteMessage("\n=== Xử lý section trước ===");
                    ProcessSectionToBreakline(tr, previousSection, previousSampleLine, sectionView, sourceSurface, alignment, bt);
                }

                if (nextSection != null && nextSampleLine != null)
                {
                    A.Ed.WriteMessage("\n=== Xử lý section sau ===");
                    ProcessSectionToBreakline(tr, nextSection, nextSampleLine, sectionView, sourceSurface, alignment, bt);
                }

                A.Ed.WriteMessage("\n=== Hoàn thành xử lý section tham chiếu ===");

                // Step 3: Choose existing polyline (created by AT_PolylineFromSection)
                A.Ed.WriteMessage("\nChọn polyline đã chỉnh sửa (tạo bởi lệnh AT_PolylineFromSection):");
                PromptEntityOptions polylinePeo = new("\nChọn polyline: ");
                polylinePeo.SetRejectMessage("\nĐối tượng được chọn không phải là polyline.");
                polylinePeo.AddAllowedClass(typeof(Polyline), true);

                PromptEntityResult polylinePer = A.Ed.GetEntity(polylinePeo);
                if (polylinePer.Status != PromptStatus.OK)
                {
                    A.Ed.WriteMessage("\nĐã hủy lệnh.");
                    return;
                }

                ObjectId polylineId = polylinePer.ObjectId;
                Polyline? selectedPolyline = tr.GetObject(polylineId, OpenMode.ForRead) as Polyline;
                if (selectedPolyline == null)
                {
                    A.Ed.WriteMessage("\nKhông thể lấy thông tin polyline.");
                    return;
                }

                A.Ed.WriteMessage($"\nĐã chọn polyline với {selectedPolyline.NumberOfVertices} điểm.");
                A.Ed.WriteMessage($"\nSẽ thêm 3D polyline vào surface: '{sourceSurface.Name}'");

                // Step 4: Transform polyline vertices to world coordinates
                double station = currentSampleLine.Station;
                List<Point3d> adjustedPoints = TransformPolylineVertices(sectionView, selectedPolyline, station, alignment);

                if (adjustedPoints.Count < 2)
                {
                    A.Ed.WriteMessage("\nKhông đủ điểm để tạo 3D polyline (cần ít nhất 2 điểm).");
                    return;
                }

                // Step 5: Create 3D Polyline from adjusted points
                Point3dCollection point3dCollection = new Point3dCollection();
                foreach (Point3d point in adjustedPoints)
                {
                    point3dCollection.Add(point);
                }

                Polyline3d polyline3d = new Polyline3d(Poly3dType.SimplePoly, point3dCollection, false);
                polyline3d.ColorIndex = 2; // Yellow color for visibility
                polyline3d.Layer = "0";

                // Add 3D polyline to drawing
                BlockTableRecord? modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;
                if (modelSpace == null)
                {
                    A.Ed.WriteMessage("\nKhông thể truy cập Model Space để ghi.");
                    return;
                }

                ObjectId polyline3dId = modelSpace.AppendEntity(polyline3d);
                tr.AddNewlyCreatedDBObject(polyline3d, true);

                A.Ed.WriteMessage($"\nĐã tạo 3D polyline với {adjustedPoints.Count} điểm.");

                // Step 6: Add 3D polyline as breakline to the source surface
                try
                {
                    ObjectIdCollection breaklineIds = new ObjectIdCollection();
                    breaklineIds.Add(polyline3dId);

                    // Parameters matching Civil 3D dialog:
                    // weedingDistance: 15.00m, supplementingDistance: 100.000m,
                    // midOrdinateDistance: 1.000m, weedingAngle: 0 degrees
                    sourceSurface.BreaklinesDefinition.AddStandardBreaklines(breaklineIds, 15.0, 100.0, 1.0, 0.0);

                    A.Ed.WriteMessage($"\nĐã thêm 3D polyline làm breakline vào surface '{sourceSurface.Name}'.");
                    A.Ed.WriteMessage("\nSurface sẽ được cập nhật tự động để phản ánh thay đổi.");
                }
                catch (System.Exception ex)
                {
                    A.Ed.WriteMessage($"\nLỗi khi thêm breakline vào surface: {ex.Message}");
                    A.Ed.WriteMessage("\n3D polyline đã được tạo nhưng chưa thêm vào surface.");
                }

                A.Ed.WriteMessage($"\nĐã hoàn thành điều chỉnh đường tự nhiên cho surface '{sourceSurface.Name}'.");

                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage($"\nLỗi AutoCAD: {e.Message}");
                A.Ed.WriteMessage($"\nError Code: {e.ErrorStatus}");
                tr.Abort();
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi hệ thống: {ex.Message}");
                A.Ed.WriteMessage($"\nStack trace: {ex.StackTrace}");
                tr.Abort();
            }
        }

        private static void FindTargetSectionViewContext(
            Transaction tr,
            ObjectId sectionId,
            out SectionView? sectionView,
            out SampleLine? currentSampleLine,
            out SampleLineGroup? sampleLineGroup,
            out CivSurface? sourceSurface)
        {
            sectionView = null;
            currentSampleLine = null;
            sampleLineGroup = null;
            sourceSurface = null;

            CivilDocument cdoc = CivilDocument.GetCivilDocument(A.Db);
            var checkedSampleLineIds = new HashSet<ObjectId>();

            foreach (ObjectId alignId in cdoc.GetAlignmentIds())
            {
                if (alignId.IsNull || alignId.IsErased) continue;
                if (tr.GetObject(alignId, OpenMode.ForRead) is not Alignment align) continue;

                foreach (ObjectId slgId in align.GetSampleLineGroupIds())
                {
                    if (slgId.IsNull || slgId.IsErased) continue;
                    if (tr.GetObject(slgId, OpenMode.ForRead) is not SampleLineGroup slGroup) continue;

                    SectionSourceCollection sectionSources = slGroup.GetSectionSources();
                    foreach (ObjectId svId in GetGroupSectionViewIds(slGroup))
                    {
                        if (TryMatchSectionView(tr, svId, sectionId, sectionSources, checkedSampleLineIds,
                            out sectionView, out currentSampleLine, out sourceSurface))
                        {
                            sampleLineGroup = slGroup;
                            return;
                        }
                    }
                }
            }
        }

        private static List<ObjectId> GetGroupSectionViewIds(SampleLineGroup slGroup)
        {
            var result = new List<ObjectId>();
            try
            {
                foreach (SectionViewGroup svg in slGroup.SectionViewGroups)
                {
                    foreach (ObjectId svId in svg.GetSectionViewIds())
                        result.Add(svId);
                }
            }
            catch
            {
                // Skip inaccessible section view groups
            }

            try
            {
                if (slGroup.IndividualSectionViewGroup != null)
                {
                    foreach (ObjectId svId in slGroup.IndividualSectionViewGroup.GetSectionViewIds())
                        result.Add(svId);
                }
            }
            catch
            {
                // Skip inaccessible individual section view group
            }

            return result;
        }

        private static bool TryMatchSectionView(
            Transaction tr,
            ObjectId svId,
            ObjectId sectionId,
            SectionSourceCollection sectionSources,
            HashSet<ObjectId> checkedSampleLineIds,
            out SectionView? sectionView,
            out SampleLine? currentSampleLine,
            out CivSurface? sourceSurface)
        {
            sectionView = null;
            currentSampleLine = null;
            sourceSurface = null;

            if (svId.IsNull || svId.IsErased) return false;
            if (tr.GetObject(svId, OpenMode.ForRead) is not SectionView sv) return false;

            ObjectId svSampleLineId = sv.SampleLineId;
            if (svSampleLineId.IsNull || svSampleLineId.IsErased) return false;
            if (!checkedSampleLineIds.Add(svSampleLineId)) return false;

            if (tr.GetObject(svSampleLineId, OpenMode.ForRead) is not SampleLine sl) return false;

            foreach (SectionSource source in sectionSources)
            {
                try
                {
                    if (sl.GetSectionId(source.SourceId) != sectionId) continue;

                    sectionView = tr.GetObject(svId, OpenMode.ForWrite) as SectionView;
                    currentSampleLine = sl;

                    try
                    {
                        if (tr.GetObject(source.SourceId, OpenMode.ForWrite) is CivSurface surf)
                        {
                            sourceSurface = surf;
                            A.Ed.WriteMessage($"\nĐã tìm thấy surface nguồn: '{surf.Name}'");
                        }
                    }
                    catch
                    {
                        // Surface might not be accessible or valid
                    }
                    return sectionView != null;
                }
                catch
                {
                    continue;
                }
            }

            return false;
        }
    }
}
