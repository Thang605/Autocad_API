using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    /// <summary>
    /// Form lệnh CTC_Tao_Corridor_Theo_Cau_Kien: chọn Corridor → Mặt cắt + Target chung → danh sách FeatureLine / Alignment.
    /// </summary>
    public partial class TaoCorridorTheoCauKienForm : Form
    {
        private const string NewCorridorItem = "<Tạo Corridor mới>";
        private const string SurfaceNoneItem = "(Không gán)";
        private const string FeatureLineProfileText = "(Cao độ của FeatureLine)";

        private readonly Database _db;
        private readonly Editor _ed;
        private bool _suppressEvents;

        private readonly List<(string Name, ObjectId Id)> _corridorList = new List<(string, ObjectId)>();
        private readonly List<(string Name, ObjectId Id)> _assemblyList = new List<(string, ObjectId)>();
        private readonly List<(string Name, ObjectId Id)> _surfaceList = new List<(string, ObjectId)>();
        private readonly Dictionary<ObjectId, List<(string Name, ObjectId Id)>> _profilesByAlignment =
            new Dictionary<ObjectId, List<(string, ObjectId)>>();
        private readonly HashSet<string> _loadedExistingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ObjectId> _offsetTargetIds = new List<ObjectId>();

        public bool FormAccepted { get; private set; }
        public TaoCorridorTheoCauKienOptions Options { get; private set; } = new TaoCorridorTheoCauKienOptions();

        // Controls (khởi tạo trong *.Layout.cs)
        private ToolTip _toolTip = null!;
        private WinFormsComboBox cmbCorridor = null!;
        private WinFormsTextBox txtNewName = null!;
        private WinFormsButton btnPickCorridor = null!;
        private WinFormsComboBox cmbAssembly = null!;
        private WinFormsButton btnPickAssembly = null!;
        private WinFormsComboBox cmbSurface = null!;
        private WinFormsLabel lblOffsetTargets = null!;
        private WinFormsButton btnPickOffsetTargets = null!;
        private WinFormsButton btnClearOffsetTargets = null!;
        private NumericUpDown numFreqTangent = null!;
        private NumericUpDown numFreqCurve = null!;
        private DataGridView dgvBaselines = null!;
        private WinFormsButton btnAddFeatureLines = null!;
        private WinFormsButton btnAddAlignments = null!;
        private WinFormsButton btnRemoveRows = null!;
        private WinFormsButton btnZoomRows = null!;
        private WinFormsLabel lblSummary = null!;
        private WinFormsButton btnExecute = null!;
        private WinFormsButton btnCancel = null!;

        public TaoCorridorTheoCauKienForm(Database db, Editor ed)
        {
            _db = db;
            _ed = ed;
            LoadCatalogs();
            BuildLayout();
            RestoreLastSettings();
            UpdateUiState();
        }

        private void LoadCatalogs()
        {
            using (Transaction tr = _db.TransactionManager.StartOpenCloseTransaction())
            {
                CivilDocument cdoc = CivilDocument.GetCivilDocument(_db);
                foreach (ObjectId id in cdoc.CorridorCollection)
                    if (tr.GetObject(id, OpenMode.ForRead) is Corridor c) _corridorList.Add((c.Name, id));
                foreach (ObjectId id in cdoc.AssemblyCollection)
                    if (tr.GetObject(id, OpenMode.ForRead) is Assembly a) _assemblyList.Add((a.Name, id));
                foreach (ObjectId id in cdoc.GetSurfaceIds())
                    if (tr.GetObject(id, OpenMode.ForRead) is CivSurface s) _surfaceList.Add((s.Name, id));
                tr.Commit();
            }
            _corridorList.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            _assemblyList.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            _surfaceList.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }

        private ObjectId GetSelectedCorridorId()
        {
            int idx = cmbCorridor.SelectedIndex - 1;
            return idx >= 0 && idx < _corridorList.Count ? _corridorList[idx].Id : ObjectId.Null;
        }

        private ObjectId GetSelectedAssemblyId()
        {
            int idx = cmbAssembly.SelectedIndex;
            return idx >= 0 && idx < _assemblyList.Count ? _assemblyList[idx].Id : ObjectId.Null;
        }

        private ObjectId GetSelectedSurfaceId()
        {
            int idx = cmbSurface.SelectedIndex - 1;
            return idx >= 0 && idx < _surfaceList.Count ? _surfaceList[idx].Id : ObjectId.Null;
        }

        private void SelectAssembly(ObjectId id)
        {
            int idx = _assemblyList.FindIndex(a => a.Id == id);
            if (idx >= 0) cmbAssembly.SelectedIndex = idx;
        }

        private void SelectSurface(ObjectId id)
        {
            int idx = _surfaceList.FindIndex(s => s.Id == id);
            cmbSurface.SelectedIndex = idx >= 0 ? idx + 1 : 0;
        }

        private void SetOffsetTargets(IEnumerable<ObjectId> ids)
        {
            _offsetTargetIds.Clear();
            _offsetTargetIds.AddRange(ids.Where(id => !id.IsNull && id.IsValid && !id.IsErased).Distinct());
            lblOffsetTargets.Text = _offsetTargetIds.Count > 0
                ? $"{_offsetTargetIds.Count} đối tượng"
                : "(Không có)";
        }

        /// <summary>Chọn Corridor khác: nạp lại danh sách Baseline (và thiết lập chung nếu được yêu cầu).</summary>
        private void OnCorridorChanged(bool applyCorridorSettings)
        {
            ObjectId corrId = GetSelectedCorridorId();
            txtNewName.Enabled = corrId.IsNull;

            dgvBaselines.Rows.Clear();
            _loadedExistingNames.Clear();

            if (!corrId.IsNull)
            {
                CorridorSnapshot snap = TaoCorridorTheoCauKienService.ReadCorridorSnapshot(_db, corrId);
                foreach (BaselineItem item in snap.Items)
                {
                    AddRow(item);
                    _loadedExistingNames.Add(item.ExistingBaselineName);
                }

                if (applyCorridorSettings && snap.HasRegionSettings)
                {
                    SelectAssembly(snap.AssemblyId);
                    SelectSurface(snap.SurfaceId);
                    SetOffsetTargets(snap.OffsetTargetIds);
                    PersistentState.SetValueSafe(numFreqTangent, (decimal)snap.FreqTangent);
                    PersistentState.SetValueSafe(numFreqCurve, (decimal)snap.FreqCurve);
                }
            }
            UpdateUiState();
        }

        private void AddRow(BaselineItem item)
        {
            bool isFl = item.SourceType == BaselineSourceType.FeatureLine;
            int rowIdx = dgvBaselines.Rows.Add(
                isFl ? "FeatureLine" : "Alignment",
                item.DisplayName,
                null,
                item.IsExisting ? "✓ Đã có" : "✨ Mới");

            DataGridViewRow row = dgvBaselines.Rows[rowIdx];
            row.Tag = item;
            row.Cells["colStatus"].Style.ForeColor = item.IsExisting ? Color.FromArgb(16, 124, 65) : Color.FromArgb(145, 85, 0);

            if (isFl)
            {
                row.Cells["colProfile"] = new DataGridViewTextBoxCell { Value = FeatureLineProfileText };
                row.Cells["colProfile"].ReadOnly = true;
                row.Cells["colProfile"].Style.ForeColor = Color.Gray;
                return;
            }

            var profiles = GetProfilesCached(item.EntityId);
            var cell = (DataGridViewComboBoxCell)row.Cells["colProfile"];
            cell.Items.Clear();
            foreach (var p in profiles) cell.Items.Add(p.Name);

            var current = profiles.FirstOrDefault(p => p.Id == item.ProfileId);
            if (current.Id.IsNull && profiles.Count > 0)
            {
                current = profiles[0];
                item.ProfileId = current.Id;
            }
            _suppressEvents = true;
            try { cell.Value = current.Name; }
            finally { _suppressEvents = false; }
        }

        private List<(string Name, ObjectId Id)> GetProfilesCached(ObjectId alignmentId)
        {
            if (_profilesByAlignment.TryGetValue(alignmentId, out var cached)) return cached;

            var list = new List<(string, ObjectId)>();
            if (!alignmentId.IsNull && alignmentId.IsValid && !alignmentId.IsErased)
            {
                using (Transaction tr = _db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(alignmentId, OpenMode.ForRead) is Alignment al)
                        list = TaoCorridorTheoCauKienService.GetProfiles(tr, al);
                    tr.Commit();
                }
            }
            _profilesByAlignment[alignmentId] = list;
            return list;
        }

        private void DgvBaselines_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            if (_suppressEvents || e.RowIndex < 0 || dgvBaselines.Columns[e.ColumnIndex].Name != "colProfile") return;
            if (dgvBaselines.Rows[e.RowIndex].Tag is not BaselineItem item || item.SourceType != BaselineSourceType.Alignment) return;

            string name = Convert.ToString(dgvBaselines.Rows[e.RowIndex].Cells[e.ColumnIndex].Value) ?? "";
            var found = GetProfilesCached(item.EntityId).FirstOrDefault(p => p.Name == name);
            if (!found.Id.IsNull) item.ProfileId = found.Id;
        }

        private List<BaselineItem> GetGridItems()
        {
            var items = new List<BaselineItem>();
            foreach (DataGridViewRow row in dgvBaselines.Rows)
            {
                if (row.Tag is BaselineItem item) items.Add(item);
            }
            return items;
        }

        private void UpdateUiState()
        {
            var items = GetGridItems();
            int existing = items.Count(i => i.IsExisting);
            int added = items.Count - existing;
            int removed = _loadedExistingNames.Count - existing;
            bool isUpdate = !GetSelectedCorridorId().IsNull;

            btnExecute.Text = isUpdate ? "🔄 Cập nhật Corridor" : "🏗 Tạo Corridor";
            lblSummary.Text = items.Count == 0 && removed == 0
                ? "Chưa có đường cơ sở — thêm FeatureLine hoặc Alignment."
                : $"{items.Count} đường cơ sở: +{added} mới | ={existing} đã có" + (removed > 0 ? $" | -{removed} sẽ gỡ" : "");

            bool hasRows = items.Count > 0;
            btnRemoveRows.Enabled = hasRows;
            btnZoomRows.Enabled = hasRows;
        }

        private void BtnExecute_Click(object? sender, EventArgs e)
        {
            dgvBaselines.EndEdit();
            var items = GetGridItems();
            ObjectId corrId = GetSelectedCorridorId();
            ObjectId asmId = GetSelectedAssemblyId();
            string newName = txtNewName.Text.Trim();

            string? error = null;
            if (asmId.IsNull)
                error = "Chưa chọn Mặt cắt (Assembly).";
            else if (items.Count == 0 && (corrId.IsNull || _loadedExistingNames.Count == 0))
                error = "Chưa có FeatureLine / Alignment nào trong danh sách.";
            else if (corrId.IsNull && string.IsNullOrWhiteSpace(newName))
                error = "Hãy nhập tên Corridor mới.";
            else if (corrId.IsNull && _corridorList.Any(c => c.Name.Equals(newName, StringComparison.OrdinalIgnoreCase)))
                error = $"Corridor '{newName}' đã tồn tại — hãy chọn nó trong danh sách hoặc đặt tên khác.";

            if (error != null)
            {
                MessageBox.Show(error, "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SaveCurrentSettings();
            Options = new TaoCorridorTheoCauKienOptions
            {
                ExistingCorridorId = corrId,
                NewCorridorName = newName,
                AssemblyId = asmId,
                AssemblyName = _assemblyList[cmbAssembly.SelectedIndex].Name,
                TargetSurfaceId = GetSelectedSurfaceId(),
                OffsetTargetIds = new List<ObjectId>(_offsetTargetIds),
                FreqTangent = (double)numFreqTangent.Value,
                FreqCurve = (double)numFreqCurve.Value,
                Items = items
            };

            FormAccepted = true;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
