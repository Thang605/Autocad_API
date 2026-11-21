using System;
using System.Drawing;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    /// <summary>
    /// Form tối giản lệnh CTC_Bat_Tat_Corridor_Region_Polyline - phần SỰ KIỆN và LOGIC UI.
    /// Bố cục: BatTatCorridorRegionPolylineForm.Layout.cs | Ghi nhớ: BatTatCorridorRegionPolylineForm.Settings.cs.
    /// </summary>
    public partial class BatTatCorridorRegionPolylineForm : Form
    {
        private static readonly Color WarningColor = Color.FromArgb(160, 90, 0);

        private readonly Database _db;
        private readonly Editor _ed;
        private bool _isLoading;
        private ObjectId _selectedCorridorId = ObjectId.Null;
        private ObjectId _selectedPolylineId = ObjectId.Null;
        private CorridorPolylineAnalysisSummary? _lastAnalysisSummary;
        private ObjectId _analyzedCorridorId = ObjectId.Null;
        private ObjectId _analyzedPolylineId = ObjectId.Null;

        /// <summary>Thông số xác nhận sau khi nhấn Thực thi.</summary>
        public BatTatCorridorRegionPolylineOptions Options { get; private set; } = new();

        public BatTatCorridorRegionPolylineForm(Database db, Editor ed)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _ed = ed ?? throw new ArgumentNullException(nameof(ed));

            BuildLayout();
            RestoreLastSettings();
            LoadCorridors();
            AnalyzeCurrentSelection();
            FormClosing += (_, _) => SaveCurrentSettings();
        }

        private void LoadCorridors()
        {
            _isLoading = true;
            try
            {
                var items = BatTatCorridorRegionPolylineService.GetCorridorItems(_db);
                DrawingComboBoxes.Fill(cmbCorridor, items);
                if (!PersistentState.IsAlive(_selectedCorridorId, _db) || !DrawingComboBoxes.SelectById(cmbCorridor, _selectedCorridorId))
                    _selectedCorridorId = DrawingComboBoxes.GetSelectedId(cmbCorridor);
            }
            catch (Exception ex) { _ed.WriteMessage($"\n[Cảnh báo nạp Corridor]: {ex.Message}"); }
            finally { _isLoading = false; }
        }

        private void UpdatePolylineInfoText()
        {
            if (!PersistentState.IsAlive(_selectedPolylineId, _db))
            {
                _selectedPolylineId = ObjectId.Null;
                txtPolylineInfo.Text = "Chưa chọn Polyline ranh giới";
                return;
            }
            txtPolylineInfo.Text = BatTatCorridorRegionPolylineService.GetPolylineInfoText(_db, _selectedPolylineId);
        }

        private void BtnPickCorridor_Click(object? sender, EventArgs e)
        {
            ObjectId picked = PickEntity("\nChọn Corridor trên bản vẽ: ", "\nĐối tượng không phải là Corridor.", typeof(Corridor));
            if (picked.IsNull) return;
            _selectedCorridorId = picked;
            LoadCorridors();
            Update();
            AnalyzeCurrentSelection();
        }

        private void BtnPickPolyline_Click(object? sender, EventArgs e)
        {
            ObjectId picked = PickEntity("\nChọn Polyline ranh giới trên bản vẽ: ",
                "\nĐối tượng phải là Polyline (LWPOLYLINE, POLYLINE2D hoặc POLYLINE3D).",
                typeof(Polyline), typeof(Polyline2d), typeof(Polyline3d));
            if (picked.IsNull) return;
            _selectedPolylineId = picked;
            UpdatePolylineInfoText();
            Update();
            AnalyzeCurrentSelection();
        }

        private ObjectId PickEntity(string prompt, string rejectMessage, params Type[] allowedClasses)
        {
            using var interaction = _ed.StartUserInteraction(this);
            var peo = new PromptEntityOptions(prompt);
            peo.SetRejectMessage(rejectMessage);
            foreach (Type type in allowedClasses) peo.AddAllowedClass(type, true);
            PromptEntityResult per = _ed.GetEntity(peo);
            interaction.End();
            return per.Status == PromptStatus.OK ? per.ObjectId : ObjectId.Null;
        }

        private void AnalyzeCurrentSelection()
        {
            _lastAnalysisSummary = null; _analyzedCorridorId = ObjectId.Null; _analyzedPolylineId = ObjectId.Null;

            if (!PersistentState.IsAlive(_selectedCorridorId, _db))
            {
                SetSummary("Vui lòng chọn Corridor để kiểm tra các Region.", WarningColor); return;
            }
            if (!PersistentState.IsAlive(_selectedPolylineId, _db))
            {
                SetSummary("Vui lòng chọn Polyline ranh giới trên bản vẽ để phân tích.", WarningColor); return;
            }

            Cursor.Current = Cursors.WaitCursor;
            try
            {
                var summary = BatTatCorridorRegionPolylineService.AnalyzePreview(_db, _selectedCorridorId, _selectedPolylineId);
                if (summary == null) { SetSummary("Không đọc được Corridor hoặc Polyline đã chọn.", Color.DarkRed); return; }
                _lastAnalysisSummary = summary; _analyzedCorridorId = _selectedCorridorId; _analyzedPolylineId = _selectedPolylineId;
                DisplayAnalysisSummary(summary);
            }
            catch (Exception ex) { SetSummary($"Lỗi phân tích Region: {ex.Message}", Color.DarkRed); }
            finally { Cursor.Current = Cursors.Default; }
        }

        private void DisplayAnalysisSummary(CorridorPolylineAnalysisSummary summary)
        {
            if (summary.TotalCount == 0) { SetSummary("Corridor đã chọn chưa có Region nào.", WarningColor); return; }

            string text = $"Tổng: {summary.TotalCount} Region → BẬT: {summary.EnableCount} " +
                          $"({summary.FullyInsideCount} nằm trong, {summary.IntersectingCount} bị cắt qua) | " +
                          $"TẮT: {summary.OutsideCount} (bên ngoài)";

            if (summary.BoundaryVertexCount < 2)
                text += "\n⚠ Polyline ranh giới không hợp lệ (cần tối thiểu 2 đỉnh).";
            else if (summary.BoundaryVertexCount == 2)
                text += "\nℹ Polyline chỉ có 2 đỉnh: chỉ xét các Region bị đoạn thẳng cắt qua.";
            else if (!summary.IsBoundaryClosed)
                text += "\nℹ Polyline chưa đóng kín (Closed = No): tự động khép kín cạnh cuối để xét vùng bên trong.";

            SetSummary(text, summary.EnableCount > 0 ? Color.DarkGreen : WarningColor);
        }

        private void SetSummary(string text, Color color) { lblSummary.ForeColor = color; lblSummary.Text = text; }

        private bool ValidateInput()
        {
            if (!PersistentState.IsAlive(_selectedCorridorId, _db))
            {
                MessageBox.Show(this, "Vui lòng chọn Corridor hợp lệ trước khi thực thi.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cmbCorridor.Focus();
                return false;
            }
            if (!PersistentState.IsAlive(_selectedPolylineId, _db))
            {
                MessageBox.Show(this, "Vui lòng chọn Polyline ranh giới hợp lệ trước khi thực thi.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnPickPolyline.Focus();
                return false;
            }
            return true;
        }

        private void BtnApply_Click(object? sender, EventArgs e)
        {
            if (!ValidateInput()) return;
            Options = ReadOptionsFromControls(includeCachedSummary: true);
            SaveCurrentSettings();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
