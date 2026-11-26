using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Civil_Tool_2;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using Exception = System.Exception;

[assembly: CommandClass(typeof(Civil3DCsharp.CTC_Xuat_Solid_Tu_Corridor_Commands))]

namespace Civil3DCsharp
{
    public partial class CTC_Xuat_Solid_Tu_Corridor_Commands
    {
        private const string REG_APP_NAME = "CORRIDOR_EXTRACT_SOLIDS";

        private static readonly HashSet<char> InvalidLayerChars = new()
        {
            '<', '>', '/', '\\', '"', ':', ';', '?', '*', '|', '=', '`', ','
        };

        private sealed class ExportRequest
        {
            public ObjectId SourceCorridorId { get; init; }
            public OutputObjectType ObjectType { get; init; }
            public OutputDestination Destination { get; init; }
            public ExportCorridorSolidsParams SolidsParams { get; init; } = new();
            public List<string> IncludedCodes { get; init; } = new();
            public bool FilterCodes { get; init; }
            public string OutputFilePath { get; init; } = string.Empty;
            public bool AttachXData { get; init; }
            public bool OpenAfterExport { get; init; }
            public bool OpenFolderAfterExport { get; init; }
        }

        private sealed class ExportStats
        {
            public int SolidCount { get; set; }
            public int BodyCount { get; set; }
            public int TotalEntities { get; set; }
        }

        [CommandMethod("CTC_Xuat_Solid_Tu_Corridor")]
        public static void CTC_Xuat_Solid_Tu_Corridor()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var db = doc.Database;
            var ed = doc.Editor;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n  CTC_Xuat_Solid_Tu_Corridor: XUẤT SOLID TỪ CORRIDOR");
            ed.WriteMessage("\n=======================================================\n");

            using var form = new ExtractCorridorSolidsForm(db);
            var dialogResult = Application.ShowModalDialog(form);
            if (dialogResult != DialogResult.OK || !form.FormAccepted || form.SelectedCorridorId.IsNull)
            {
                ed.WriteMessage("\n[Hủy bỏ] Thao tác xuất 3D Solid từ Corridor đã được hủy.");
                return;
            }

            var req = BuildExportRequest(form);
            if (req.Destination != OutputDestination.InsertIntoCurrentDrawing && IsFileOpenInAutoCad(req.OutputFilePath))
            {
                ed.WriteMessage($"\n❌ Lỗi: File đích '{req.OutputFilePath}' đang được mở trong AutoCAD. Vui lòng đóng file hoặc chọn file khác.");
                return;
            }

            var previousCursor = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            var sw = Stopwatch.StartNew();
            bool shouldOpenOutputs = false;

            try
            {
                using Transaction tr = db.TransactionManager.StartTransaction();
                try
                {
                    if (tr.GetObject(req.SourceCorridorId, OpenMode.ForRead) is not Corridor sourceCorridor)
                    {
                        ed.WriteMessage("\n❌ Lỗi: Không thể truy xuất đối tượng Corridor đã chọn.");
                        tr.Abort();
                        return;
                    }

                    PrintStartSummary(ed, sourceCorridor, req);

                    ExportStats? stats = req.Destination switch
                    {
                        OutputDestination.InsertIntoCurrentDrawing => ExecuteInsertIntoCurrentDrawing(db, tr, ed, sourceCorridor, req),
                        OutputDestination.AddToExistingDrawing => ExecuteAddToExistingDrawing(ed, sourceCorridor, req),
                        _ => ExecuteAddToNewDrawing(ed, sourceCorridor, req)
                    };

                    if (stats == null)
                    {
                        tr.Abort();
                        return;
                    }

                    tr.Commit();
                    sw.Stop();
                    PrintCompletionSummary(ed, sourceCorridor.Name, req, stats, sw.Elapsed.TotalSeconds);
                    shouldOpenOutputs = req.Destination != OutputDestination.InsertIntoCurrentDrawing && stats.TotalEntities > 0;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception eCad)
                {
                    ed.WriteMessage($"\n❌ Lỗi AutoCAD: {eCad.Message}\n{eCad.StackTrace}");
                    tr.Abort();
                }
                catch (Exception ex)
                {
                    ed.WriteMessage($"\n❌ Lỗi hệ thống: {ex.Message}\n{ex.StackTrace}");
                    tr.Abort();
                }
            }
            finally
            {
                Cursor.Current = previousCursor;
            }

            if (shouldOpenOutputs)
            {
                OpenExportedOutputs(ed, req);
            }
        }

        private static ExportRequest BuildExportRequest(ExtractCorridorSolidsForm form)
        {
            var solidsParams = new ExportCorridorSolidsParams
            {
                ExportShapes = form.ExportShapes,
                CreateSolidForShape = form.CreateSolidForShape,
                SweepSolidForShape = form.SweepSolidForShape,
                ExportLinks = form.ExportLinks,
                ExcludedCodes = Array.Empty<string>(),
                IncludedCodes = (form.FilterCodes && form.IncludedCodes != null && form.IncludedCodes.Count > 0)
                    ? form.IncludedCodes.ToArray()
                    : Array.Empty<string>()
            };

            return new ExportRequest
            {
                SourceCorridorId = form.SelectedCorridorId,
                ObjectType = form.ObjectType,
                Destination = form.Destination,
                SolidsParams = solidsParams,
                IncludedCodes = form.IncludedCodes ?? new List<string>(),
                FilterCodes = form.FilterCodes,
                OutputFilePath = form.OutputFilePath,
                AttachXData = form.AttachXData,
                OpenAfterExport = form.OpenAfterExport,
                OpenFolderAfterExport = form.OpenFolderAfterExport
            };
        }

        private static void PrintStartSummary(Editor ed, Corridor sourceCorridor, ExportRequest req)
        {
            ed.WriteMessage($"\n🔄 Đang xuất 3D Solid từ Corridor '{sourceCorridor.Name}'...");
            try
            {
                if (sourceCorridor.IsOutOfDate)
                {
                    ed.WriteMessage("\n  ⚠ Lưu ý: Corridor đang ở trạng thái Out of date, kết quả có thể chưa phản ánh lần chỉnh sửa mới nhất.");
                }
            }
            catch { }

            ed.WriteMessage($"\n  • Kiểu đối tượng: {GetObjTypeDescription(req.ObjectType)}");
            ed.WriteMessage($"\n  • Đích đến:       {GetDestinationDescription(req.Destination)}");
            ed.WriteMessage($"\n  • Thuộc tính:     {(req.AttachXData ? "Đính kèm Property Sets & XData" : "3D Solid sạch (Loại bỏ Property Sets phát sinh)")}");

            if (req.FilterCodes && req.IncludedCodes.Count > 0)
            {
                ed.WriteMessage($"\n  • Áp dụng bộ lọc ({req.IncludedCodes.Count} mã code): {string.Join(", ", req.IncludedCodes)}");
            }
            else
            {
                ed.WriteMessage("\n  • Xuất toàn bộ mã code trong Corridor (không lọc).");
            }
        }

        private static ExportStats? ExecuteInsertIntoCurrentDrawing(
            Database db, Transaction tr, Editor ed, Corridor sourceCorridor, ExportRequest req)
        {
            var preExistingDefIds = req.AttachXData
                ? new HashSet<ObjectId>()
                : CapturePropertySetDefinitionIds(db);

            using var tempDb = new Database(true, true);
            SetDatabaseUnitsToMeters(tempDb);
            ExportCorridorSolidsSafe(sourceCorridor, req.SolidsParams, tempDb);

            var entityLayerMap = ReadComponentLayerInfo(tempDb);
            if (!req.AttachXData)
            {
                CleanAllPropertySetsInDatabase(tempDb, purgeDefinitions: true);
            }

            ObjectIdCollection tempIds = CollectEntitiesInModelSpace(tempDb);
            if (tempIds.Count == 0)
            {
                ed.WriteMessage("\n⚠ Không có đối tượng 3D Solid hoặc 3D Body nào được tạo từ Corridor với điều kiện đã chọn.");
                return new ExportStats();
            }

            if (req.AttachXData) EnsureRegApp(db, tr);

            var idMap = new IdMapping();
            tempDb.WblockCloneObjects(tempIds, db.CurrentSpaceId, idMap, DuplicateRecordCloning.Ignore, false);

            var stats = PostProcessClonedEntities(db, tr, tempIds, idMap, entityLayerMap, sourceCorridor.Name, req.AttachXData);

            if (!req.AttachXData)
            {
                PurgeNewlyAddedPropertySetDefinitions(db, tr, preExistingDefIds);
            }

            return stats;
        }

        private static ExportStats? ExecuteAddToExistingDrawing(Editor ed, Corridor sourceCorridor, ExportRequest req)
        {
            if (!File.Exists(req.OutputFilePath))
            {
                ed.WriteMessage($"\n❌ Lỗi: File đích '{req.OutputFilePath}' không tồn tại.");
                return null;
            }

            using var tempDb = new Database(true, true);
            SetDatabaseUnitsToMeters(tempDb);
            ExportCorridorSolidsSafe(sourceCorridor, req.SolidsParams, tempDb);

            var entityLayerMap = ReadComponentLayerInfo(tempDb);
            if (!req.AttachXData)
            {
                CleanAllPropertySetsInDatabase(tempDb, purgeDefinitions: true);
            }

            ObjectIdCollection tempIds = CollectEntitiesInModelSpace(tempDb);
            if (tempIds.Count == 0)
            {
                ed.WriteMessage("\n⚠ Không có đối tượng 3D Solid hoặc 3D Body nào được tạo. File DWG đích không bị thay đổi.");
                return new ExportStats();
            }

            using var targetDb = new Database(false, true);
            targetDb.ReadDwgFile(req.OutputFilePath, FileShare.ReadWrite, false, string.Empty);
            targetDb.CloseInput(true);

            ExportStats stats;
            using (Transaction targetTr = targetDb.TransactionManager.StartTransaction())
            {
                var preExistingDefIds = req.AttachXData
                    ? new HashSet<ObjectId>()
                    : CapturePropertySetDefinitionIds(targetDb);

                if (req.AttachXData) EnsureRegApp(targetDb, targetTr);

                var idMap = new IdMapping();
                tempDb.WblockCloneObjects(tempIds, targetDb.CurrentSpaceId, idMap, DuplicateRecordCloning.Ignore, false);

                stats = PostProcessClonedEntities(targetDb, targetTr, tempIds, idMap, entityLayerMap, sourceCorridor.Name, req.AttachXData);

                if (!req.AttachXData)
                {
                    PurgeNewlyAddedPropertySetDefinitions(targetDb, targetTr, preExistingDefIds);
                }

                targetTr.Commit();
            }

            try { targetDb.UpdateExt(true); } catch { }
            targetDb.SaveAs(req.OutputFilePath, DwgVersion.Current);
            return stats;
        }

        private static ExportStats? ExecuteAddToNewDrawing(Editor ed, Corridor sourceCorridor, ExportRequest req)
        {
            using var targetDb = new Database(true, true);
            SetDatabaseUnitsToMeters(targetDb);
            ExportCorridorSolidsSafe(sourceCorridor, req.SolidsParams, targetDb);

            var entityLayerMap = ReadComponentLayerInfo(targetDb);
            ObjectIdCollection entityIds = CollectEntitiesInModelSpace(targetDb);
            if (entityIds.Count == 0)
            {
                ed.WriteMessage("\n⚠ Không có đối tượng 3D Solid hoặc 3D Body nào được tạo. Không tạo file DWG rỗng.");
                return new ExportStats();
            }

            string? targetDir = Path.GetDirectoryName(req.OutputFilePath);
            if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            ExportStats stats = new();
            using (Transaction targetTr = targetDb.TransactionManager.StartTransaction())
            {
                if (req.AttachXData) EnsureRegApp(targetDb, targetTr);
                var existingLayers = LoadExistingLayerNames(targetDb, targetTr);

                WithProgressMeter("Đang hoàn thiện layer và thuộc tính 3D Solid...", entityIds.Count, pm =>
                {
                    foreach (ObjectId entId in entityIds)
                    {
                        pm?.MeterProgress();
                        if (targetTr.GetObject(entId, OpenMode.ForWrite) is not CadEntity ent) continue;

                        UpdateCountsAndLayer(targetDb, targetTr, existingLayers, entityLayerMap, entId, ent, stats);

                        if (req.AttachXData)
                            ApplyMetadata(ent, sourceCorridor.Name);
                        else
                            RemoveAllPropertySetsFromEntity(ent, targetTr);
                    }
                });

                if (!req.AttachXData)
                {
                    PurgeCorridorPropertySetDefinitionsInNewDb(targetDb, targetTr);
                }

                targetTr.Commit();
            }

            SetDatabaseUnitsToMeters(targetDb);
            try { targetDb.UpdateExt(true); } catch { }
            targetDb.SaveAs(req.OutputFilePath, DwgVersion.Current);
            return stats;
        }

        private static ExportStats PostProcessClonedEntities(
            Database destDb,
            Transaction destTr,
            ObjectIdCollection tempIds,
            IdMapping idMap,
            Dictionary<ObjectId, string> entityLayerMap,
            string corridorName,
            bool attachXData)
        {
            var stats = new ExportStats();
            var existingLayers = LoadExistingLayerNames(destDb, destTr);

            WithProgressMeter("Đang cập nhật layer và dữ liệu Solid...", tempIds.Count, pm =>
            {
                foreach (ObjectId tempId in tempIds)
                {
                    pm?.MeterProgress();
                    if (!idMap.Contains(tempId)) continue;

                    IdPair pair = idMap[tempId];
                    if (!pair.IsCloned || pair.Value.IsNull) continue;
                    if (destTr.GetObject(pair.Value, OpenMode.ForWrite) is not CadEntity ent) continue;

                    UpdateCountsAndLayer(destDb, destTr, existingLayers, entityLayerMap, tempId, ent, stats);

                    if (attachXData)
                    {
                        ApplyMetadata(ent, corridorName);
                    }
                    else if (!ent.ExtensionDictionary.IsNull)
                    {
                        RemoveAllPropertySetsFromEntity(ent, destTr);
                    }
                }
            });

            return stats;
        }

        private static void UpdateCountsAndLayer(
            Database db,
            Transaction tr,
            HashSet<string> existingLayers,
            Dictionary<ObjectId, string> entityLayerMap,
            ObjectId lookupId,
            CadEntity ent,
            ExportStats stats)
        {
            if (ent is Solid3d) stats.SolidCount++;
            else if (ent is Body) stats.BodyCount++;
            stats.TotalEntities++;

            if (entityLayerMap.TryGetValue(lookupId, out string? newLayerName) && !string.IsNullOrEmpty(newLayerName))
            {
                EnsureLayerExists(db, tr, existingLayers, newLayerName);
                ent.Layer = newLayerName;
            }
        }

        private static void WithProgressMeter(string title, int limit, Action<ProgressMeter?> action)
        {
            ProgressMeter? pm = null;
            try
            {
                pm = new ProgressMeter();
                pm.Start(title);
                pm.SetLimit(Math.Max(1, limit));
            }
            catch
            {
                pm?.Dispose();
                pm = null;
            }

            try
            {
                action(pm);
            }
            finally
            {
                try { pm?.Stop(); } catch { }
                pm?.Dispose();
            }
        }

        private static void PrintCompletionSummary(
            Editor ed, string corridorName, ExportRequest req, ExportStats stats, double elapsedSeconds)
        {
            if (req.Destination == OutputDestination.InsertIntoCurrentDrawing)
            {
                ed.WriteMessage("\n=======================================================");
                ed.WriteMessage("\n🎉 XUẤT 3D SOLIDS VÀO BẢN VẼ HIỆN HÀNH THÀNH CÔNG!");
                ed.WriteMessage($"\n  • Corridor nguồn:     {corridorName}");
                ed.WriteMessage($"\n  • Số lượng 3D Solid:  {stats.SolidCount}");
                ed.WriteMessage($"\n  • Số lượng 3D Body:   {stats.BodyCount}");
                ed.WriteMessage($"\n  • Tổng đối tượng:     {stats.TotalEntities}");
                ed.WriteMessage($"\n  • Thời gian xử lý:    {elapsedSeconds:F2} giây");
                ed.WriteMessage($"\n  • Trạng thái PSet:    {(req.AttachXData ? "Đã đính kèm" : "Đã loại bỏ Property Sets phát sinh")}");
                ed.WriteMessage("\n=======================================================\n");
                return;
            }

            if (stats.TotalEntities == 0) return;

            long fileSizeBytes = 0;
            try
            {
                if (File.Exists(req.OutputFilePath))
                    fileSizeBytes = new FileInfo(req.OutputFilePath).Length;
            }
            catch { }

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n🎉 XUẤT 3D SOLIDS RA FILE DWG THÀNH CÔNG!");
            ed.WriteMessage($"\n  • Corridor nguồn:     {corridorName}");
            ed.WriteMessage($"\n  • File DWG xuất:      {req.OutputFilePath}");
            ed.WriteMessage($"\n  • Dung lượng file:    {fileSizeBytes / 1024.0:F1} KB");
            ed.WriteMessage($"\n  • Số lượng 3D Solid:  {stats.SolidCount}");
            ed.WriteMessage($"\n  • Số lượng 3D Body:   {stats.BodyCount}");
            ed.WriteMessage($"\n  • Tổng đối tượng:     {stats.TotalEntities}");
            ed.WriteMessage($"\n  • Thời gian xử lý:    {elapsedSeconds:F2} giây");
            ed.WriteMessage($"\n  • Trạng thái PSet:    {(req.AttachXData ? "Đã đính kèm Property Sets & XData" : "Đã loại bỏ Property Sets phát sinh")}");
            ed.WriteMessage("\n=======================================================\n");
        }

        private static void OpenExportedOutputs(Editor ed, ExportRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.OutputFilePath) || !File.Exists(req.OutputFilePath)) return;

            if (req.OpenFolderAfterExport)
            {
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{req.OutputFilePath}\"")
                    {
                        UseShellExecute = true
                    });
                }
                catch (Exception exFolder)
                {
                    ed.WriteMessage($"\n⚠ Không thể mở thư mục: {exFolder.Message}");
                }
            }

            if (req.OpenAfterExport)
            {
                OpenExportedDrawingInAppContext(ed, req.OutputFilePath);
            }
        }

        private static void OpenExportedDrawingInAppContext(Editor sourceEd, string filePath)
        {
            try
            {
                string fullPath = Path.GetFullPath(filePath);
                sourceEd.WriteMessage($"\n📖 Đang tự động mở file '{Path.GetFileName(fullPath)}' trong AutoCAD để kiểm tra...");

                Application.DocumentManager.ExecuteInApplicationContext(state =>
                {
                    if (state is not string pathToOpen || !File.Exists(pathToOpen)) return;

                    try
                    {
                        Document openedDoc = Application.DocumentManager.Open(pathToOpen, false);
                        if (openedDoc != null)
                        {
                            Application.DocumentManager.MdiActiveDocument = openedDoc;
                            openedDoc.SendStringToExecute("._ZOOM _Extents\n", true, false, false);
                        }
                    }
                    catch (Exception exOpen)
                    {
                        Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                            $"\n⚠ Không thể mở file vừa xuất: {exOpen.Message}");
                    }
                }, fullPath);
            }
            catch (Exception ex)
            {
                sourceEd.WriteMessage($"\n⚠ Không thể lên lịch mở file vừa xuất: {ex.Message}");
            }
        }

        private static string GetObjTypeDescription(OutputObjectType type) => type switch
        {
            OutputObjectType.SolidsBasedOnCorridorSampling => "AutoCAD 3D Solids (based on corridor sampling)",
            OutputObjectType.SolidsSweptSolids => "AutoCAD 3D Solids (swept solids)",
            OutputObjectType.Bodies => "AutoCAD 3D Bodies",
            _ => type.ToString()
        };

        private static string GetDestinationDescription(OutputDestination dest) => dest switch
        {
            OutputDestination.InsertIntoCurrentDrawing => "Insert into current drawing (Bản vẽ hiện tại)",
            OutputDestination.AddToExistingDrawing => "Add to an existing drawing (Thêm vào file có sẵn)",
            OutputDestination.AddToNewDrawing => "Add to a new drawing (Xuất ra file mới)",
            _ => dest.ToString()
        };
    }
}
