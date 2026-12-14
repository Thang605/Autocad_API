using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>Form lệnh CTS_Gop_Nhom_Coc - phần SỰ KIỆN và LOGIC UI.</summary>
    public partial class GopNhomCocForm : Form
    {
        private readonly Database _db;
        private readonly Editor _ed;
        private List<SampleLineGroupInfo> _currentGroups = new();
        private string _lastSuggestedName = string.Empty;
        private bool _isUpdating;

        public GopNhomCocOptions Options { get; private set; } = new();

        public GopNhomCocForm(Database db, Editor ed)
        {
            _db = db;
            _ed = ed;

            BuildLayout();
            WireEvents();
            LoadAlignments();
            RestoreLastSettings();
            FormClosing += (_, _) => SaveCurrentSettings();
        }

        private void WireEvents()
        {
            cboAlignment.SelectedIndexChanged += (_, _) =>
            {
                if (_isUpdating) return;
                ReloadGroupsForSelectedAlignment();
                RefreshPreview();
            };

            btnPickAlignment.Click += BtnPickAlignment_Click;
            btnPickGroups.Click += BtnPickGroups_Click;
            btnSelectAll.Click += (_, _) => SetAllGroupsChecked(true);
            btnUnselectAll.Click += (_, _) => SetAllGroupsChecked(false);

            dgvGroups.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (dgvGroups.IsCurrentCellDirty && dgvGroups.CurrentCell is DataGridViewCheckBoxCell)
                    dgvGroups.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            dgvGroups.CellValueChanged += (_, e) =>
            {
                if (!_isUpdating && e.ColumnIndex == 0 && e.RowIndex >= 0) RefreshPreview();
            };

            rbTargetExisting.CheckedChanged += (_, _) => { if (!_isUpdating) { UpdateTargetControlsState(); RefreshPreview(); } };
            rbTargetNew.CheckedChanged += (_, _) => { if (!_isUpdating) { UpdateTargetControlsState(); RefreshPreview(); } };
            cboTargetGroup.SelectedIndexChanged += (_, _) => { if (!_isUpdating) RefreshPreview(); };
            txtNewGroupName.TextChanged += (_, _) => { if (!_isUpdating) RefreshPreview(); };
            cboDuplicatePolicy.SelectedIndexChanged += (_, _) => { if (!_isUpdating) RefreshPreview(); };
            nudTolerance.ValueChanged += (_, _) => { if (!_isUpdating) RefreshPreview(); };
            chkDeleteSources.CheckedChanged += (_, _) => { if (!_isUpdating) RefreshPreview(); };

            btnExecute.Click += BtnExecute_Click;
        }

        private void LoadAlignments()
        {
            _isUpdating = true;
            try
            {
                cboAlignment.Items.Clear();
                foreach (AlignmentSummaryItem item in GopNhomCocService.GetAlignments(_db))
                {
                    cboAlignment.Items.Add(item);
                }
                if (cboAlignment.Items.Count > 0) cboAlignment.SelectedIndex = 0;
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private void ReloadGroupsForSelectedAlignment(
            IReadOnlyCollection<ObjectId>? preferredCheckedIds = null,
            IReadOnlyCollection<string>? preferredCheckedNames = null,
            ObjectId? preferredTargetId = null,
            string? preferredTargetName = null)
        {
            _isUpdating = true;
            try
            {
                dgvGroups.Rows.Clear();
                cboTargetGroup.Items.Clear();
                _currentGroups.Clear();

                if (cboAlignment.SelectedItem is not AlignmentSummaryItem alignItem) return;

                _currentGroups = GopNhomCocService.GetGroupsForAlignment(_db, alignItem.Id);
                bool hasPrefIds = preferredCheckedIds != null && preferredCheckedIds.Count > 0;
                bool hasPrefNames = preferredCheckedNames != null && preferredCheckedNames.Count > 0;
                var prefIdSet = hasPrefIds ? new HashSet<ObjectId>(preferredCheckedIds!) : new HashSet<ObjectId>();
                var prefNameSet = hasPrefNames
                    ? new HashSet<string>(preferredCheckedNames!, StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>();

                bool anyPrefMatch = _currentGroups.Any(g => prefIdSet.Contains(g.Id) || prefNameSet.Contains(g.Name));

                foreach (SampleLineGroupInfo grp in _currentGroups)
                {
                    bool isChecked = anyPrefMatch
                        ? (prefIdSet.Contains(grp.Id) || prefNameSet.Contains(grp.Name))
                        : true;

                    string range = grp.MinStation.HasValue && grp.MaxStation.HasValue
                        ? $"{GopNhomCocCore.FormatStation(grp.MinStation.Value)} → {GopNhomCocCore.FormatStation(grp.MaxStation.Value)}"
                        : "-";

                    int rowIdx = dgvGroups.Rows.Add(
                        isChecked,
                        grp.IsReadOnly ? $"{grp.Name} [Chỉ đọc]" : grp.Name,
                        grp.SampleLineCount,
                        range,
                        grp.SectionViewCount,
                        grp.SampledSourceCount);
                    dgvGroups.Rows[rowIdx].Tag = grp;

                    cboTargetGroup.Items.Add(new NamedObjectItem(grp.Name, grp.Id));
                }

                SelectPreferredTargetGroup(preferredTargetId, preferredTargetName);
                UpdateSuggestedNewGroupName(alignItem.Name);
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private void SelectPreferredTargetGroup(ObjectId? preferredTargetId, string? preferredTargetName)
        {
            if (cboTargetGroup.Items.Count == 0) return;

            if (preferredTargetId.HasValue && !preferredTargetId.Value.IsNull && DrawingComboBoxes.SelectById(cboTargetGroup, preferredTargetId.Value))
                return;

            if (!string.IsNullOrWhiteSpace(preferredTargetName) && DrawingComboBoxes.SelectByName(cboTargetGroup, preferredTargetName))
                return;

            SampleLineGroupInfo? best = _currentGroups
                .Where(g => !g.IsReadOnly)
                .OrderByDescending(g => g.SectionViewCount)
                .ThenByDescending(g => g.SampleLineCount)
                .FirstOrDefault() ?? _currentGroups[0];

            DrawingComboBoxes.SelectById(cboTargetGroup, best.Id);
        }

        private void UpdateSuggestedNewGroupName(string alignmentName)
        {
            string currentText = txtNewGroupName.Text.Trim();
            if (string.IsNullOrEmpty(currentText) || string.Equals(currentText, _lastSuggestedName, StringComparison.OrdinalIgnoreCase))
            {
                _lastSuggestedName = GopNhomCocCore.SuggestMergedGroupName(alignmentName, _currentGroups.Select(g => g.Name));
                txtNewGroupName.Text = _lastSuggestedName;
            }
        }

        private void SetAllGroupsChecked(bool isChecked)
        {
            _isUpdating = true;
            try
            {
                foreach (DataGridViewRow row in dgvGroups.Rows) row.Cells[0].Value = isChecked;
            }
            finally
            {
                _isUpdating = false;
            }
            RefreshPreview();
        }

        private void UpdateTargetControlsState()
        {
            bool existing = rbTargetExisting.Checked;
            cboTargetGroup.Enabled = existing;
            txtNewGroupName.Enabled = !existing;
            chkCopyLabels.Enabled = !existing;
        }

        private void BtnPickAlignment_Click(object? sender, EventArgs e)
        {
            using (_ed.StartUserInteraction(this))
            {
                var peo = new PromptEntityOptions("\nChọn tuyến (Alignment) hoặc 1 cọc SampleLine: ");
                peo.SetRejectMessage("\nChỉ được chọn Alignment hoặc SampleLine.");
                peo.AddAllowedClass(typeof(CivAlignment), true);
                peo.AddAllowedClass(typeof(SampleLine), true);

                PromptEntityResult per = _ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK) return;

                (ObjectId alignId, List<ObjectId> _, string? err) = GopNhomCocService.ResolveFromPickedEntities(_db, new[] { per.ObjectId });
                if (!string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (SelectAlignmentById(alignId))
                {
                    ReloadGroupsForSelectedAlignment();
                    RefreshPreview();
                }
            }
        }

        private void BtnPickGroups_Click(object? sender, EventArgs e)
        {
            using (_ed.StartUserInteraction(this))
            {
                var pso = new PromptSelectionOptions { MessageForAdding = "\nQuét/chọn các cọc SampleLine thuộc những nhóm cần gộp: " };
                var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "AECC_SAMPLE_LINE") });
                PromptSelectionResult psr = _ed.GetSelection(pso, filter);
                if (psr.Status != PromptStatus.OK) return;

                (ObjectId alignId, List<ObjectId> groupIds, string? err) =
                    GopNhomCocService.ResolveFromPickedEntities(_db, psr.Value.GetObjectIds());

                if (!string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (alignId.IsNull || groupIds.Count == 0) return;

                if (SelectAlignmentById(alignId))
                {
                    ReloadGroupsForSelectedAlignment(groupIds);
                    RefreshPreview();
                }
            }
        }

        private bool SelectAlignmentById(ObjectId alignmentId)
        {
            _isUpdating = true;
            try
            {
                for (int i = 0; i < cboAlignment.Items.Count; i++)
                {
                    if (cboAlignment.Items[i] is AlignmentSummaryItem item && item.Id == alignmentId)
                    {
                        cboAlignment.SelectedIndex = i;
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private void RefreshPreview()
        {
            dgvPreview.Rows.Clear();

            if (cboAlignment.Items.Count == 0 || cboAlignment.SelectedItem is not AlignmentSummaryItem)
            {
                lblPreviewSummary.Text = "Bản vẽ hiện hành chưa có tuyến (Alignment) nào.";
                btnExecute.Enabled = false;
                lblDeleteWarning.Visible = false;
                return;
            }

            btnExecute.Enabled = true;
            GopNhomCocOptions opts = ReadOptionsFromControls();
            MergePlan plan = GopNhomCocService.BuildPreview(_db, opts);

            lblPreviewSummary.Text =
                $"Đích: '{plan.TargetDisplayName}' | Tổng sau gộp: {plan.TotalResultCount} cọc " +
                $"(Giữ: {plan.KeptTargetCount}, Thêm mới: {plan.AddNewCount}, Đổi tên: {plan.RenamedCount}, " +
                $"Ghi đè: {plan.OverwriteCount}, Bỏ qua trùng: {plan.SkippedCount})";

            PopulatePreviewRows(plan.Rows);
            UpdateDeleteWarning(opts.DeleteSourceGroups, plan.SourceGroupsToDelete);
        }

        private void PopulatePreviewRows(List<MergePlanRow> rows)
        {
            if (rows.Count == 0) return;

            var gridRows = new DataGridViewRow[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                MergePlanRow r = rows[i];
                var row = new DataGridViewRow();
                row.CreateCells(
                    dgvPreview,
                    i + 1,
                    r.SourceGroupName,
                    r.OriginalName,
                    r.ResolvedName,
                    GopNhomCocCore.FormatStation(r.Station),
                    $"{r.LeftWidth:0.#} / {r.RightWidth:0.#}",
                    r.Note);

                row.DefaultCellStyle.ForeColor = r.Action switch
                {
                    MergeActionKind.AddNew => Color.FromArgb(0, 110, 45),
                    MergeActionKind.AddRenamed or MergeActionKind.Overwrite => Color.FromArgb(170, 90, 0),
                    MergeActionKind.SkipDuplicate => Color.FromArgb(170, 35, 35),
                    _ => Color.FromArgb(85, 85, 85)
                };
                gridRows[i] = row;
            }

            dgvPreview.SuspendLayout();
            try { dgvPreview.Rows.AddRange(gridRows); }
            finally { dgvPreview.ResumeLayout(); }
        }

        private void UpdateDeleteWarning(bool deleteEnabled, List<SampleLineGroupInfo> groupsToDelete)
        {
            if (!deleteEnabled || groupsToDelete.Count == 0)
            {
                lblDeleteWarning.Visible = false;
                lblDeleteWarning.Text = string.Empty;
                return;
            }

                bool safetyOk = groupsToDelete.All(g => g.IsSafeForMerge);
                if (!safetyOk)
                {
                    lblDeleteWarning.Text = "⚠ Không an toàn: không thể xóa nhóm nguồn vì dữ liệu chưa đọc được đầy đủ.";
                    lblDeleteWarning.Visible = true;
                    return;
                }

            int totalViews = groupsToDelete.Sum(g => g.SectionViewCount);
            int totalMaterials = groupsToDelete.Sum(g => g.MaterialListCount);
            if (totalViews > 0 || totalMaterials > 0)
            {
                lblDeleteWarning.Text =
                    $"⚠ Lưu ý: Sẽ xóa {groupsToDelete.Count} nhóm nguồn đang chứa {totalViews} trắc ngang (SectionView) và {totalMaterials} bảng khối lượng!";
                lblDeleteWarning.Visible = true;
            }
            else
            {
                lblDeleteWarning.Visible = false;
            }
        }

        private void BtnExecute_Click(object? sender, EventArgs e)
        {
            if (!ValidateInput()) return;

            Options = ReadOptionsFromControls();
            DialogResult = DialogResult.OK;
            Close();
        }

        private bool ValidateInput()
        {
            if (cboAlignment.SelectedItem is not AlignmentSummaryItem)
            {
                MessageBox.Show(this, "Chưa chọn tuyến đường.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboAlignment.Focus();
                return false;
            }

            List<SampleLineGroupInfo> checkedGroups = GetCheckedGroupInfos();
            if (rbTargetExisting.Checked)
            {
                if (!ValidateExistingTarget(checkedGroups)) return false;
            }
            else
            {
                if (!ValidateNewTarget(checkedGroups)) return false;
            }

            if (checkedGroups.Any(g => !g.IsSafeForMerge))
            {
                string details = string.Join("; ", checkedGroups.Where(g => !g.IsSafeForMerge).Select(g => $"'{g.Name}': {g.SafetyIssue}"));
                MessageBox.Show(this, $"Không thể gộp vì nhóm đã chọn không an toàn: {details}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            if (chkDeleteSources.Checked)
            {
                ObjectId excludeId = rbTargetExisting.Checked ? DrawingComboBoxes.GetSelectedId(cboTargetGroup) : ObjectId.Null;
                List<SampleLineGroupInfo> toDelete = checkedGroups.Where(g => g.Id != excludeId).ToList();
                int views = toDelete.Sum(g => g.SectionViewCount);
                int materials = toDelete.Sum(g => g.MaterialListCount);
                if (views > 0 || materials > 0)
                {
                    string names = string.Join(", ", toDelete.Select(g => g.Name));
                    string msg = $"Các nhóm nguồn sắp xóa ({names}) đang có {views} trắc ngang (SectionView) và {materials} bảng khối lượng (MaterialList).\n\n" +
                                 "Xóa nhóm nguồn sẽ xóa toàn bộ trắc ngang và dữ liệu gắn với nhóm đó. Bạn có chắc chắn tiếp tục?";
                    if (MessageBox.Show(this, msg, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                        return false;
                }
            }

            return true;
        }

        private bool ValidateExistingTarget(List<SampleLineGroupInfo> checkedGroups)
        {
            ObjectId targetId = DrawingComboBoxes.GetSelectedId(cboTargetGroup);
            SampleLineGroupInfo? targetInfo = _currentGroups.FirstOrDefault(g => g.Id == targetId);
            if (targetInfo == null)
            {
                MessageBox.Show(this, "Chưa chọn nhóm cọc đích.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboTargetGroup.Focus();
                return false;
            }
            if (targetInfo.IsReadOnly)
            {
                MessageBox.Show(this, $"Nhóm '{targetInfo.Name}' là đối tượng tham chiếu chỉ đọc, không thể gộp vào.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboTargetGroup.Focus();
                return false;
            }
            if (checkedGroups.All(g => g.Id == targetId))
            {
                MessageBox.Show(this, "Hãy chọn ít nhất 1 nhóm cọc nguồn khác với nhóm đích.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dgvGroups.Focus();
                return false;
            }
            return true;
        }

        private bool ValidateNewTarget(List<SampleLineGroupInfo> checkedGroups)
        {
            string newName = txtNewGroupName.Text.Trim();
            if (string.IsNullOrEmpty(newName))
            {
                MessageBox.Show(this, "Vui lòng nhập tên cho nhóm cọc mới.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtNewGroupName.Focus();
                return false;
            }
            if (_currentGroups.Any(g => string.Equals(g.Name, newName, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(this, $"Tên nhóm cọc '{newName}' đã tồn tại trên tuyến. Vui lòng đặt tên khác.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtNewGroupName.Focus();
                return false;
            }
            if (checkedGroups.Count < 2)
            {
                MessageBox.Show(this, "Khi tạo nhóm mới, hãy chọn ít nhất 2 nhóm cọc nguồn để gộp.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dgvGroups.Focus();
                return false;
            }
            return true;
        }

        private List<SampleLineGroupInfo> GetCheckedGroupInfos()
        {
            var result = new List<SampleLineGroupInfo>();
            foreach (DataGridViewRow row in dgvGroups.Rows)
            {
                bool isChecked = row.Cells[0].Value is bool b && b;
                if (isChecked && row.Tag is SampleLineGroupInfo info) result.Add(info);
            }
            return result;
        }
    }
}
