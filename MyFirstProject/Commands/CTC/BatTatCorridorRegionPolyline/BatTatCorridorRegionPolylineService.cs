using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using CivilDocument = Autodesk.Civil.ApplicationServices.CivilDocument;
using Exception = System.Exception;

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    /// <summary>Xử lý đọc/ghi Corridor Region trong Transaction cho lệnh CTC_Bat_Tat_Corridor_Region_Polyline.</summary>
    internal static partial class BatTatCorridorRegionPolylineService
    {
        public static void Execute(Database db, Editor ed, BatTatCorridorRegionPolylineOptions options)
        {
            if (!PersistentState.IsAlive(options.CorridorId, db) || !PersistentState.IsAlive(options.PolylineId, db))
            {
                ed.WriteMessage("\nLỗi: Corridor hoặc Polyline ranh giới không hợp lệ."); return;
            }

            using Transaction tr = db.TransactionManager.StartTransaction();
            if (tr.GetObject(options.CorridorId, OpenMode.ForWrite) is not Corridor corridor)
            {
                ed.WriteMessage("\nLỗi: Không tìm thấy Corridor trong bản vẽ."); return;
            }

            CorridorPolylineAnalysisSummary? summary = options.CachedSummary;
            if (summary == null)
            {
                if (tr.GetObject(options.PolylineId, OpenMode.ForRead) is not Curve boundaryCurve)
                {
                    ed.WriteMessage("\nLỗi: Không tìm thấy Polyline trong bản vẽ."); return;
                }
                summary = Analyze(tr, corridor, boundaryCurve);
            }

            ApplyRegionStates(corridor, ed, summary, out int changedCount, out int turnedOnCount, out int turnedOffCount);

            if (options.AutoRebuild)
            {
                ed.WriteMessage($"\n\n🔄 Đang Rebuild Corridor '{corridor.Name}'...");
                try { corridor.Rebuild(); ed.WriteMessage("\n✅ Rebuild Corridor thành công!"); }
                catch (Exception exRebuild) { ed.WriteMessage($"\n⚠ Rebuild cảnh báo: {exRebuild.Message}"); }
            }
            tr.Commit();

            ed.WriteMessage("\n-------------------------------------------------------");
            ed.WriteMessage($"\n✅ Tổng {summary.TotalCount} Region: BẬT {summary.EnableCount} ({summary.FullyInsideCount} nằm trong, {summary.IntersectingCount} bị cắt qua), TẮT {summary.OutsideCount} bên ngoài | Thay đổi thực tế: {changedCount} ({turnedOnCount} bật, {turnedOffCount} tắt).");
            ed.WriteMessage("\n=======================================================\n");
        }

        private static void ApplyRegionStates(
            Corridor corridor, Editor ed, CorridorPolylineAnalysisSummary summary,
            out int changedCount, out int turnedOnCount, out int turnedOffCount)
        {
            changedCount = 0; turnedOnCount = 0; turnedOffCount = 0;
            foreach (RegionAnalysisItem item in summary.Items)
            {
                if (item.BaselineIndex < 0 || item.BaselineIndex >= corridor.Baselines.Count) continue;
                Baseline baseline = corridor.Baselines[item.BaselineIndex];
                if (item.RegionIndex < 0 || item.RegionIndex >= baseline.BaselineRegions.Count) continue;

                BaselineRegion region = baseline.BaselineRegions[item.RegionIndex];
                bool shouldEnable = item.ShouldEnable;
                if (region.NeedsProcessing == shouldEnable) continue;

                region.NeedsProcessing = shouldEnable;
                changedCount++;
                if (shouldEnable)
                {
                    turnedOnCount++;
                    string tag = item.Relation == RegionSpatialRelation.FullyInside ? "Trong" : "Cắt qua";
                    ed.WriteMessage($"\n  [+] BẬT [{tag}] Region: '{region.Name}' ({region.StartStation:F2} - {region.EndStation:F2})");
                }
                else
                {
                    turnedOffCount++;
                    ed.WriteMessage($"\n  [-] TẮT [Ngoài] Region: '{region.Name}' ({region.StartStation:F2} - {region.EndStation:F2})");
                }
            }
        }

        public static List<NamedObjectItem> GetCorridorItems(Database db)
        {
            var items = new List<NamedObjectItem>();
            using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            CivilDocument? cdoc = CivilDocument.GetCivilDocument(db);
            if (cdoc != null)
            {
                foreach (ObjectId id in cdoc.CorridorCollection)
                {
                    if (!id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Corridor c)
                        items.Add(new NamedObjectItem(c.Name, id));
                }
            }
            tr.Commit();
            items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return items;
        }

        public static string GetPolylineInfoText(Database db, ObjectId polylineId)
        {
            if (!PersistentState.IsAlive(polylineId, db)) return "Chưa chọn Polyline ranh giới";
            try
            {
                using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
                string result = "Polyline ranh giới hợp lệ";
                if (tr.GetObject(polylineId, OpenMode.ForRead) is Polyline pl)
                    result = $"Layer: {pl.Layer} | {(pl.Closed ? "Kín" : "Hở")} | {pl.NumberOfVertices} đỉnh | L = {pl.Length:F1}m";
                else if (tr.GetObject(polylineId, OpenMode.ForRead) is Curve cv)
                {
                    double len = Math.Abs(cv.GetDistanceAtParameter(cv.EndParam) - cv.GetDistanceAtParameter(cv.StartParam));
                    result = $"Layer: {cv.Layer} | {(cv.Closed ? "Kín" : "Hở")} | L = {len:F1}m";
                }
                tr.Commit();
                return result;
            }
            catch { return "Polyline ranh giới hợp lệ"; }
        }

        public static CorridorPolylineAnalysisSummary? AnalyzePreview(Database db, ObjectId corridorId, ObjectId polylineId)
        {
            using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            var corridor = tr.GetObject(corridorId, OpenMode.ForRead) as Corridor;
            var boundary = tr.GetObject(polylineId, OpenMode.ForRead) as Curve;
            if (corridor == null || boundary == null)
            {
                tr.Commit();
                return null;
            }
            CorridorPolylineAnalysisSummary summary = Analyze(tr, corridor, boundary);
            tr.Commit();
            return summary;
        }
    }
}
