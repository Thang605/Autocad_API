using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;

using Exception = System.Exception;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    /// <summary>
    /// Tạo / cập nhật 1 Corridor cấu kiện: mọi Baseline (FeatureLine hoặc Alignment + Profile)
    /// dùng chung 1 Mặt cắt và chung Target. Region đã có giữ nguyên lý trình.
    /// </summary>
    internal static partial class TaoCorridorTheoCauKienService
    {
        private sealed class RunCounters
        {
            public int AddedBaselines;
            public int AddedRegions;
            public int UpdatedRegions;
            public int RemovedBaselines;
        }

        /// <returns>ObjectId Corridor đã tạo / cập nhật (Null nếu thất bại).</returns>
        public static ObjectId Execute(Database db, Editor ed, TaoCorridorTheoCauKienOptions options)
        {
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
                    Corridor? corridor = ResolveTargetCorridor(tr, cdoc, options, ed);
                    if (corridor == null)
                    {
                        ed.WriteMessage("\n❌ Không thể tạo hoặc mở Corridor đích.");
                        tr.Abort();
                        return ObjectId.Null;
                    }

                    var targets = ClassifyTargets(tr, options);
                    var counters = new RunCounters();
                    if (!options.ExistingCorridorId.IsNull)
                        counters.RemovedBaselines = RemoveUnlistedBaselines(corridor, options, ed);

                    foreach (BaselineItem item in options.Items)
                    {
                        try
                        {
                            ProcessItem(tr, db, ed, options, targets, corridor, item, counters);
                        }
                        catch (Exception ex)
                        {
                            ed.WriteMessage($"\n  ⚠ Lỗi xử lý '{item.DisplayName}': {ex.Message}");
                        }
                    }

                    RebuildCorridor(ed, corridor);
                    string corridorName = corridor.Name;
                    ObjectId corridorId = corridor.ObjectId;
                    tr.Commit();
                    WriteCompletionSummary(ed, corridorName, options.AssemblyName, counters);
                    return corridorId;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception aEx)
                {
                    ed.WriteMessage($"\n❌ Lỗi AutoCAD: {aEx.Message}");
                    tr.Abort();
                }
                catch (Exception ex)
                {
                    ed.WriteMessage($"\n❌ Lỗi hệ thống: {ex.Message}");
                    tr.Abort();
                }
            }
            return ObjectId.Null;
        }

        private static Corridor? ResolveTargetCorridor(
            Transaction tr, CivilDocument cdoc, TaoCorridorTheoCauKienOptions options, Editor ed)
        {
            ObjectId existingId = options.ExistingCorridorId;
            if (!existingId.IsNull && existingId.IsValid && !existingId.IsErased)
                return tr.GetObject(existingId, OpenMode.ForWrite) as Corridor;

            string desiredName = string.IsNullOrWhiteSpace(options.NewCorridorName)
                ? "COR_CauKien"
                : options.NewCorridorName.Trim();

            foreach (ObjectId id in cdoc.CorridorCollection)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is Corridor same &&
                    same.Name.Equals(desiredName, StringComparison.OrdinalIgnoreCase))
                {
                    same.UpgradeOpen();
                    return same;
                }
            }

            ObjectId newId = cdoc.CorridorCollection.Add(desiredName);
            ed.WriteMessage($"\n[+] Đã tạo Corridor mới: '{desiredName}'");
            return tr.GetObject(newId, OpenMode.ForWrite) as Corridor;
        }

        /// <summary>Gỡ các Baseline của Corridor có sẵn mà người dùng đã xóa khỏi danh sách.</summary>
        private static int RemoveUnlistedBaselines(Corridor corridor, TaoCorridorTheoCauKienOptions options, Editor ed)
        {
            var keepNames = new HashSet<string>(
                options.Items.Where(i => i.IsExisting).Select(i => i.ExistingBaselineName),
                StringComparer.OrdinalIgnoreCase);

            int removed = 0;
            for (int i = corridor.Baselines.Count - 1; i >= 0; i--)
            {
                Baseline bl = corridor.Baselines[i];
                if (keepNames.Contains(bl.Name)) continue;

                string blName = bl.Name;
                try
                {
                    corridor.Baselines.Remove(bl);
                    removed++;
                    ed.WriteMessage($"\n  [-] Đã gỡ Baseline '{blName}' (không còn trong danh sách).");
                }
                catch (Exception ex)
                {
                    ed.WriteMessage($"\n  ⚠ Không thể gỡ Baseline '{blName}': {ex.Message}");
                }
            }
            return removed;
        }

        private static void RebuildCorridor(Editor ed, Corridor corridor)
        {
            ed.WriteMessage($"\n\n🔄 Đang Rebuild Corridor '{corridor.Name}'...");
            try
            {
                corridor.Rebuild();
                if (corridor.IsOutOfDate)
                    corridor.Rebuild();
                ed.WriteMessage(" ✓");
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  ⚠ Cảnh báo khi Rebuild '{corridor.Name}': {ex.Message}");
            }
        }

        private static void WriteCompletionSummary(Editor ed, string corridorName, string assemblyName, RunCounters c)
        {
            ed.WriteMessage("\n=========================================================================");
            ed.WriteMessage($"\n✅ HOÀN TẤT CORRIDOR CẤU KIỆN '{corridorName}' (Mặt cắt chung: {assemblyName}):");
            ed.WriteMessage($"\n   • Baseline mới thêm               : +{c.AddedBaselines}");
            ed.WriteMessage($"\n   • Region mới thêm                 : +{c.AddedRegions}");
            ed.WriteMessage($"\n   • Region đã có (giữ lý trình)     : ={c.UpdatedRegions}");
            ed.WriteMessage($"\n   • Baseline đã gỡ                  : -{c.RemovedBaselines}");
            ed.WriteMessage("\n=========================================================================\n");
        }
    }
}
