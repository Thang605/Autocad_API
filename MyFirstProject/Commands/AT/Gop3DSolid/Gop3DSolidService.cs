using System;
using System.Collections.Generic;
using System.Diagnostics;

using Autodesk.AutoCAD.BoundaryRepresentation;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Commands.AT.Gop3DSolid.Core;
using MyFirstProject.Shared.UI;

using CadBody = Autodesk.AutoCAD.DatabaseServices.Body;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    /// <summary>
    /// Xử lý đọc, chuyển đổi Body -> Solid3d, điều phối gộp khối theo nhóm trong Transaction.
    /// </summary>
    internal static partial class Gop3DSolidService
    {
        public static Gop3DSolidPreviewStats AnalyzePreview(Database db, Gop3DSolidOptions options)
        {
            int solidCount = 0;
            int bodyCount = 0;
            double totalVolume = 0.0;
            var layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                List<ObjectId> candidateIds = CollectCandidateIds(tr, db, options);
                var layerVisibleCache = new Dictionary<ObjectId, bool>();

                foreach (ObjectId id in candidateIds)
                {
                    if (!PersistentState.IsAlive(id, db)) continue;
                    if (tr.GetObject(id, OpenMode.ForRead) is not CadEntity ent) continue;
                    if (options.SourceScope != SolidSourceScope.SelectedEntities &&
                        options.SkipHiddenLayers &&
                        (!ent.Visible || !IsLayerVisible(tr, ent.LayerId, layerVisibleCache)))
                    {
                        continue;
                    }

                    if (ent is Solid3d solid)
                    {
                        solidCount++;
                        layers.Add(ent.Layer);
                        totalVolume += SafeGetVolume(solid);
                    }
                    else if (options.IncludeBodies && ent is CadBody)
                    {
                        bodyCount++;
                        layers.Add(ent.Layer);
                    }
                }
                tr.Commit();
            }

            string text = solidCount + bodyCount == 0
                ? "Chưa tìm thấy đối tượng 3D Solid / Body phù hợp."
                : $"Tìm thấy {solidCount} 3D Solid" +
                  (bodyCount > 0 ? $" + {bodyCount} Body" : string.Empty) +
                  $" trên {layers.Count} Layer (tổng V ≈ {totalVolume:N3} m³).";

            return new Gop3DSolidPreviewStats
            {
                SolidCount = solidCount,
                BodyCount = bodyCount,
                LayerCount = layers.Count,
                TotalVolume = totalVolume,
                SummaryText = text
            };
        }

        public static Gop3DSolidResult Execute(Database db, Editor ed, Gop3DSolidOptions options)
        {
            Stopwatch totalSw = Stopwatch.StartNew();
            var warnings = new List<string>();
            var createdIds = new List<ObjectId>();
            var preservedIds = new List<ObjectId>();
            var groupSummaries = new List<Gop3DSolidGroupSummary>();
            var allWorkNodes = new List<MergeWorkNode>();
            var unlockedLayerIds = new HashSet<ObjectId>();

            int inputSolidCount = 0;
            int convertedBodyCount = 0;
            int skippedBodyCount = 0;
            int skippedLockedCount = 0;
            int erasedOriginalCount = 0;
            double totalInputVol = 0.0;
            double totalOutputVol = 0.0;
            bool cancelledByUser = false;
            bool timeLimitReached = false;

            using var pm = new ProgressMeter();
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    List<ObjectId> candidateIds = CollectCandidateIds(tr, db, options);
                    allWorkNodes = LoadWorkNodes(
                        tr, db, candidateIds, options, unlockedLayerIds, warnings,
                        out inputSolidCount, out convertedBodyCount, out skippedBodyCount, out skippedLockedCount);

                    if (allWorkNodes.Count == 0)
                    {
                        tr.Commit();
                        totalSw.Stop();
                        return new Gop3DSolidResult
                        {
                            Success = false,
                            Message = "Không có khối 3D Solid / Body hợp lệ nào để gộp.",
                            InputSolidCount = inputSolidCount,
                            ConvertedBodyCount = convertedBodyCount,
                            SkippedBodyCount = skippedBodyCount,
                            SkippedLockedCount = skippedLockedCount,
                            ElapsedSeconds = totalSw.Elapsed.TotalSeconds,
                            Warnings = warnings
                        };
                    }

                    totalInputVol = SumInputVolumes(allWorkNodes);
                    var layerNames = new List<string>(allWorkNodes.Count);
                    for (int i = 0; i < allWorkNodes.Count; i++) layerNames.Add(allWorkNodes[i].PrimaryLayerName);

                    List<SolidGroupPartition> partitions = SolidUnionPlanner.PartitionGroups(
                        layerNames, options.GroupingMode == SolidMergeGroupingMode.ByLayer);

                    pm.SetLimit(Math.Max(4, allWorkNodes.Count));
                    pm.Start("Đang gộp các khối 3D Solid (nhấn ESC để dừng)...");

                    Stopwatch mergeSw = Stopwatch.StartNew();
                    int nextNodeId = allWorkNodes.Count + 1;
                    var finalNodes = new List<MergeWorkNode>();

                    foreach (SolidGroupPartition part in partitions)
                    {
                        var groupNodes = new List<MergeWorkNode>(part.ItemIndices.Count);
                        for (int i = 0; i < part.ItemIndices.Count; i++)
                        {
                            groupNodes.Add(allWorkNodes[part.ItemIndices[i]]);
                        }

                        if (cancelledByUser || timeLimitReached)
                        {
                            finalNodes.AddRange(groupNodes);
                            groupSummaries.Add(new Gop3DSolidGroupSummary
                            {
                                GroupName = part.GroupName,
                                InputCount = groupNodes.Count,
                                OutputCount = groupNodes.Count,
                                InputVolume = SumInputVolumes(groupNodes),
                                OutputVolume = SumActualVolumes(groupNodes)
                            });
                            continue;
                        }

                        List<MergeWorkNode> mergedGroup = MergeGroup(
                            part.GroupName, groupNodes, options, mergeSw, warnings,
                            ref nextNodeId, ref cancelledByUser, ref timeLimitReached, pm, out Gop3DSolidGroupSummary summary);

                        finalNodes.AddRange(mergedGroup);
                        groupSummaries.Add(summary);
                    }

                    allWorkNodes = finalNodes;
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var modelSpace = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    WriteOutputNodes(
                        tr, db, modelSpace, finalNodes, options, warnings,
                        createdIds, preservedIds, ref erasedOriginalCount, ref totalOutputVol);

                    RelockLayers(tr, unlockedLayerIds);
                    tr.Commit();
                }
                catch
                {
                    DisposeUnappendedNodes(allWorkNodes);
                    throw;
                }
                finally
                {
                    try { pm.Stop(); } catch { }
                }
            }

            totalSw.Stop();
            int outputCount = createdIds.Count + preservedIds.Count;
            string msg = cancelledByUser
                ? "Đã dừng theo yêu cầu (ESC); các phần đã gộp và phần dư vẫn được bảo toàn."
                : timeLimitReached
                    ? $"Đã dừng ghép thêm khi chạm giới hạn {options.MaxMergeSeconds}s; thể tích được bảo toàn."
                    : $"Đã gộp {inputSolidCount + convertedBodyCount} khối thành {outputCount} khối 3D Solid.";

            return new Gop3DSolidResult
            {
                Success = outputCount > 0,
                Message = msg,
                InputSolidCount = inputSolidCount,
                ConvertedBodyCount = convertedBodyCount,
                SkippedBodyCount = skippedBodyCount,
                SkippedLockedCount = skippedLockedCount,
                OutputSolidCount = outputCount,
                ErasedOriginalCount = erasedOriginalCount,
                PreservedOriginalCount = preservedIds.Count,
                TotalInputVolume = totalInputVol,
                TotalOutputVolume = totalOutputVol,
                CancelledByUser = cancelledByUser,
                TimeLimitReached = timeLimitReached,
                ElapsedSeconds = totalSw.Elapsed.TotalSeconds,
                CreatedSolidIds = createdIds,
                PreservedUnmergedIds = preservedIds,
                GroupSummaries = groupSummaries,
                Warnings = warnings
            };
        }

        private static List<ObjectId> CollectCandidateIds(Transaction tr, Database db, Gop3DSolidOptions options)
        {
            if (options.SourceScope == SolidSourceScope.SelectedEntities)
            {
                return PersistentState.FilterAlive(options.SourceIds, db);
            }

            var ids = new List<ObjectId>();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            RXClass solidClass = RXClass.GetClass(typeof(Solid3d));
            RXClass bodyClass = RXClass.GetClass(typeof(CadBody));

            foreach (ObjectId id in ms)
            {
                if (id.IsNull || id.IsErased) continue;
                RXClass cls = id.ObjectClass;
                if (cls.IsDerivedFrom(solidClass) || (options.IncludeBodies && cls.IsDerivedFrom(bodyClass)))
                {
                    ids.Add(id);
                }
            }
            return ids;
        }

        private static List<MergeWorkNode> LoadWorkNodes(
            Transaction tr,
            Database db,
            List<ObjectId> candidateIds,
            Gop3DSolidOptions options,
            HashSet<ObjectId> unlockedLayerIds,
            List<string> warnings,
            out int inputSolidCount,
            out int convertedBodyCount,
            out int skippedBodyCount,
            out int skippedLockedCount)
        {
            inputSolidCount = 0;
            convertedBodyCount = 0;
            skippedBodyCount = 0;
            skippedLockedCount = 0;

            var nodes = new List<MergeWorkNode>(candidateIds.Count);
            var layerCache = new Dictionary<ObjectId, LayerTableRecord?>();
            var brepBudgetSw = Stopwatch.StartNew();
            int nextNodeId = 1;
            bool filterByLayer = options.SourceScope == SolidSourceScope.BySelectedLayer &&
                                 !string.IsNullOrWhiteSpace(options.SourceFilterLayerName);

            foreach (ObjectId id in candidateIds)
            {
                if (!PersistentState.IsAlive(id, db)) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is not CadEntity ent || ent.IsErased) continue;

                bool isSolid = ent is Solid3d;
                bool isBody = !isSolid && options.IncludeBodies && ent is CadBody;
                if (!isSolid && !isBody) continue;

                if (filterByLayer && !string.Equals(ent.Layer, options.SourceFilterLayerName, StringComparison.OrdinalIgnoreCase))
                    continue;

                LayerTableRecord? ltr = GetLayerRecord(tr, ent.LayerId, layerCache);
                if (options.SourceScope != SolidSourceScope.SelectedEntities &&
                    options.SkipHiddenLayers &&
                    (!ent.Visible || (ltr != null && (ltr.IsOff || ltr.IsFrozen))))
                {
                    continue;
                }

                if (options.DeleteOriginals && ltr != null && ltr.IsLocked)
                {
                    if (options.UnlockLockedLayers)
                    {
                        ltr.UpgradeOpen();
                        ltr.IsLocked = false;
                        unlockedLayerIds.Add(ltr.ObjectId);
                    }
                    else
                    {
                        skippedLockedCount++;
                        continue;
                    }
                }

                Solid3d? clone = CreateWorkClone(ent, isBody, out bool bodyFailed);
                if (clone == null)
                {
                    if (bodyFailed)
                    {
                        skippedBodyCount++;
                        warnings.Add($"Không thể chuyển Body H={ent.Handle} sang 3D Solid; giữ nguyên đối tượng gốc.");
                    }
                    continue;
                }

                double vol = SafeGetVolume(clone);
                if (vol <= 1e-10)
                {
                    SafeDispose(clone);
                    if (isBody) skippedBodyCount++;
                    continue;
                }

                if (isSolid) inputSolidCount++;
                else convertedBodyCount++;

                double weight = EstimateComplexityWeight(clone, vol, brepBudgetSw);
                nodes.Add(new MergeWorkNode(
                    nextNodeId++,
                    clone,
                    SafeGetBounds(clone),
                    weight,
                    vol,
                    ent.ObjectId,
                    vol,
                    ent.Layer,
                    ent.Color,
                    new List<ObjectId> { ent.ObjectId },
                    wasOriginalSolid: isSolid));
            }

            if (skippedLockedCount > 0)
            {
                warnings.Add($"Đã bỏ qua {skippedLockedCount} đối tượng nằm trên Layer bị khóa (bật 'Tạm mở khóa Layer' nếu muốn gộp cả chúng).");
            }

            return nodes;
        }

        private static Solid3d? CreateWorkClone(CadEntity ent, bool isBody, out bool bodyFailed)
        {
            bodyFailed = false;
            if (!isBody)
            {
                if (ent is not Solid3d srcSolid) return null;
                if (srcSolid.Clone() is not Solid3d clone) return null;
                clone.RecordHistory = false;
                return clone;
            }

            var converted = new Solid3d();
            try
            {
                converted.RecordHistory = false;
                converted.CreateFrom((CadBody)ent);
                if (converted.IsNull)
                {
                    bodyFailed = true;
                    converted.Dispose();
                    return null;
                }
                return converted;
            }
            catch
            {
                bodyFailed = true;
                converted.Dispose();
                return null;
            }
        }

        private static double EstimateComplexityWeight(Solid3d solid, double volume, Stopwatch brepBudgetSw)
        {
            double fallback = Math.Max(1.0, Math.Cbrt(Math.Max(volume, 1e-6)));
            if (brepBudgetSw.ElapsedMilliseconds > 300) return fallback;

            try
            {
                using var brep = new Brep(solid);
                int faces = 0;
                foreach (var _ in brep.Faces) faces++;
                return Math.Max(1.0, faces);
            }
            catch
            {
                return fallback;
            }
        }
    }
}
