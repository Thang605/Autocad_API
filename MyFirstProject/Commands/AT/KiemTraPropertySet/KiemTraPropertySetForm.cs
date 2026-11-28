using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

using MyFirstProject.Commands.AT.KiemTraPropertySet.Core;
using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    /// <summary>
    /// Form lệnh AT_Kiem_Tra_Property_Set_Giong_Nhau - phần SỰ KIỆN và LOGIC UI.
    /// </summary>
    public partial class KiemTraPropertySetForm : Form
    {
        private sealed class PropertySetChecklistItem
        {
            public PropertySetChecklistItem(PropertySetDefinitionMeta meta) => Meta = meta;
            public PropertySetDefinitionMeta Meta { get; }
            public override string ToString() => $"{Meta.Name} ({Meta.AttachedCount} gắn, {Meta.Fields.Count} thuộc tính)";
        }

        private sealed class PropertyFieldChecklistItem
        {
            public PropertyFieldChecklistItem(PropertyFieldMeta meta) => Meta = meta;
            public PropertyFieldMeta Meta { get; }
            public override string ToString()
            {
                string tag = Meta.IsFormula ? "Formula" : (Meta.IsAutomatic ? "Auto" : "Manual");
                return $"{Meta.DisplayName} [{tag}]";
            }
        }

        private readonly Database _db;
        private readonly Editor _ed;
        private readonly List<ObjectId> _sourceIds = new();
        private readonly List<ObjectId> _initialPickFirstIds = new();
        private ObjectId _sampleObjectId = ObjectId.Null;
        private DrawingScanMetadata _metadata = new();
        private bool _isRestoringSettings;
        private bool _autoRunOnShown;

        public List<ObjectId> SelectedResultObjectIds { get; private set; } = new();
        public bool ZoomAfterClose { get; private set; }
        internal CadPropertyCompareReport? LastReport { get; private set; }

        public KiemTraPropertySetForm(Database db, Editor ed, IReadOnlyList<ObjectId>? preselectedIds = null)
        {
            _db = db;
            _ed = ed;
            if (preselectedIds != null) _initialPickFirstIds.AddRange(preselectedIds);

            BuildLayout();
            LoadDrawingMetadata();
            RestoreLastSettings();

            Load += (_, _) => ApplyPendingSplitters();
            Shown += (_, _) =>
            {
                ApplyPendingSplitters();
                if (_autoRunOnShown) RunCheck();
            };
            FormClosing += (_, _) => SaveCurrentSettings();
        }

        private void LoadDrawingMetadata()
        {
            _metadata = KiemTraPropertySetService.LoadDrawingMetadata(_db);

            var layers = new List<string> { "(Tất cả Layer)" };
            layers.AddRange(_metadata.LayerNames);
            DrawingComboBoxes.Fill(cboLayerFilter, layers);

            var types = new List<string> { "(Tất cả loại đối tượng)" };
            types.AddRange(_metadata.EntityDxfTypes);
            DrawingComboBoxes.Fill(cboEntityTypeFilter, types);

            clbPropertySets.Items.Clear();
            foreach (var ps in _metadata.PropertySets)
            {
                clbPropertySets.Items.Add(new PropertySetChecklistItem(ps), true);
            }
        }

        private void PopulatePropertyChecklist(HashSet<string>? preferredCheckedKeys = null)
        {
            if (preferredCheckedKeys == null && clbProperties.Items.Count > 0)
            {
                preferredCheckedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < clbProperties.Items.Count; i++)
                {
                    if (clbProperties.GetItemChecked(i) && clbProperties.Items[i] is PropertyFieldChecklistItem oldItem)
                    {
                        preferredCheckedKeys.Add(oldItem.Meta.Key);
                    }
                }
            }

            var selectedPsNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < clbPropertySets.Items.Count; i++)
            {
                if (clbPropertySets.GetItemChecked(i) && clbPropertySets.Items[i] is PropertySetChecklistItem psItem)
                {
                    selectedPsNames.Add(psItem.Meta.Name);
                }
            }

            clbProperties.BeginUpdate();
            try
            {
                clbProperties.Items.Clear();
                foreach (var ps in _metadata.PropertySets)
                {
                    if (!selectedPsNames.Contains(ps.Name)) continue;
                    foreach (var field in ps.Fields)
                    {
                        bool isChecked = preferredCheckedKeys == null || preferredCheckedKeys.Contains(field.Key);
                        clbProperties.Items.Add(new PropertyFieldChecklistItem(field), isChecked);
                    }
                }
            }
            finally
            {
                clbProperties.EndUpdate();
            }
        }

        private void ClbPropertySets_ItemCheck(object? sender, ItemCheckEventArgs e)
        {
            if (_isRestoringSettings || !IsHandleCreated) return;
            BeginInvoke(new Action(() => PopulatePropertyChecklist()));
        }

        private void SetAllChecked(CheckedListBox listBox, bool value)
        {
            listBox.BeginUpdate();
            try
            {
                for (int i = 0; i < listBox.Items.Count; i++)
                {
                    listBox.SetItemChecked(i, value);
                }
            }
            finally
            {
                listBox.EndUpdate();
            }

            if (ReferenceEquals(listBox, clbPropertySets))
            {
                PopulatePropertyChecklist();
            }
        }

        private void CheckOnlyManualProperties()
        {
            clbProperties.BeginUpdate();
            try
            {
                for (int i = 0; i < clbProperties.Items.Count; i++)
                {
                    if (clbProperties.Items[i] is PropertyFieldChecklistItem item)
                    {
                        clbProperties.SetItemChecked(i, !item.Meta.IsAutomatic && !item.Meta.IsFormula);
                    }
                }
            }
            finally
            {
                clbProperties.EndUpdate();
            }
        }

        private void UpdateControlStates()
        {
            bool isSelectedScope = cboScope.SelectedIndex == 1;
            bool isSampleMode = cboCheckMode.SelectedIndex == 1;
            bool isNamesOnly = cboCompareLevel.SelectedIndex == 1;

            btnPickSource.Enabled = isSelectedScope;
            lblSourceSummary.Enabled = isSelectedScope;
            chkIncludeWithoutPs.Enabled = !isSelectedScope;

            btnPickSample.Enabled = isSampleMode;
            lblSampleSummary.Enabled = isSampleMode;

            clbProperties.Enabled = !isNamesOnly;
            chkIgnoreAutoProps.Enabled = !isNamesOnly;
            chkIgnoreCase.Enabled = !isNamesOnly;
            chkTrimWhitespace.Enabled = !isNamesOnly;
            nudTolerance.Enabled = !isNamesOnly;
        }

        private void BtnPickSource_Click(object? sender, EventArgs e)
        {
            using (_ed.StartUserInteraction(this))
            {
                var pso = new PromptSelectionOptions { MessageForAdding = "\nChọn các đối tượng cần kiểm tra Property Set: " };
                PromptSelectionResult psr = _ed.GetSelection(pso);
                if (psr.Status != PromptStatus.OK || psr.Value == null) return;

                _sourceIds.Clear();
                _sourceIds.AddRange(psr.Value.GetObjectIds());
            }
            cboScope.SelectedIndex = 1;
            UpdateSourceSummary();
        }

        private void BtnPickSample_Click(object? sender, EventArgs e)
        {
            using (_ed.StartUserInteraction(this))
            {
                var peo = new PromptEntityOptions("\nChọn 1 đối tượng mẫu để so sánh Property Set: ");
                PromptEntityResult per = _ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK) return;

                _sampleObjectId = per.ObjectId;
            }
            cboCheckMode.SelectedIndex = 1;
            UpdateSampleSummary();
        }

        private void UpdateSourceSummary()
        {
            lblSourceSummary.Text = _sourceIds.Count == 0
                ? "Chưa chọn đối tượng"
                : $"Đã chọn: {_sourceIds.Count} đối tượng";
        }

        private void UpdateSampleSummary()
        {
            lblSampleSummary.Text = KiemTraPropertySetService.DescribeEntity(_db, _sampleObjectId);
        }

        private void RunCheck()
        {
            KiemTraPropertySetOptions options = ReadOptionsFromControls();
            if (!ValidateInputs(options)) return;

            UseWaitCursor = true;
            try
            {
                LastReport = KiemTraPropertySetService.ExecuteCompare(_db, options);
                UpdateBanner(LastReport);
                BindGroupsGrid();
                btnExportExcel.Enabled = LastReport.Result.Groups.Count > 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Không thể kiểm tra Property Set:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                UseWaitCursor = false;
            }
        }

        private bool ValidateInputs(KiemTraPropertySetOptions options)
        {
            if (options.ScopeMode == PropertyScopeMode.SelectedObjects && options.SourceIds.Count == 0)
            {
                MessageBox.Show(this, "Chưa chọn đối tượng nào trên bản vẽ để kiểm tra.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnPickSource.Focus();
                return false;
            }

            if (options.CheckMode == PropertyCheckMode.CompareWithSample && !PersistentState.IsAlive(options.SampleObjectId, _db))
            {
                MessageBox.Show(this, "Vui lòng chọn 1 đối tượng mẫu hợp lệ trên bản vẽ.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnPickSample.Focus();
                return false;
            }

            if (clbPropertySets.Items.Count > 0 && options.SelectedPropertySetNames.Count == 0)
            {
                MessageBox.Show(this, "Vui lòng đánh dấu ít nhất 1 Property Set để kiểm tra.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                clbPropertySets.Focus();
                return false;
            }

            if (options.CompareLevel == PropertyCompareLevel.PropertySetAndValues &&
                clbProperties.Items.Count > 0 &&
                options.SelectedPropertyKeys.Count == 0)
            {
                MessageBox.Show(this, "Vui lòng đánh dấu ít nhất 1 thuộc tính để so sánh.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                clbProperties.Focus();
                return false;
            }

            return true;
        }

        private void UpdateBanner(CadPropertyCompareReport report)
        {
            PropertyCompareResult r = report.Result;
            if (r.TotalEvaluatedCount == 0)
            {
                pnlBanner.BackColor = Color.FromArgb(255, 248, 225);
                lblBannerTitle.Text = "Không tìm thấy đối tượng nào phù hợp bộ lọc";
                lblBannerSub.Text = $"Đã quét {r.TotalScannedCount} đối tượng ({r.SkippedWithoutPropertySetCount} chưa gắn Property Set).";
                return;
            }

            if (r.TotalEvaluatedCount == 1)
            {
                pnlBanner.BackColor = Color.FromArgb(255, 248, 225);
                lblBannerTitle.Text = "Chỉ có 1 đối tượng — cần tối thiểu 2 đối tượng để kết luận đồng nhất";
                lblBannerSub.Text = $"Đã kiểm tra 1 / {r.TotalScannedCount} đối tượng trong {report.ElapsedMilliseconds} ms.";
                return;
            }

            if (r.AllIdentical)
            {
                pnlBanner.BackColor = Color.FromArgb(232, 245, 233);
                lblBannerTitle.Text = r.IsCompareWithSample
                    ? $"✓ ĐỒNG NHẤT: Toàn bộ {r.TotalEvaluatedCount} đối tượng đều GIỐNG đối tượng mẫu"
                    : $"✓ ĐỒNG NHẤT: Toàn bộ {r.TotalEvaluatedCount} đối tượng có Property Set GIỐNG NHAU";
            }
            else
            {
                pnlBanner.BackColor = Color.FromArgb(255, 235, 238);
                lblBannerTitle.Text = r.IsCompareWithSample
                    ? $"✗ CÓ KHÁC BIỆT: Phát hiện đối tượng KHÔNG giống mẫu ({r.Groups.Count} nhóm)"
                    : $"✗ CÓ KHÁC BIỆT: Chia thành {r.Groups.Count} nhóm Property Set khác nhau";
            }

            lblBannerSub.Text = $"Đã kiểm tra {r.TotalEvaluatedCount}/{r.TotalScannedCount} ĐT | Bỏ qua chưa gắn PS: {r.SkippedWithoutPropertySetCount} | Nhóm trùng (>=2): {r.DuplicateGroupCount} | Đơn lẻ: {r.UniqueEntityCount} | {report.ElapsedMilliseconds} ms";
        }

        private void BindGroupsGrid()
        {
            dgvGroups.Rows.Clear();
            dgvProperties.Rows.Clear();
            dgvEntities.Rows.Clear();
            UpdateActionButtonsState();

            if (LastReport == null) return;

            var filter = (ResultGroupFilterMode)Math.Max(0, cboResultFilter.SelectedIndex);
            string query = NormalizeSearch(txtSearch.Text);

            foreach (var g in LastReport.Result.Groups)
            {
                if (!MatchesFilter(g, LastReport.Result.IsCompareWithSample, filter)) continue;
                if (!MatchesSearch(g, query)) continue;

                int idx = dgvGroups.Rows.Add(g.GroupLabel, g.Entities.Count, g.LayersSummary, g.SummaryText);
                DataGridViewRow row = dgvGroups.Rows[idx];
                row.Tag = g;

                if (g.HasNoPropertySet)
                    row.DefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);
                else if (LastReport.Result.IsCompareWithSample)
                    row.DefaultCellStyle.BackColor = g.MatchesSample ? Color.FromArgb(232, 245, 233) : Color.FromArgb(255, 235, 238);
                else if (LastReport.Result.AllIdentical)
                    row.DefaultCellStyle.BackColor = Color.FromArgb(232, 245, 233);
                else if (g.Entities.Count == 1)
                    row.DefaultCellStyle.BackColor = Color.FromArgb(255, 248, 225);
            }

            if (dgvGroups.Rows.Count > 0)
            {
                dgvGroups.Rows[0].Selected = true;
            }
            BindSelectedGroupDetails();
            UpdateActionButtonsState();
        }

        private void BindSelectedGroupDetails()
        {
            dgvProperties.Rows.Clear();
            dgvEntities.Rows.Clear();
            tabDetails.TabPages[1].Text = "Đối tượng trong nhóm (0)";

            if (dgvGroups.SelectedRows.Count == 0 || LastReport == null)
            {
                UpdateActionButtonsState();
                return;
            }

            if (dgvGroups.SelectedRows[0].Tag is not PropertyGroupSummary group)
            {
                UpdateActionButtonsState();
                return;
            }

            bool isSampleMode = LastReport.Result.IsCompareWithSample;
            foreach (var prop in group.PropertyDetails)
            {
                string note = isSampleMode
                    ? (prop.Status == PropertyDiffStatus.Same ? "✓ Giống mẫu" : $"{prop.SampleValue} [{FormatStatus(prop.Status)}]")
                    : (prop.IsVaryingAcrossGroups ? "⚡ Khác nhau giữa các nhóm" : "Giống nhau");

                int rIdx = dgvProperties.Rows.Add(prop.PropertySetName, prop.PropertyName, prop.DataTypeName, prop.GroupValue, note);
                DataGridViewRow row = dgvProperties.Rows[rIdx];
                if (isSampleMode && prop.Status != PropertyDiffStatus.Same)
                    row.DefaultCellStyle.BackColor = Color.FromArgb(255, 235, 238);
                else if (!isSampleMode && prop.IsVaryingAcrossGroups)
                    row.DefaultCellStyle.BackColor = Color.FromArgb(255, 248, 225);
            }

            int stt = 1;
            foreach (var ent in group.Entities)
            {
                int rIdx = dgvEntities.Rows.Add(stt++, ent.Handle, ent.EntityType, ent.Layer, ent.TotalAttachedPropertySetCount);
                dgvEntities.Rows[rIdx].Tag = ent;
            }

            tabDetails.TabPages[1].Text = $"Đối tượng trong nhóm ({group.Entities.Count})";
            UpdateActionButtonsState();
        }

        private void UpdateActionButtonsState()
        {
            bool hasTarget = GetCurrentlySelectedEntityIds().Count > 0;
            btnZoom.Enabled = hasTarget;
            btnSelectAndClose.Enabled = hasTarget;
        }

        private List<ObjectId> GetCurrentlySelectedEntityIds()
        {
            var ids = new List<ObjectId>();
            if (LastReport == null) return ids;

            var seen = new HashSet<ObjectId>();
            if (tabDetails.SelectedIndex == 1 && dgvEntities.SelectedRows.Count > 0)
            {
                foreach (DataGridViewRow row in dgvEntities.SelectedRows)
                {
                    if (row.Tag is EntityPropertySnapshot ent &&
                        LastReport.HandleToObjectId.TryGetValue(ent.Handle, out ObjectId id) &&
                        PersistentState.IsAlive(id, _db) && seen.Add(id))
                    {
                        ids.Add(id);
                    }
                }
                if (ids.Count > 0) return ids;
            }

            foreach (DataGridViewRow row in dgvGroups.SelectedRows)
            {
                if (row.Tag is not PropertyGroupSummary group) continue;
                foreach (var ent in group.Entities)
                {
                    if (LastReport.HandleToObjectId.TryGetValue(ent.Handle, out ObjectId id) &&
                        PersistentState.IsAlive(id, _db) && seen.Add(id))
                    {
                        ids.Add(id);
                    }
                }
            }
            return ids;
        }

        private void BtnZoom_Click(object? sender, EventArgs e) => ZoomToCurrentSelection();

        private void ZoomToCurrentSelection()
        {
            List<ObjectId> ids = GetCurrentlySelectedEntityIds();
            if (ids.Count == 0) return;

            ZoomHelper.ZoomToEntities(_ed, ids);
            _ed.SetImpliedSelection(ids.ToArray());
            _ed.UpdateScreen();
        }

        private void BtnSelectAndClose_Click(object? sender, EventArgs e)
        {
            List<ObjectId> ids = GetCurrentlySelectedEntityIds();
            if (ids.Count == 0) return;

            SelectedResultObjectIds = ids;
            ZoomAfterClose = chkZoomOnSelectClose.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void BtnExportExcel_Click(object? sender, EventArgs e)
        {
            if (LastReport == null) return;

            using var dlg = new SaveFileDialog
            {
                Title = "Xuất báo cáo kiểm tra Property Set ra Excel",
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = $"KiemTra_PropertySet_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            UseWaitCursor = true;
            try
            {
                KiemTraPropertySetService.ExportToExcel(dlg.FileName, LastReport);
                MessageBox.Show(this, $"Đã xuất báo cáo Excel thành công:\n{dlg.FileName}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Lỗi khi xuất Excel:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                UseWaitCursor = false;
            }
        }

        private static bool MatchesFilter(PropertyGroupSummary g, bool isSampleMode, ResultGroupFilterMode filter)
        {
            return filter switch
            {
                ResultGroupFilterMode.DuplicatesOnly => !g.HasNoPropertySet && g.Entities.Count >= 2,
                ResultGroupFilterMode.UniqueOnly => g.Entities.Count == 1,
                ResultGroupFilterMode.NoPropertySetOnly => g.HasNoPropertySet,
                ResultGroupFilterMode.MatchesSampleOnly => isSampleMode && g.MatchesSample,
                ResultGroupFilterMode.DiffersSampleOnly => isSampleMode && !g.MatchesSample,
                _ => true
            };
        }

        private static bool MatchesSearch(PropertyGroupSummary g, string normalizedQuery)
        {
            if (string.IsNullOrEmpty(normalizedQuery)) return true;
            if (NormalizeSearch(g.GroupLabel).Contains(normalizedQuery)) return true;
            if (NormalizeSearch(g.LayersSummary).Contains(normalizedQuery)) return true;
            if (NormalizeSearch(g.SummaryText).Contains(normalizedQuery)) return true;

            foreach (var ent in g.Entities)
            {
                if (NormalizeSearch(ent.Handle).Contains(normalizedQuery) ||
                    NormalizeSearch(ent.Layer).Contains(normalizedQuery) ||
                    NormalizeSearch(ent.EntityType).Contains(normalizedQuery))
                {
                    return true;
                }
            }
            return false;
        }

        private static string NormalizeSearch(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string decomposed = text.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(ch == 'đ' ? 'd' : (ch == 'Đ' ? 'D' : char.ToLowerInvariant(ch)));
                }
            }
            return sb.ToString();
        }

        private static string FormatStatus(PropertyDiffStatus status) => status switch
        {
            PropertyDiffStatus.ValueDifferent => "Khác giá trị",
            PropertyDiffStatus.MissingPropertySet => "Thiếu PS",
            PropertyDiffStatus.ExtraPropertySet => "Thừa PS",
            PropertyDiffStatus.MissingProperty => "Thiếu thuộc tính",
            PropertyDiffStatus.ExtraProperty => "Thừa thuộc tính",
            _ => "Giống nhau"
        };
    }
}
