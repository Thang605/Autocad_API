using System;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Civil_Tool_2;
using MyFirstProject.Shared.UI;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Exception = System.Exception;

[assembly: CommandClass(typeof(Civil3DCsharp.CTC_BatTat_CorridorRegion_Polyline_Command))]

namespace Civil3DCsharp
{
    public class CTC_BatTat_CorridorRegion_Polyline_Command
    {
        [CommandMethod("CTC_Bat_Tat_Corridor_Region_Polyline")]
        public static void Execute()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            Database db = doc.Database;
            Editor ed = doc.Editor;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n [CTC] BẬT CORRIDOR REGION TRONG / CẮT QUA POLYLINE");
            ed.WriteMessage("\n=======================================================\n");

            using var form = new BatTatCorridorRegionPolylineForm(db, ed);
            DialogResult dialogResult = Application.ShowModalDialog(form);

            if (dialogResult != DialogResult.OK || !form.FormAccepted)
            {
                ed.WriteMessage("\nĐã hủy lệnh.");
                return;
            }

            if (!PersistentState.IsAlive(form.SelectedCorridorId, db) ||
                !PersistentState.IsAlive(form.SelectedPolylineId, db))
            {
                ed.WriteMessage("\nLỗi: Corridor hoặc Polyline ranh giới không hợp lệ.");
                return;
            }

            using Transaction tr = db.TransactionManager.StartTransaction();
            try
            {
                var corridor = tr.GetObject(form.SelectedCorridorId, OpenMode.ForWrite) as Corridor;
                if (corridor == null)
                {
                    ed.WriteMessage("\nLỗi: Không tìm thấy Corridor trong bản vẽ.");
                    return;
                }

                CorridorPolylineAnalysisSummary? summary = form.LastAnalysisSummary;
                if (summary == null)
                {
                    var boundaryCurve = tr.GetObject(form.SelectedPolylineId, OpenMode.ForRead) as Curve;
                    if (boundaryCurve == null)
                    {
                        ed.WriteMessage("\nLỗi: Không tìm thấy Polyline trong bản vẽ.");
                        return;
                    }
                    summary = CorridorRegionPolylineAnalyzer.Analyze(tr, corridor, boundaryCurve);
                }
                int changedCount = 0;
                int turnedOnCount = 0;
                int turnedOffCount = 0;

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

                if (form.AutoRebuild)
                {
                    ed.WriteMessage($"\n\n🔄 Đang Rebuild Corridor '{corridor.Name}'...");
                    try
                    {
                        corridor.Rebuild();
                        ed.WriteMessage("\n✅ Rebuild Corridor thành công!");
                    }
                    catch (Exception exRebuild)
                    {
                        ed.WriteMessage($"\n⚠ Rebuild cảnh báo: {exRebuild.Message}");
                    }
                }

                tr.Commit();

                ed.WriteMessage("\n-------------------------------------------------------");
                ed.WriteMessage(
                    $"\n✅ Tổng {summary.TotalCount} Region: BẬT {summary.EnableCount} " +
                    $"({summary.FullyInsideCount} nằm trong, {summary.IntersectingCount} bị cắt qua), " +
                    $"TẮT {summary.OutsideCount} bên ngoài | Thay đổi thực tế: {changedCount} ({turnedOnCount} bật, {turnedOffCount} tắt).");
                ed.WriteMessage("\n=======================================================\n");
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
    }
}
