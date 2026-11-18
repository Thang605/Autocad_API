using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.Cad;

using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    public partial class TaoCorridorTheoCauKienForm
    {
        private void BtnPickCorridor_Click(object? sender, EventArgs e)
        {
            ObjectId picked = PickSingle("\nChọn Corridor trên bản vẽ: ", typeof(Corridor));
            int idx = _corridorList.FindIndex(c => c.Id == picked);
            if (idx >= 0) cmbCorridor.SelectedIndex = idx + 1;
        }

        private void BtnPickAssembly_Click(object? sender, EventArgs e)
        {
            ObjectId picked = PickSingle("\nChọn Assembly (Mặt cắt) trên bản vẽ: ", typeof(Assembly));
            if (!picked.IsNull) SelectAssembly(picked);
        }

        private void BtnPickOffsetTargets_Click(object? sender, EventArgs e)
        {
            var ids = PickMany(
                "\nChọn Alignment / FeatureLine / Polyline / Profile làm Target mở rộng - cao độ: ",
                obj => obj is Alignment || obj is FeatureLine || obj is Profile ||
                       obj is Polyline || obj is Polyline2d || obj is Polyline3d);
            if (ids.Count > 0) SetOffsetTargets(ids);
        }

        private void BtnAddFeatureLines_Click(object? sender, EventArgs e)
        {
            var ids = PickMany("\nChọn các FeatureLine: ", obj => obj is FeatureLine);
            AddPickedRows(ids, BaselineSourceType.FeatureLine);
        }

        private void BtnAddAlignments_Click(object? sender, EventArgs e)
        {
            var ids = PickMany("\nChọn các Alignment (có Profile): ", obj => obj is Alignment);
            AddPickedRows(ids, BaselineSourceType.Alignment);
        }

        private void AddPickedRows(List<ObjectId> ids, BaselineSourceType type)
        {
            if (ids.Count == 0) return;

            var inGrid = new HashSet<ObjectId>(GetGridItems().Select(i => i.EntityId));
            var noProfile = new List<string>();
            using (Transaction tr = _db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in ids)
                {
                    if (!inGrid.Add(id)) continue;
                    var item = new BaselineItem
                    {
                        SourceType = type,
                        EntityId = id,
                        DisplayName = TaoCorridorTheoCauKienService.DescribeEntity(tr, id)
                    };

                    if (type == BaselineSourceType.Alignment && tr.GetObject(id, OpenMode.ForRead) is Alignment al)
                    {
                        item.ProfileId = TaoCorridorTheoCauKienService.SelectDesignProfileId(tr, al);
                        if (item.ProfileId.IsNull)
                        {
                            noProfile.Add(al.Name);
                            continue;
                        }
                    }
                    AddRow(item);
                }
                tr.Commit();
            }

            if (noProfile.Count > 0)
            {
                MessageBox.Show(
                    "Các tuyến sau chưa có Profile nên không được thêm:\n• " + string.Join("\n• ", noProfile),
                    "Thiếu Profile", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            UpdateUiState();
        }

        private void BtnRemoveRows_Click(object? sender, EventArgs e)
        {
            var rows = dgvBaselines.SelectedRows.Cast<DataGridViewRow>().ToList();
            if (rows.Count == 0 && dgvBaselines.CurrentRow != null)
                rows.Add(dgvBaselines.CurrentRow);

            foreach (DataGridViewRow row in rows)
                dgvBaselines.Rows.Remove(row);
            UpdateUiState();
        }

        private void BtnZoomRows_Click(object? sender, EventArgs e)
        {
            var ids = dgvBaselines.SelectedRows.Cast<DataGridViewRow>()
                .Select(r => r.Tag).OfType<BaselineItem>()
                .Select(i => i.EntityId)
                .Where(id => !id.IsNull && id.IsValid && !id.IsErased)
                .ToList();
            if (ids.Count == 0) return;

            try
            {
                if (ZoomHelper.ZoomToEntities(_ed, ids, 1.4))
                    _ed.UpdateScreen();
            }
            catch { }
        }

        private ObjectId PickSingle(string prompt, Type allowedClass)
        {
            using (EditorUserInteraction ui = _ed.StartUserInteraction(this))
            {
                var peo = new PromptEntityOptions(prompt);
                peo.SetRejectMessage("\nĐối tượng không đúng loại yêu cầu.");
                peo.AddAllowedClass(allowedClass, false);
                PromptEntityResult per = _ed.GetEntity(peo);
                return per.Status == PromptStatus.OK ? per.ObjectId : ObjectId.Null;
            }
        }

        private List<ObjectId> PickMany(string prompt, Func<DBObject, bool> accept)
        {
            var result = new List<ObjectId>();
            using (EditorUserInteraction ui = _ed.StartUserInteraction(this))
            {
                var pso = new PromptSelectionOptions { MessageForAdding = prompt };
                PromptSelectionResult psr = _ed.GetSelection(pso);
                if (psr.Status != PromptStatus.OK || psr.Value == null) return result;

                using (Transaction tr = _db.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (SelectedObject so in psr.Value)
                    {
                        if (so == null || so.ObjectId.IsNull || result.Contains(so.ObjectId)) continue;
                        DBObject obj = tr.GetObject(so.ObjectId, OpenMode.ForRead);
                        if (obj != null && accept(obj)) result.Add(so.ObjectId);
                    }
                    tr.Commit();
                }
            }
            return result;
        }
    }
}
