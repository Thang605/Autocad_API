using System;
using System.Collections.Generic;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    /// <summary>
    /// Form lệnh AT_Gop_3D_Solid - phần SỰ KIỆN và LOGIC UI.
    /// </summary>
    public partial class Gop3DSolidForm : Form
    {
        private static readonly char[] InvalidLayerChars = { '<', '>', '/', '\\', '"', ':', ';', '?', '*', '|', '=' };

        private readonly Database _db;
        private readonly Editor _ed;
        private readonly List<ObjectId> _sourceIds = new List<ObjectId>();
        private Gop3DSolidPreviewStats _lastPreview = new Gop3DSolidPreviewStats();
        private bool _isInitializing;

        public Gop3DSolidOptions Options { get; private set; } = new Gop3DSolidOptions();

        public Gop3DSolidForm(Database db, Editor ed, IReadOnlyList<ObjectId>? preselectedIds = null)
        {
            _db = db;
            _ed = ed;

            _isInitializing = true;
            BuildLayout();
            LoadDrawingData();
            RestoreLastSettings();

            if (preselectedIds != null && preselectedIds.Count > 0)
            {
                _sourceIds.Clear();
                _sourceIds.AddRange(PersistentState.FilterAlive(preselectedIds, _db));
                cboSourceScope.SelectedIndex = (int)SolidSourceScope.SelectedEntities;
            }

            _isInitializing = false;
            UpdateControlStates();
            RefreshPreview();
            FormClosing += (s, e) => SaveCurrentSettings();
        }

        private void LoadDrawingData()
        {
            List<string> layers = DrawingComboBoxes.GetLayerNames(_db);
            DrawingComboBoxes.Fill(cboFilterLayer, layers, "0");
            DrawingComboBoxes.Fill(cboTargetLayer, layers, "0");
        }

        private void OnSourceOptionChanged(object? sender, EventArgs e)
        {
            if (_isInitializing) return;
            UpdateControlStates();
            RefreshPreview();
        }

        private void UpdateControlStates()
        {
            var scope = (SolidSourceScope)Math.Max(0, cboSourceScope.SelectedIndex);
            cboFilterLayer.Enabled = scope == SolidSourceScope.BySelectedLayer;
            chkSkipHiddenLayers.Enabled = scope != SolidSourceScope.SelectedEntities;

            var layerMode = (TargetLayerMode)Math.Max(0, cboTargetLayerMode.SelectedIndex);
            cboTargetLayer.Enabled = layerMode == TargetLayerMode.CustomLayer;
            chkUnlockLockedLayers.Enabled = chkDeleteOriginals.Checked;
        }

        private void RefreshPreview()
        {
            try
            {
                Gop3DSolidOptions snapshot = ReadOptionsFromControls();
                _lastPreview = Gop3DSolidService.AnalyzePreview(_db, snapshot);
                lblSourceSummary.Text = _lastPreview.SummaryText;
            }
            catch (Exception ex)
            {
                _lastPreview = new Gop3DSolidPreviewStats();
                lblSourceSummary.Text = $"Không thể thống kê nhanh: {ex.Message}";
            }
        }

        private void BtnPickSource_Click(object? sender, EventArgs e)
        {
            using (_ed.StartUserInteraction(this))
            {
                var filterValues = chkIncludeBodies.Checked
                    ? new[]
                    {
                        new TypedValue((int)DxfCode.Operator, "<OR"),
                        new TypedValue((int)DxfCode.Start, "3DSOLID"),
                        new TypedValue((int)DxfCode.Start, "BODY"),
                        new TypedValue((int)DxfCode.Operator, "OR>")
                    }
                    : new[]
                    {
                        new TypedValue((int)DxfCode.Start, "3DSOLID")
                    };

                var pso = new PromptSelectionOptions
                {
                    MessageForAdding = chkIncludeBodies.Checked
                        ? "\nChọn các khối 3D Solid / Body cần gộp: "
                        : "\nChọn các khối 3D Solid cần gộp: "
                };

                PromptSelectionResult psr = _ed.GetSelection(pso, new SelectionFilter(filterValues));
                if (psr.Status == PromptStatus.OK && psr.Value != null)
                {
                    _sourceIds.Clear();
                    _sourceIds.AddRange(psr.Value.GetObjectIds());
                    cboSourceScope.SelectedIndex = (int)SolidSourceScope.SelectedEntities;
                }
            }

            UpdateControlStates();
            RefreshPreview();
        }

        private void BtnExecute_Click(object? sender, EventArgs e)
        {
            RefreshPreview();
            if (!ValidateInput()) return;

            Options = ReadOptionsFromControls();
            DialogResult = DialogResult.OK;
            Close();
        }

        private bool ValidateInput()
        {
            if (_lastPreview.TotalCount == 0)
            {
                MessageBox.Show(
                    this,
                    "Không tìm thấy đối tượng 3D Solid / Body hợp lệ trong phạm vi đã chọn.",
                    Text,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                btnPickSource.Focus();
                return false;
            }

            if (_lastPreview.SolidCount < 2 && _lastPreview.BodyCount == 0)
            {
                MessageBox.Show(
                    this,
                    "Hiện chỉ có 1 khối 3D Solid (không có Body cần chuyển đổi) nên chưa cần gộp.",
                    Text,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                cboSourceScope.Focus();
                return false;
            }

            if ((TargetLayerMode)Math.Max(0, cboTargetLayerMode.SelectedIndex) == TargetLayerMode.CustomLayer)
            {
                string layerName = (cboTargetLayer.Text ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(layerName) || layerName.IndexOfAny(InvalidLayerChars) >= 0)
                {
                    MessageBox.Show(
                        this,
                        "Tên Layer đích không hợp lệ hoặc đang để trống (không dùng ký tự <>/\\\":;?*|=).",
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    cboTargetLayer.Focus();
                    return false;
                }
            }

            return true;
        }
    }
}
