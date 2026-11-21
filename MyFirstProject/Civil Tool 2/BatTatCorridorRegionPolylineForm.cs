using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using CivilDocument = Autodesk.Civil.ApplicationServices.CivilDocument;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Civil_Tool_2
{
    /// <summary>
    /// Form tối giản cho lệnh CTC_Bat_Tat_Corridor_Region_Polyline:
    /// chỉ bật các Region nằm bên trong hoặc bị Polyline cắt qua, tắt các Region bên ngoài.
    /// </summary>
    public class BatTatCorridorRegionPolylineForm : Form
    {
        private static ObjectId _lastCorridorId = ObjectId.Null;
        private static ObjectId _lastPolylineId = ObjectId.Null;
        private static bool _lastAutoRebuild = true;
        private static Size _lastFormSize = Size.Empty;
        private static readonly Color WarningColor = Color.FromArgb(160, 90, 0);

        private readonly Database _db;
        private readonly Editor _ed;
        private bool _isLoading;
        private CorridorPolylineAnalysisSummary? _lastAnalysisSummary;
        private ObjectId _analyzedCorridorId = ObjectId.Null;
        private ObjectId _analyzedPolylineId = ObjectId.Null;

        public ObjectId SelectedCorridorId { get; private set; } = ObjectId.Null;
        public ObjectId SelectedPolylineId { get; private set; } = ObjectId.Null;
        public bool AutoRebuild => chkAutoRebuild.Checked;
        public bool FormAccepted { get; private set; }
        public CorridorPolylineAnalysisSummary? LastAnalysisSummary =>
            _analyzedCorridorId == SelectedCorridorId && _analyzedPolylineId == SelectedPolylineId
                ? _lastAnalysisSummary
                : null;

        private WinFormsComboBox cmbCorridor = null!;
        private WinFormsButton btnPickCorridor = null!;
        private WinFormsTextBox txtPolylineInfo = null!;
        private WinFormsButton btnPickPolyline = null!;
        private WinFormsLabel lblModeInfo = null!;
        private WinFormsLabel lblSummary = null!;
        private CheckBox chkAutoRebuild = null!;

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

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "CTC - Bật Region Corridor trong Polyline", new Size(580, 340));
            Size = new Size(620, 420);
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            cmbCorridor = DrawingComboBoxes.CreateDropDown(260);
            cmbCorridor.AccessibleName = "Danh sách Corridor";
            cmbCorridor.SelectedIndexChanged += (_, _) =>
            {
                if (_isLoading) return;
                SelectedCorridorId = DrawingComboBoxes.GetSelectedId(cmbCorridor);
                AnalyzeCurrentSelection();
            };

            btnPickCorridor = FormBuilder.ActionButton("Chọn...", ButtonKind.Normal, 95);
            btnPickCorridor.AccessibleName = "Chọn Corridor trên bản vẽ";
            btnPickCorridor.Click += BtnPickCorridor_Click;

            txtPolylineInfo = new WinFormsTextBox
            {
                ReadOnly = true, BackColor = Color.WhiteSmoke,
                Text = "Chưa chọn Polyline ranh giới", AccessibleName = "Thông tin Polyline ranh giới"
            };

            btnPickPolyline = FormBuilder.ActionButton("Chọn...", ButtonKind.Normal, 95);
            btnPickPolyline.AccessibleName = "Chọn Polyline ranh giới trên bản vẽ";
            btnPickPolyline.Click += BtnPickPolyline_Click;

            var grpInput = new FieldGroup("1. Đối tượng đầu vào", toolTip)
                .AddRow("Corridor:", cmbCorridor, btnPickCorridor, "Chọn Corridor cần lọc bật/tắt Region")
                .AddRow("Polyline ranh giới:", txtPolylineInfo, btnPickPolyline, "Chọn Polyline bao vùng Region cần bật");

            lblModeInfo = FormBuilder.Label(
                "Chế độ: Chỉ BẬT các Region nằm bên trong hoặc bị Polyline cắt qua; tự động TẮT các Region bên ngoài.");
            lblModeInfo.ForeColor = Color.FromArgb(15, 75, 140);
            lblModeInfo.MaximumSize = new Size(540, 0);
            lblModeInfo.Margin = new Padding(3, 4, 3, 8);

            lblSummary = FormBuilder.Label("Chưa phân tích dữ liệu.", bold: true);
            lblSummary.MinimumSize = new Size(0, 42);
            lblSummary.MaximumSize = new Size(540, 0);
            lblSummary.Margin = new Padding(3, 2, 3, 8);

            chkAutoRebuild = FormBuilder.CheckBox("Tự động Rebuild Corridor sau khi áp dụng", true);
            chkAutoRebuild.AccessibleName = "Tự động Rebuild Corridor";

            var grpResult = new FieldGroup("2. Kết quả phân tích & Tùy chọn", toolTip)
                .AddFullRow(lblModeInfo)
                .AddFullRow(lblSummary)
                .AddFullRow(chkAutoRebuild, "Cập nhật lại mô hình Corridor ngay sau khi đổi trạng thái Region");

            WinFormsButton btnApply = FormBuilder.ActionButton("Thực thi", ButtonKind.Primary, 120);
            btnApply.Click += BtnApply_Click;
            WinFormsButton btnCancel = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 95);
            btnCancel.DialogResult = DialogResult.Cancel;

            AcceptButton = btnApply;
            CancelButton = btnCancel;
            FormBuilder.BuildBody(this, FormBuilder.ButtonBar(btnApply, btnCancel), grpInput.Box, grpResult.Box);

            ClientSizeChanged += (_, _) =>
            {
                int w = Math.Max(460, ClientSize.Width - 65);
                lblModeInfo.MaximumSize = new Size(w, 0);
                lblSummary.MaximumSize = new Size(w, 0);
            };
        }

        private void RestoreLastSettings()
        {
            PersistentState.RestoreFormSize(this, _lastFormSize);
            chkAutoRebuild.Checked = _lastAutoRebuild;
            SelectedCorridorId = PersistentState.IsAlive(_lastCorridorId, _db) ? _lastCorridorId : ObjectId.Null;
            SelectedPolylineId = PersistentState.IsAlive(_lastPolylineId, _db) ? _lastPolylineId : ObjectId.Null;
            UpdatePolylineInfoText();
        }

        private void SaveCurrentSettings()
        {
            _lastCorridorId = SelectedCorridorId;
            _lastPolylineId = SelectedPolylineId;
            _lastAutoRebuild = chkAutoRebuild.Checked;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }

        private void LoadCorridors()
        {
            _isLoading = true;
            try
            {
                var items = new List<NamedObjectItem>();
                using (Transaction tr = _db.TransactionManager.StartOpenCloseTransaction())
                {
                    CivilDocument? cdoc = CivilDocument.GetCivilDocument(_db);
                    if (cdoc != null)
                        foreach (ObjectId id in cdoc.CorridorCollection)
                            if (!id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Corridor c)
                                items.Add(new NamedObjectItem(c.Name, id));
                    tr.Commit();
                }

                items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                DrawingComboBoxes.Fill(cmbCorridor, items);
                if (!PersistentState.IsAlive(SelectedCorridorId, _db) || !DrawingComboBoxes.SelectById(cmbCorridor, SelectedCorridorId))
                    SelectedCorridorId = DrawingComboBoxes.GetSelectedId(cmbCorridor);
            }
            catch (System.Exception ex) { _ed.WriteMessage($"\n[Cảnh báo nạp Corridor]: {ex.Message}"); }
            finally { _isLoading = false; }
        }

        private void UpdatePolylineInfoText()
        {
            if (!PersistentState.IsAlive(SelectedPolylineId, _db))
            {
                SelectedPolylineId = ObjectId.Null;
                txtPolylineInfo.Text = "Chưa chọn Polyline ranh giới";
                return;
            }
            try
            {
                using Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();
                if (tr.GetObject(SelectedPolylineId, OpenMode.ForRead) is Polyline pl)
                    txtPolylineInfo.Text = $"Layer: {pl.Layer} | {(pl.Closed ? "Kín" : "Hở")} | {pl.NumberOfVertices} đỉnh | L = {pl.Length:F1}m";
                else if (tr.GetObject(SelectedPolylineId, OpenMode.ForRead) is Curve cv)
                {
                    double len = Math.Abs(cv.GetDistanceAtParameter(cv.EndParam) - cv.GetDistanceAtParameter(cv.StartParam));
                    txtPolylineInfo.Text = $"Layer: {cv.Layer} | {(cv.Closed ? "Kín" : "Hở")} | L = {len:F1}m";
                }
                tr.Commit();
            }
            catch { txtPolylineInfo.Text = "Polyline ranh giới hợp lệ"; }
        }

        private void BtnPickCorridor_Click(object? sender, EventArgs e)
        {
            ObjectId picked = PickEntity("\nChọn Corridor trên bản vẽ: ", "\nĐối tượng không phải là Corridor.", typeof(Corridor));
            if (picked.IsNull) return;
            SelectedCorridorId = picked;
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
            SelectedPolylineId = picked;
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
            _lastAnalysisSummary = null;
            _analyzedCorridorId = ObjectId.Null;
            _analyzedPolylineId = ObjectId.Null;

            if (!PersistentState.IsAlive(SelectedCorridorId, _db))
            {
                SetSummary("Vui lòng chọn Corridor để kiểm tra các Region.", WarningColor); return;
            }
            if (!PersistentState.IsAlive(SelectedPolylineId, _db))
            {
                SetSummary("Vui lòng chọn Polyline ranh giới trên bản vẽ để phân tích.", WarningColor); return;
            }

            Cursor.Current = Cursors.WaitCursor;
            try
            {
                using Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();
                var corridor = tr.GetObject(SelectedCorridorId, OpenMode.ForRead) as Corridor;
                var boundary = tr.GetObject(SelectedPolylineId, OpenMode.ForRead) as Curve;
                if (corridor == null || boundary == null)
                {
                    SetSummary("Không đọc được Corridor hoặc Polyline đã chọn.", Color.DarkRed); tr.Commit(); return;
                }
                CorridorPolylineAnalysisSummary summary = CorridorRegionPolylineAnalyzer.Analyze(tr, corridor, boundary);
                tr.Commit();
                _lastAnalysisSummary = summary;
                _analyzedCorridorId = SelectedCorridorId;
                _analyzedPolylineId = SelectedPolylineId;
                DisplayAnalysisSummary(summary);
            }
            catch (System.Exception ex) { SetSummary($"Lỗi phân tích Region: {ex.Message}", Color.DarkRed); }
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

        private void BtnApply_Click(object? sender, EventArgs e)
        {
            if (!PersistentState.IsAlive(SelectedCorridorId, _db))
            {
                MessageBox.Show("Vui lòng chọn Corridor hợp lệ trước khi thực thi.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning); return;
            }
            if (!PersistentState.IsAlive(SelectedPolylineId, _db))
            {
                MessageBox.Show("Vui lòng chọn Polyline ranh giới hợp lệ trước khi thực thi.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning); return;
            }

            SaveCurrentSettings();
            FormAccepted = true;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
