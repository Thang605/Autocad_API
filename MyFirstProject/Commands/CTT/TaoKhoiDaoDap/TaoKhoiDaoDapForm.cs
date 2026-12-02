using System;
using System.Collections.Generic;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    /// <summary>Form lệnh CTT_Tao_Khoi_Dao_Dap_3D_Solid - phần SỰ KIỆN và LOGIC UI.</summary>
    public partial class TaoKhoiDaoDapForm : Form
    {
        private readonly Database _db;
        private readonly Editor _ed;
        private readonly List<ObjectId> _boundaryIds = new List<ObjectId>();

        public TaoKhoiDaoDapOptions Options { get; private set; } = new TaoKhoiDaoDapOptions();

        public TaoKhoiDaoDapForm(Database db, Editor ed)
        {
            _db = db;
            _ed = ed;

            BuildLayout();
            LoadDrawingData();
            RestoreLastSettings();
            FormClosing += (s, e) => SaveCurrentSettings();
        }

        private void LoadDrawingData()
        {
            List<NamedObjectItem> surfaces = TaoKhoiDaoDapService.GetElevationSurfaces(_db);
            DrawingComboBoxes.Fill(cboBaseSurface, surfaces);
            DrawingComboBoxes.Fill(cboCompSurface, surfaces);

            if (surfaces.Count >= 2)
            {
                SelectPreferredSurface(cboBaseSurface, new[] { "EG", "TN", "TU_NHIEN", "TU NHIEN", "HIEN_TRANG", "NATURAL" }, 0);
                SelectPreferredSurface(cboCompSurface, new[] { "TK", "THIET_KE", "THIET KE", "FG", "DATUM", "TOP", "DESIGN" }, 1);
                if (cboBaseSurface.SelectedIndex == cboCompSurface.SelectedIndex)
                {
                    cboCompSurface.SelectedIndex = cboBaseSurface.SelectedIndex == 0 ? 1 : 0;
                }
            }

            List<string> layers = DrawingComboBoxes.GetLayerNames(_db);
            FillLayerComboBox(cboCutLayer, layers, "DAO_3D_SOLID");
            FillLayerComboBox(cboFillLayer, layers, "DAP_3D_SOLID");
        }

        private static void FillLayerComboBox(WinFormsComboBox cbo, List<string> drawingLayers, string defaultLayer)
        {
            var merged = new List<string>(drawingLayers.Count + 1);
            if (!drawingLayers.Exists(x => string.Equals(x, defaultLayer, StringComparison.OrdinalIgnoreCase)))
            {
                merged.Add(defaultLayer);
            }
            merged.AddRange(drawingLayers);
            DrawingComboBoxes.Fill(cbo, merged, defaultLayer);
        }

        private static void SelectPreferredSurface(WinFormsComboBox cbo, string[] keywords, int fallbackIndex)
        {
            for (int i = 0; i < cbo.Items.Count; i++)
            {
                string name = cbo.Items[i]?.ToString() ?? string.Empty;
                foreach (string kw in keywords)
                {
                    if (name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cbo.SelectedIndex = i;
                        return;
                    }
                }
            }
            if (fallbackIndex >= 0 && fallbackIndex < cbo.Items.Count)
            {
                cbo.SelectedIndex = fallbackIndex;
            }
        }

        private void PickSurfaceOnCanvas(WinFormsComboBox targetCombo, string prompt)
        {
            using (_ed.StartUserInteraction(this))
            {
                var peo = new PromptEntityOptions(prompt);
                peo.SetRejectMessage("\nĐối tượng phải là TinSurface hoặc GridSurface.");
                peo.AddAllowedClass(typeof(TinSurface), true);
                peo.AddAllowedClass(typeof(GridSurface), true);

                PromptEntityResult per = _ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK) return;

                if (!DrawingComboBoxes.SelectById(targetCombo, per.ObjectId))
                {
                    LoadDrawingData();
                    DrawingComboBoxes.SelectById(targetCombo, per.ObjectId);
                }
            }
        }

        private void BtnSwapSurfaces_Click(object? sender, EventArgs e)
        {
            int iBase = cboBaseSurface.SelectedIndex;
            int iComp = cboCompSurface.SelectedIndex;
            if (iBase < 0 || iComp < 0) return;

            cboBaseSurface.SelectedIndex = iComp;
            cboCompSurface.SelectedIndex = iBase;
        }

        private void BtnPickBoundary_Click(object? sender, EventArgs e)
        {
            using (_ed.StartUserInteraction(this))
            {
                var filter = new SelectionFilter(new[]
                {
                    new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE,CIRCLE,ELLIPSE")
                });
                var pso = new PromptSelectionOptions
                {
                    MessageForAdding = "\nChọn các đường bao khép kín (Polyline/Circle/Ellipse): "
                };
                PromptSelectionResult psr = _ed.GetSelection(pso, filter);
                if (psr.Status != PromptStatus.OK) return;

                _boundaryIds.Clear();
                _boundaryIds.AddRange(psr.Value.GetObjectIds());
            }
            UpdateBoundarySummary();
        }

        private void BtnClearBoundary_Click(object? sender, EventArgs e)
        {
            _boundaryIds.Clear();
            UpdateBoundarySummary();
        }

        private void BtnPreview_Click(object? sender, EventArgs e)
        {
            if (!ValidateSurfacesOnly()) return;

            Cursor previousCursor = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                TaoKhoiDaoDapOptions opts = ReadOptionsFromControls();
                CutFillPreviewStats stats = TaoKhoiDaoDapService.AnalyzePreview(_db, opts);
                if (!stats.Success)
                {
                    lblPreviewResult.Text = $"Không tính được: {stats.Message}";
                    return;
                }

                string extraNote = stats.FilteredMicroZoneCount > 0
                    ? $"\nĐã lọc {stats.FilteredMicroZoneCount} vùng nhiễu nhỏ (< {opts.MinVolumeTolerance:0.###} m³, tổng {stats.FilteredMicroVolume:N3} m³)."
                    : string.Empty;

                lblPreviewResult.Text =
                    $"Đào (Cut):  {stats.CutVolume:N3} m³  |  Diện tích: {stats.CutArea:N2} m²  ({stats.CutZoneCount} vùng)\n" +
                    $"Đắp (Fill): {stats.FillVolume:N3} m³  |  Diện tích: {stats.FillArea:N2} m²  ({stats.FillZoneCount} vùng)\n" +
                    $"Chênh lệch (Đắp - Đào): {stats.NetVolume:+#,##0.000;-#,##0.000;0.000} m³{extraNote}";
            }
            catch (Exception ex)
            {
                lblPreviewResult.Text = $"Lỗi tính thử: {ex.Message}";
            }
            finally
            {
                Cursor = previousCursor;
            }
        }

        private void BtnExecute_Click(object? sender, EventArgs e)
        {
            if (!ValidateInput()) return;

            Options = ReadOptionsFromControls();
            DialogResult = DialogResult.OK;
            Close();
        }

        private bool ValidateSurfacesOnly()
        {
            ObjectId baseId = DrawingComboBoxes.GetSelectedId(cboBaseSurface);
            ObjectId compId = DrawingComboBoxes.GetSelectedId(cboCompSurface);

            if (!PersistentState.IsAlive(baseId, _db))
            {
                MessageBox.Show(this, "Chưa chọn Mặt gốc (Base Surface) hợp lệ.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboBaseSurface.Focus();
                return false;
            }
            if (!PersistentState.IsAlive(compId, _db))
            {
                MessageBox.Show(this, "Chưa chọn Mặt so sánh (Comparison Surface) hợp lệ.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboCompSurface.Focus();
                return false;
            }
            if (baseId == compId)
            {
                MessageBox.Show(this, "Mặt gốc và Mặt so sánh phải khác nhau.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboCompSurface.Focus();
                return false;
            }
            return true;
        }

        private bool ValidateInput()
        {
            if (!ValidateSurfacesOnly()) return false;

            if (!chkCreateCut.Checked && !chkCreateFill.Checked)
            {
                MessageBox.Show(this, "Vui lòng chọn tạo ít nhất một loại khối: Đào (Cut) hoặc Đắp (Fill).", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                chkCreateCut.Focus();
                return false;
            }

            if (chkCreateCut.Checked && string.IsNullOrWhiteSpace(cboCutLayer.Text))
            {
                MessageBox.Show(this, "Vui lòng chọn hoặc nhập tên Layer cho khối Đào.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboCutLayer.Focus();
                return false;
            }
            if (chkCreateFill.Checked && string.IsNullOrWhiteSpace(cboFillLayer.Text))
            {
                MessageBox.Show(this, "Vui lòng chọn hoặc nhập tên Layer cho khối Đắp.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cboFillLayer.Focus();
                return false;
            }

            return true;
        }

        private void UpdateLayerControlsState()
        {
            cboCutLayer.Enabled = chkCreateCut.Checked;
            cboFillLayer.Enabled = chkCreateFill.Checked;
        }

        private void UpdateMergeControlsState()
        {
            bool mergeEnabled = cboMergeMode.SelectedIndex != 2;
            nudMaxMergedTris.Enabled = mergeEnabled;
            nudMaxMergeSeconds.Enabled = mergeEnabled;
        }

        private void UpdateBoundarySummary()
        {
            int count = PersistentState.FilterAlive(_boundaryIds, _db).Count;
            lblBoundarySummary.Text = count == 0
                ? "Toàn bộ vùng chồng lấn của 2 mặt phẳng (chưa chọn đường bao)"
                : $"Đã chọn: {count} đường bao khép kín giới hạn phạm vi";
            btnClearBoundary.Enabled = count > 0;
        }
    }
}
