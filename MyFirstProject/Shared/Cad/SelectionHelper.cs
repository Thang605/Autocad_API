using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

using MyFirstProject.Shared.UI;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Shared.Cad
{
    /// <summary>Kết quả áp dụng vùng chọn PickFirst (Implied Selection) trên bản vẽ hiện hành.</summary>
    public sealed class SelectionApplyResult
    {
        public List<ObjectId> SelectableIds { get; init; } = new();
        public int TotalAliveCount { get; init; }
        public int SkippedOtherSpaceCount { get; init; }
        public int SkippedHiddenLayerCount { get; init; }
        public bool PickFirstDisabled { get; init; }

        public void WriteSummary(Editor ed, string commandName)
        {
            if (SelectableIds.Count > 0)
            {
                var skipped = new List<string>();
                if (SkippedHiddenLayerCount > 0) skipped.Add($"{SkippedHiddenLayerCount} ĐT ở layer tắt/đóng băng");
                if (SkippedOtherSpaceCount > 0) skipped.Add($"{SkippedOtherSpaceCount} ĐT khác không gian hiện hành");
                string extra = skipped.Count > 0 ? $" (bỏ qua {string.Join(", ", skipped)})" : "";
                ed.WriteMessage($"\n[{commandName}] Đã chọn {SelectableIds.Count} đối tượng trên bản vẽ.{extra}");
                if (PickFirstDisabled)
                {
                    ed.WriteMessage($"\n[{commandName}] Lưu ý: biến PICKFIRST đang tắt (0) — hãy đặt PICKFIRST = 1 để hiện Grips/Properties.");
                }
            }
            else if (TotalAliveCount > 0)
            {
                ed.WriteMessage($"\n[{commandName}] Không thể chọn {TotalAliveCount} đối tượng do đang ở layer tắt/đóng băng hoặc khác không gian hiện hành.");
            }
        }
    }

    /// <summary>
    /// Lọc đối tượng có thể chọn trong không gian hiện hành và đặt vào PickFirst selection.
    /// Lưu ý: lệnh gọi <see cref="SelectAndOptionallyZoom"/> cần gắn <c>CommandFlags.Redraw</c>
    /// trên <c>[CommandMethod]</c> để AutoCAD không xóa vùng chọn ngay khi lệnh kết thúc.
    /// </summary>
    public static class SelectionHelper
    {
        public static SelectionApplyResult SelectAndOptionallyZoom(
            Database db,
            Editor ed,
            IEnumerable<ObjectId> ids,
            bool zoom = false,
            double zoomMargin = 1.2)
        {
            if (db == null || ed == null || ids == null)
            {
                return new SelectionApplyResult();
            }
            if (zoomMargin <= 0 || double.IsNaN(zoomMargin) || double.IsInfinity(zoomMargin))
            {
                zoomMargin = 1.2;
            }

            List<ObjectId> aliveIds = PersistentState.FilterAlive(ids, db);
            var selectableIds = new List<ObjectId>(aliveIds.Count);
            int skippedOtherSpace = 0;
            int skippedHidden = 0;

            if (aliveIds.Count > 0)
            {
                var layerVisibleCache = new Dictionary<ObjectId, bool>();
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    ObjectId currentSpaceId = db.CurrentSpaceId;
                    foreach (ObjectId id in aliveIds)
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent || ent.IsErased) continue;

                        if (ent.BlockId != currentSpaceId)
                        {
                            skippedOtherSpace++;
                            continue;
                        }

                        if (!ent.Visible || !IsLayerVisible(tr, ent.LayerId, layerVisibleCache))
                        {
                            skippedHidden++;
                            continue;
                        }

                        selectableIds.Add(id);
                    }
                    tr.Commit();
                }
            }

            if (zoom && selectableIds.Count > 0)
            {
                ZoomHelper.ZoomToEntities(ed, selectableIds, zoomMargin);
            }

            if (selectableIds.Count > 0)
            {
                ed.SetImpliedSelection(selectableIds.ToArray());
                ed.UpdateScreen();
            }

            bool pickFirstDisabled = false;
            try
            {
                object? val = Application.GetSystemVariable("PICKFIRST");
                if (val != null) pickFirstDisabled = Convert.ToInt32(val) == 0;
            }
            catch { }

            return new SelectionApplyResult
            {
                SelectableIds = selectableIds,
                TotalAliveCount = aliveIds.Count,
                SkippedOtherSpaceCount = skippedOtherSpace,
                SkippedHiddenLayerCount = skippedHidden,
                PickFirstDisabled = pickFirstDisabled
            };
        }

        private static bool IsLayerVisible(Transaction tr, ObjectId layerId, Dictionary<ObjectId, bool> cache)
        {
            if (layerId.IsNull || !layerId.IsValid) return true;
            if (cache.TryGetValue(layerId, out bool visible)) return visible;

            bool result = true;
            if (tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ltr)
            {
                result = !ltr.IsOff && !ltr.IsFrozen;
            }

            cache[layerId] = result;
            return result;
        }
    }
}
