using System;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using System.Windows.Forms;
using System.Collections.Generic;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Gis.Map;
using Autodesk.Gis.Map.Platform;
using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;
using OSGeo.MapGuide;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using AcadRegion = Autodesk.AutoCAD.DatabaseServices.Region;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

[assembly: CommandClass(typeof(Civil3DCsharp.AT_ExportKmlCustom_Commands))]

namespace Civil3DCsharp
{
    public partial class AT_ExportKmlCustom_Commands
    {
        [CommandMethod("AT_Export_Kml_Custom")]
        public static void AT_ExportKmlCustom()
        {
            CommandGuard.Run("AT_Export_Kml_Custom", (doc, db, ed) =>
            {
                // 1. Kiểm tra và lấy hệ tọa độ của bản vẽ
                AcMapMap? map;
                try
                {
                    map = AcMapMap.GetCurrentMap();
                }
                catch (System.Exception ex)
                {
                    ed.WriteMessage($"\n[Lỗi] Không thể truy cập Map 3D engine: {ex.Message}");
                    return;
                }

                if (map == null)
                {
                    ed.WriteMessage("\n[Lỗi] Không tìm thấy bản đồ Map 3D đang hoạt động.");
                    return;
                }

                string sourceSrsWkt = map.GetMapSRS();
                if (string.IsNullOrEmpty(sourceSrsWkt) || sourceSrsWkt.Equals("Unitless", StringComparison.OrdinalIgnoreCase))
                {
                    ed.WriteMessage("\n[Cảnh báo] Bản vẽ chưa được gán Hệ tọa độ (Sử dụng lệnh MAPCSASSIGN). Vui lòng gán hệ tọa độ trước khi xuất sang KML.");
                    return;
                }

                string displaySrs = ResolveDisplaySrs(sourceSrsWkt);
                ed.WriteMessage($"\nHệ tọa độ bản vẽ nhận diện được: {displaySrs}");

                // 2. Hiển thị Form cấu hình (ghi nhớ cài đặt & cho phép chọn trước hoặc chọn sau)
                double standardWidth, blockWidth, hatchLineWidth, textWidth;
                KmlHatchExportMode hatchMode;
                int hatchOpacityPercent;
                bool respectCadTransparency, overrideTextColor;
                string customTextColorHex = string.Empty;
                List<ObjectId> selectedIds;

                using (var settingsForm = new ExportKmlSettingsForm(doc))
                {
                    DialogResult settingsResult = Application.ShowModalDialog(settingsForm);
                    if (settingsResult != DialogResult.OK || !settingsForm.FormAccepted)
                    {
                        ed.WriteMessage("\nĐã hủy lệnh.");
                        return;
                    }

                    standardWidth = settingsForm.StandardLineWidth;
                    blockWidth = settingsForm.BlockLineWidth;
                    hatchLineWidth = settingsForm.HatchLineWidth;
                    textWidth = settingsForm.TextLineWidth;
                    hatchMode = settingsForm.HatchMode;
                    hatchOpacityPercent = settingsForm.HatchOpacityPercent;
                    respectCadTransparency = settingsForm.RespectCadTransparency;
                    overrideTextColor = settingsForm.OverrideTextColor;
                    if (overrideTextColor)
                    {
                        var col = settingsForm.SelectedTextColor;
                        customTextColorHex = $"ff{col.B:x2}{col.G:x2}{col.R:x2}";
                    }
                    selectedIds = settingsForm.SelectedObjectIds;
                }

                // 3. Nếu chưa chọn đối tượng trong Form, cho người dùng quét chọn trên CAD
                if (selectedIds.Count == 0)
                {
                    var selOpts = new PromptSelectionOptions
                    {
                        MessageForAdding = "\nChọn các đối tượng (Curve, Polyline, Hatch, Solid, Region, CogoPoint, Block, XRef, Text, MText, Label) để xuất sang KML: "
                    };
                    PromptSelectionResult selRes = ed.GetSelection(selOpts);
                    if (selRes.Status != PromptStatus.OK || selRes.Value == null)
                    {
                        ed.WriteMessage("\nĐã hủy chọn đối tượng.");
                        return;
                    }
                    foreach (SelectedObject selObj in selRes.Value)
                    {
                        if (selObj != null) selectedIds.Add(selObj.ObjectId);
                    }
                }

                selectedIds = PersistentState.FilterAlive(selectedIds, db);
                if (selectedIds.Count == 0)
                {
                    ed.WriteMessage("\nKhông có đối tượng hợp lệ nào được chọn.");
                    return;
                }
                ExportKmlSettingsForm.LastSelectedIds = new List<ObjectId>(selectedIds);

                // 4. Hỏi đường dẫn lưu file KMZ / KML
                string filePath = PromptOutputFilePath(doc);
                if (string.IsNullOrEmpty(filePath))
                {
                    ed.WriteMessage("\nĐã hủy lưu file.");
                    return;
                }

                // 5. Tiền xử lý chữ/nhãn Civil 3D độc lập & chữ/thuộc tính bên trong Block/XRef
                var textIdsToProcess = new HashSet<ObjectId>();
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    CollectTextIds(tr, selectedIds, textIdsToProcess);
                    tr.Commit();
                }

                var textOutlinesCache = new Dictionary<ObjectId, List<List<Point3d>>>();
                var labelTextsCache = new Dictionary<ObjectId, string>();
                var labelLocationsCache = new Dictionary<ObjectId, Point3d>();
                var labelLeadersCache = new Dictionary<ObjectId, List<List<Point3d>>>();

                if (textIdsToProcess.Count > 0)
                {
                    ed.WriteMessage($"\nĐang tiền xử lý {textIdsToProcess.Count} đối tượng chữ/nhãn Civil 3D...");
                    PreprocessStandaloneTextsAndLabels(doc, db, textIdsToProcess,
                        textOutlinesCache, labelTextsCache, labelLocationsCache, labelLeadersCache);
                }

                var warnedXrefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<ObjectId, List<BlockTextExportItem>> blockTextsCache =
                    PreprocessBlockTexts(doc, selectedIds, overrideTextColor, customTextColorHex, warnedXrefs);

                // 6. Tạo cấu trúc KML và xuất hình học
                XNamespace ns = "http://www.opengis.net/kml/2.2";
                XElement documentNode = new XElement(ns + "Document",
                    new XElement(ns + "name", Path.GetFileNameWithoutExtension(filePath)),
                    new XElement(ns + "description", $"Xuất từ AutoCAD Civil 3D. Hệ tọa độ gốc: {displaySrs}"));
                XElement kmlRoot = new XElement(ns + "kml", new XAttribute("xmlns", ns.NamespaceName), documentNode);

                int successHatches = 0, successLines = 0, successPoints = 0, failed = 0;

                var factory = new MgCoordinateSystemFactory();
                var geoFactory = new MgGeometryFactory();
                MgCoordinateSystem? sourceSys = null, targetSys = null;
                MgCoordinateSystemTransform? transform = null;

                try
                {
                    sourceSys = CreateCoordinateSystem(factory, sourceSrsWkt);
                    targetSys = factory.CreateFromCode("LL84");
                    transform = factory.GetTransform(sourceSys, targetSys);

                    using Transaction tr = db.TransactionManager.StartTransaction();
                    int entityErrorWarnCount = 0;
                    foreach (ObjectId selId in selectedIds)
                    {
                        try
                        {
                            if (!(tr.GetObject(selId, OpenMode.ForRead) is AcadEntity ent)) continue;

                            // Với BlockReference, tầng lá Layer bên trong tự kiểm tra IsOff/IsFrozen
                            if (!(ent is BlockReference) && !IsEntityVisibleForExport(ent, tr, null)) continue;

                            if (ent is CogoPoint cogoPoint)
                            {
                                ExportCogoPoint(cogoPoint, tr, ns, documentNode, transform, geoFactory, ref successPoints, ref failed);
                            }
                            else if (ent is Autodesk.Civil.DatabaseServices.Label civLabel)
                            {
                                string colorHexLabel = overrideTextColor ? customTextColorHex : GetKmlColorString(civLabel, tr);
                                textOutlinesCache.TryGetValue(civLabel.ObjectId, out List<List<Point3d>>? cachedPoints);
                                labelTextsCache.TryGetValue(civLabel.ObjectId, out string? labelText);
                                if (string.IsNullOrEmpty(labelText)) labelText = $"Label_{civLabel.Handle}";

                                if (!labelLocationsCache.TryGetValue(civLabel.ObjectId, out Point3d labelLoc))
                                {
                                    try { labelLoc = civLabel.LabelLocation; }
                                    catch { try { labelLoc = civLabel.GeometricExtents.MinPoint; } catch { labelLoc = Point3d.Origin; } }
                                }
                                labelLeadersCache.TryGetValue(civLabel.ObjectId, out List<List<Point3d>>? leaderGeom);

                                ExportCivilLabel(civLabel, labelText, labelLoc, leaderGeom!, cachedPoints!, colorHexLabel,
                                    ns, documentNode, transform, geoFactory, ref successLines, ref successPoints, ref failed, textWidth);
                            }
                            else if (ent is Alignment alignment)
                            {
                                List<Point3d> points = GetPointsFromAlignment(alignment, tr);
                                string colorHexCurve = GetKmlColorString(alignment, tr);
                                if (colorHexCurve == "ffffffff" || colorHexCurve == "ff000000") colorHexCurve = "ff0000ff";
                                string alignName = string.IsNullOrEmpty(alignment.Name) ? $"Alignment_{alignment.Handle}" : alignment.Name;
                                ExportGeometryList(points, alignName, colorHexCurve, ns, documentNode, transform, geoFactory, ref successLines, ref failed, standardWidth);
                            }
                            else if (ent is Curve curve)
                            {
                                List<Point3d> points = GetPointsFromCurve(curve, tr);
                                ExportGeometryList(points, $"{ent.GetType().Name}_{ent.Handle}", GetKmlColorString(curve, tr),
                                    ns, documentNode, transform, geoFactory, ref successLines, ref failed, standardWidth);
                            }
                            else if (ent is Hatch hatch)
                            {
                                string patName = SafeGetHatchPatternName(hatch);
                                string hatchName = string.IsNullOrEmpty(patName) ? $"Hatch_{hatch.Handle}" : $"{patName}_{hatch.Handle}";
                                ExportHatchEnhanced(hatch, hatchName, tr, null, hatchMode, hatchOpacityPercent,
                                    respectCadTransparency, hatchLineWidth, ns, documentNode, transform, geoFactory,
                                    ref successHatches, ref successLines, ref failed);
                            }
                            else if (ent is Solid || ent is Face)
                            {
                                ExportSolidOrFacePolygon(ent, $"{ent.GetType().Name}_{ent.Handle}", tr, null,
                                    hatchOpacityPercent, respectCadTransparency, standardWidth, ns, documentNode,
                                    transform, geoFactory, ref successHatches, ref failed);
                            }
                            else if (ent is AcadRegion region)
                            {
                                ExportRegionEntity(region, $"Region_{region.Handle}", tr, null, standardWidth, ns,
                                    documentNode, transform, geoFactory, ref successLines, ref failed);
                            }
                            else if (ent is Leader leader)
                            {
                                var points = new List<Point3d>();
                                for (int i = 0; i < leader.NumVertices; i++) points.Add(leader.VertexAt(i));
                                ExportGeometryList(points, $"{ent.GetType().Name}_{ent.Handle}", GetKmlColorString(leader, tr),
                                    ns, documentNode, transform, geoFactory, ref successLines, ref failed, standardWidth);
                            }
                            else if (ent is MLeader mLeader)
                            {
                                string colorHex = GetKmlColorString(mLeader, tr);
                                foreach (int ldrIdx in mLeader.GetLeaderIndexes())
                                    foreach (int lineIdx in mLeader.GetLeaderLineIndexes(ldrIdx))
                                        ExportGeometryList(GetMLeaderVertices(mLeader, lineIdx),
                                            $"{ent.GetType().Name}_{ent.Handle}_{ldrIdx}_{lineIdx}", colorHex,
                                            ns, documentNode, transform, geoFactory, ref successLines, ref failed, standardWidth);
                            }
                            else if (ent is DBText dbText)
                            {
                                string colorHexText = overrideTextColor ? customTextColorHex : GetKmlColorString(dbText, tr);
                                textOutlinesCache.TryGetValue(dbText.ObjectId, out List<List<Point3d>>? cachedPoints);
                                ExportTextAsVector(cachedPoints, dbText.TextString, colorHexText, ns, documentNode,
                                    transform, geoFactory, ref successLines, ref failed, textWidth, fallbackPoint: dbText.Position);
                            }
                            else if (ent is MText mText)
                            {
                                string colorHexText = overrideTextColor ? customTextColorHex : GetKmlColorString(mText, tr);
                                string cleanTxt = StripMTextFormatting(string.IsNullOrEmpty(mText.Text) ? mText.Contents : mText.Text);
                                textOutlinesCache.TryGetValue(mText.ObjectId, out List<List<Point3d>>? cachedPoints);
                                ExportTextAsVector(cachedPoints, cleanTxt, colorHexText, ns, documentNode,
                                    transform, geoFactory, ref successLines, ref failed, textWidth, fallbackPoint: mText.Location);
                            }
                            else if (ent is BlockReference blockRef)
                            {
                                var ancestorBtrs = new HashSet<ObjectId>();
                                ProcessBlockReference(blockRef, tr, transform, geoFactory, ns, documentNode, null, ancestorBtrs,
                                    hatchMode, hatchOpacityPercent, respectCadTransparency, blockWidth, hatchLineWidth, warnedXrefs,
                                    ref successHatches, ref successLines, ref successPoints, ref failed);

                                if (blockTextsCache.TryGetValue(blockRef.ObjectId, out List<BlockTextExportItem>? blockTexts))
                                {
                                    foreach (BlockTextExportItem item in blockTexts)
                                    {
                                        ExportTextAsVector(item.Outlines, item.Text, item.ColorHex, ns, documentNode,
                                            transform, geoFactory, ref successLines, ref failed, textWidth, fallbackPoint: item.FallbackPosition);
                                    }
                                }
                            }
                        }
                        catch (System.Exception exEnt)
                        {
                            failed++;
                            if (entityErrorWarnCount < 5)
                            {
                                ed.WriteMessage($"\n[Cảnh báo] Bỏ qua đối tượng {selId}: {exEnt.Message}");
                                entityErrorWarnCount++;
                            }
                        }
                    }
                    tr.Commit();
                }
                finally
                {
                    try { transform?.Dispose(); } catch { }
                    try { sourceSys?.Dispose(); } catch { }
                    try { targetSys?.Dispose(); } catch { }
                    try { factory.Dispose(); } catch { }
                    try { geoFactory.Dispose(); } catch { }
                }

                foreach (string xrefWarn in warnedXrefs)
                {
                    ed.WriteMessage($"\n[Cảnh báo] {xrefWarn}");
                }

                // 7. Ghi file KMZ / KML & báo cáo kết quả
                SaveAndLaunchKml(filePath, kmlRoot, ed, successHatches, successLines, successPoints, failed);
            });
        }

        private static string ResolveDisplaySrs(string sourceSrsWkt)
        {
            MgCoordinateSystemFactory? tempFactory = null;
            try
            {
                tempFactory = new MgCoordinateSystemFactory();
                string csCode = tempFactory.ConvertWktToCoordinateSystemCode(sourceSrsWkt);
                if (!string.IsNullOrEmpty(csCode)) return csCode;
            }
            catch { }
            finally
            {
                try { tempFactory?.Dispose(); } catch { }
            }
            return sourceSrsWkt;
        }

        private static string PromptOutputFilePath(Autodesk.AutoCAD.ApplicationServices.Document doc)
        {
            using var sfd = new SaveFileDialog
            {
                Filter = "KMZ Files (*.kmz)|*.kmz|KML Files (*.kml)|*.kml",
                FilterIndex = ExportKmlSettingsForm.LastFilterIndex,
                Title = "Lưu file KMZ hoặc KML",
                FileName = Path.GetFileNameWithoutExtension(doc.Name) + "_GoogleEarth" +
                           (ExportKmlSettingsForm.LastFilterIndex == 2 ? ".kml" : ".kmz")
            };

            if (!string.IsNullOrEmpty(ExportKmlSettingsForm.LastSaveDirectory) &&
                Directory.Exists(ExportKmlSettingsForm.LastSaveDirectory))
            {
                sfd.InitialDirectory = ExportKmlSettingsForm.LastSaveDirectory;
            }

            if (sfd.ShowDialog() == DialogResult.OK)
            {
                ExportKmlSettingsForm.LastSaveDirectory = Path.GetDirectoryName(sfd.FileName) ?? string.Empty;
                ExportKmlSettingsForm.LastFilterIndex = sfd.FilterIndex;
                return sfd.FileName;
            }
            return string.Empty;
        }

        private static void PreprocessStandaloneTextsAndLabels(
            Autodesk.AutoCAD.ApplicationServices.Document doc,
            Database db,
            HashSet<ObjectId> textIdsToProcess,
            Dictionary<ObjectId, List<List<Point3d>>> textOutlinesCache,
            Dictionary<ObjectId, string> labelTextsCache,
            Dictionary<ObjectId, Point3d> labelLocationsCache,
            Dictionary<ObjectId, List<List<Point3d>>> labelLeadersCache)
        {
            using Transaction tempTr = db.TransactionManager.StartTransaction();
            foreach (ObjectId textId in textIdsToProcess)
            {
                try
                {
                    DBObject obj = tempTr.GetObject(textId, OpenMode.ForRead);
                    if (obj is Autodesk.Civil.DatabaseServices.Label civLabel)
                    {
                        ProcessCivilLabel(civLabel, tempTr, out string labelText, out Point3d labelLoc,
                            out _, out List<List<Point3d>> leaderGeom);
                        labelTextsCache[textId] = labelText;
                        labelLocationsCache[textId] = labelLoc;
                        labelLeadersCache[textId] = leaderGeom;
                    }
                    else if (obj is AcadEntity textEnt)
                    {
                        textOutlinesCache[textId] = BuildVectorTextOutlines(textEnt, tempTr, null);
                    }
                }
                catch { }
            }
            tempTr.Commit();
        }

        private static void ExportCogoPoint(
            CogoPoint cogoPoint, Transaction tr, XNamespace ns, XElement documentNode,
            MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            ref int successPoints, ref int failed)
        {
            Point3d? wgsPt = TransformPoint(cogoPoint.Location, transform, geoFactory);
            if (!wgsPt.HasValue) { failed++; return; }

            string name = string.IsNullOrEmpty(cogoPoint.PointName) ? $"Point_{cogoPoint.PointNumber}" : cogoPoint.PointName;
            documentNode.Add(new XElement(ns + "Placemark",
                new XElement(ns + "name", name),
                new XElement(ns + "description", $"CogoPoint #{cogoPoint.PointNumber}\nMô tả: {cogoPoint.RawDescription ?? ""}"),
                new XElement(ns + "Style", new XElement(ns + "IconStyle",
                    new XElement(ns + "color", GetKmlColorString(cogoPoint, tr)),
                    new XElement(ns + "scale", "1.2"))),
                new XElement(ns + "Point", new XElement(ns + "coordinates",
                    $"{wgsPt.Value.X:F8},{wgsPt.Value.Y:F8},{wgsPt.Value.Z:F3}"))));
            successPoints++;
        }

        private static void SaveAndLaunchKml(
            string filePath, XElement kmlRoot, Editor ed,
            int successHatches, int successLines, int successPoints, int failed)
        {
            string extension = Path.GetExtension(filePath);
            if (extension.Equals(".kmz", StringComparison.OrdinalIgnoreCase))
            {
                using (var fs = new FileStream(filePath, FileMode.Create))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    ZipArchiveEntry entry = zip.CreateEntry("doc.kml");
                    using Stream entryStream = entry.Open();
                    kmlRoot.Save(entryStream);
                }
                ed.WriteMessage("\n\n======================================");
                ed.WriteMessage("\n[Thành công] Đã xuất bản vẽ sang KMZ!");
            }
            else
            {
                kmlRoot.Save(filePath);
                ed.WriteMessage("\n\n======================================");
                ed.WriteMessage("\n[Thành công] Đã xuất bản vẽ sang KML!");
            }

            ed.WriteMessage($"\n  - Đường dẫn: {filePath}");
            ed.WriteMessage($"\n  - Số đối tượng Hatch / Vùng tô: {successHatches}");
            ed.WriteMessage($"\n  - Số đối tượng hình học / nét vẽ: {successLines}");
            ed.WriteMessage($"\n  - Số điểm CogoPoint: {successPoints}");
            if (failed > 0) ed.WriteMessage($"\n  - Số đối tượng thất bại: {failed}");
            ed.WriteMessage("\n======================================");

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = filePath,
                    UseShellExecute = true
                });
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n[Cảnh báo] Không thể tự động mở file: {ex.Message}");
            }
        }
    }
}
