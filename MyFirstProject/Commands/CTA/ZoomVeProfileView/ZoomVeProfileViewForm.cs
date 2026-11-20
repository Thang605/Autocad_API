using System;
using System.Collections.Generic;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.UI;

using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace MyFirstProject.Commands.CTA.ZoomVeProfileView
{
    /// <summary>
    /// Form lệnh CTA_Zoom_Ve_ProfileView - phần SỰ KIỆN và ĐIỀU PHỐI UI.
    /// </summary>
    public partial class ZoomVeProfileViewForm : Form
    {
        private readonly Database _db;
        private readonly Editor _ed;
        private List<ProfileViewInfo> _profileViews = new List<ProfileViewInfo>();
        private bool _isInitializing;
        private ObjectId _lastZoomedProfileViewId = ObjectId.Null;

        /// <summary>Thông số đã xác nhận / đang dùng của Form.</summary>
        public ZoomVeProfileViewOptions Options { get; private set; } = new ZoomVeProfileViewOptions();

        /// <summary>Danh sách ObjectId vừa zoom gần nhất để Command đánh dấu nếu cần.</summary>
        public List<ObjectId> LastZoomedIds { get; } = new List<ObjectId>();

        public ZoomVeProfileViewForm(Database db, Editor ed, ObjectId preselectedAlignmentId)
        {
            _db = db;
            _ed = ed;

            _isInitializing = true;
            BuildLayout();
            LoadDrawingData();
            RestoreLastSettings();

            if (PersistentState.IsAlive(preselectedAlignmentId, _db))
            {
                DrawingComboBoxes.SelectById(cboAlignment, preselectedAlignmentId);
            }

            _isInitializing = false;
            RefreshProfileViewList();

            FormClosing += (s, e) => SaveCurrentSettings();
        }

        private void LoadDrawingData()
        {
            DrawingComboBoxes.Fill(cboAlignment, DrawingComboBoxes.GetAlignments(_db));
        }

        private void CboAlignment_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_isInitializing) return;
            RefreshProfileViewList();
        }

        private void RefreshProfileViewList()
        {
            ObjectId alignId = DrawingComboBoxes.GetSelectedId(cboAlignment);
            (string alignName, double length, List<ProfileViewInfo> views) =
                ZoomVeProfileViewService.LoadAlignmentProfileViews(_db, alignId);

            _profileViews = views;
            PopulateProfileViewGrid();

            if (PersistentState.IsAlive(alignId, _db))
            {
                lblAlignmentInfo.Text = _profileViews.Count > 0
                    ? $"Tuyến: {alignName}  |  Chiều dài: {length:N2} m  |  Số ProfileView: {_profileViews.Count}"
                    : $"Tuyến: {alignName}  |  Chiều dài: {length:N2} m  |  Chưa có ProfileView nào cho tuyến này";
            }
            else
            {
                lblAlignmentInfo.Text = "Chưa có tuyến Alignment nào trong bản vẽ.";
            }

            RestoreGridSelection();
            UpdateButtonStates();
        }

        private void PopulateProfileViewGrid()
        {
            dgvProfileViews.Rows.Clear();
            for (int i = 0; i < _profileViews.Count; i++)
            {
                ProfileViewInfo pv = _profileViews[i];
                int rowIndex = dgvProfileViews.Rows.Add(
                    (i + 1).ToString(),
                    pv.Name,
                    pv.StationRangeText,
                    pv.ElevationRangeText,
                    "Zoom");
                dgvProfileViews.Rows[rowIndex].Tag = pv;
            }
        }

        private void RestoreGridSelection()
        {
            if (_profileViews.Count == 0) return;

            int targetIndex = 0;
            if (PersistentState.IsAlive(_lastZoomedProfileViewId, _db))
            {
                int found = _profileViews.FindIndex(v => v.Id == _lastZoomedProfileViewId);
                if (found >= 0) targetIndex = found;
            }

            dgvProfileViews.ClearSelection();
            dgvProfileViews.CurrentCell = dgvProfileViews.Rows[targetIndex].Cells[colName.Index];
            dgvProfileViews.Rows[targetIndex].Selected = true;
        }

        private void UpdateButtonStates()
        {
            bool hasAlign = PersistentState.IsAlive(DrawingComboBoxes.GetSelectedId(cboAlignment), _db);
            bool hasViews = _profileViews.Count > 0;
            bool hasCurrentRow = dgvProfileViews.CurrentRow != null && dgvProfileViews.CurrentRow.Index >= 0;

            btnZoomAlignment.Enabled = hasAlign;
            btnZoomSelected.Enabled = hasViews && hasCurrentRow;
            btnZoomAll.Enabled = hasViews;
            btnPrev.Enabled = _profileViews.Count > 1;
            btnNext.Enabled = _profileViews.Count > 1;
        }

        private void BtnPickAlignment_Click(object? sender, EventArgs e)
        {
            ObjectId pickedAlignId = ObjectId.Null;

            using (_ed.StartUserInteraction(this))
            {
                var peo = new PromptEntityOptions("\nChọn tuyến Alignment (hoặc ProfileView / Profile thuộc tuyến): ");
                peo.SetRejectMessage("\nĐối tượng chọn phải là Alignment, ProfileView hoặc Profile!");
                peo.AddAllowedClass(typeof(Alignment), true);
                peo.AddAllowedClass(typeof(ProfileView), true);
                peo.AddAllowedClass(typeof(Profile), true);

                PromptEntityResult per = _ed.GetEntity(peo);
                if (per.Status == PromptStatus.OK)
                {
                    using (Transaction tr = _db.TransactionManager.StartOpenCloseTransaction())
                    {
                        DBObject obj = tr.GetObject(per.ObjectId, OpenMode.ForRead);
                        pickedAlignId = AlignmentHelpers.TryResolveAlignmentId(obj);
                        tr.Commit();
                    }
                }
            }

            if (!PersistentState.IsAlive(pickedAlignId, _db)) return;

            if (!DrawingComboBoxes.SelectById(cboAlignment, pickedAlignId))
            {
                LoadDrawingData();
                DrawingComboBoxes.SelectById(cboAlignment, pickedAlignId);
            }
        }

        private void DgvProfileViews_CellContentClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == colZoom.Index)
            {
                ZoomToRow(e.RowIndex);
            }
        }

        private void DgvProfileViews_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex != colZoom.Index)
            {
                ZoomToRow(e.RowIndex);
            }
        }

        private void DgvProfileViews_SelectionChanged(object? sender, EventArgs e)
        {
            UpdateButtonStates();
        }

        private void DgvProfileViews_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && dgvProfileViews.CurrentRow != null)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                ZoomToRow(dgvProfileViews.CurrentRow.Index);
            }
        }

        private void BtnZoomSelected_Click(object? sender, EventArgs e)
        {
            int idx = dgvProfileViews.CurrentRow?.Index ?? -1;
            if (idx >= 0)
            {
                ZoomToRow(idx);
            }
        }

        private void BtnPrev_Click(object? sender, EventArgs e)
        {
            StepAndZoom(-1);
        }

        private void BtnNext_Click(object? sender, EventArgs e)
        {
            StepAndZoom(1);
        }

        private void StepAndZoom(int delta)
        {
            if (_profileViews.Count == 0) return;

            int current = dgvProfileViews.CurrentRow?.Index ?? 0;
            int next = (current + delta + _profileViews.Count) % _profileViews.Count;
            ZoomToRow(next);
        }

        private void BtnZoomAll_Click(object? sender, EventArgs e)
        {
            if (_profileViews.Count == 0) return;

            bool ok = ZoomVeProfileViewService.ZoomToAllProfileViews(
                _db, _ed, _profileViews, (double)nudMargin.Value, chkSelectAfterZoom.Checked);

            if (ok)
            {
                LastZoomedIds.Clear();
                foreach (ProfileViewInfo pv in _profileViews)
                {
                    LastZoomedIds.Add(pv.Id);
                }

                lblStatus.Text = $"Đã zoom bao trùm toàn bộ {_profileViews.Count} ProfileView.";
                _ed.WriteMessage($"\n[CTA_Zoom_Ve_ProfileView] {lblStatus.Text}");
                CloseIfAutoCloseEnabled();
            }
            else
            {
                lblStatus.Text = "Không lấy được khung bao hình học của các ProfileView.";
            }
        }

        private void BtnZoomAlignment_Click(object? sender, EventArgs e)
        {
            ObjectId alignId = DrawingComboBoxes.GetSelectedId(cboAlignment);
            if (!PersistentState.IsAlive(alignId, _db)) return;

            string alignName = DrawingComboBoxes.GetSelectedName(cboAlignment);
            bool ok = ZoomVeProfileViewService.ZoomToAlignment(
                _db, _ed, alignId, (double)nudMargin.Value, chkSelectAfterZoom.Checked);

            if (ok)
            {
                LastZoomedIds.Clear();
                LastZoomedIds.Add(alignId);
                lblStatus.Text = $"Đã zoom về Alignment '{alignName}'.";
                _ed.WriteMessage($"\n[CTA_Zoom_Ve_ProfileView] {lblStatus.Text}");
                CloseIfAutoCloseEnabled();
            }
            else
            {
                lblStatus.Text = $"Alignment '{alignName}' chưa có khung bao hình học để zoom.";
            }
        }

        private void ZoomToRow(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= dgvProfileViews.Rows.Count) return;
            if (dgvProfileViews.Rows[rowIndex].Tag is not ProfileViewInfo pv) return;

            dgvProfileViews.CurrentCell = dgvProfileViews.Rows[rowIndex].Cells[colName.Index];
            dgvProfileViews.Rows[rowIndex].Selected = true;

            bool ok = ZoomVeProfileViewService.ZoomToProfileView(
                _db, _ed, pv.Id, (double)nudMargin.Value, chkSelectAfterZoom.Checked);

            if (ok)
            {
                _lastZoomedProfileViewId = pv.Id;
                LastZoomedIds.Clear();
                LastZoomedIds.Add(pv.Id);

                lblStatus.Text = $"[{rowIndex + 1}/{_profileViews.Count}] Đã zoom tới '{pv.Name}' ({pv.StationRangeText}).";
                _ed.WriteMessage($"\n[CTA_Zoom_Ve_ProfileView] {lblStatus.Text}");
                CloseIfAutoCloseEnabled();
            }
            else
            {
                lblStatus.Text = $"Không thể zoom tới ProfileView '{pv.Name}' (đối tượng có thể đã bị xóa hoặc thiếu khung bao).";
            }
        }

        private void CloseIfAutoCloseEnabled()
        {
            if (!chkCloseAfterZoom.Checked) return;

            Options = ReadOptionsFromControls();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
