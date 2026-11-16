using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;

using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Document = Autodesk.AutoCAD.ApplicationServices.Document;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using FlowDirection = System.Windows.Forms.FlowDirection;

namespace Civil3DCsharp
{
    /// <summary>Chế độ xuất đối tượng Hatch sang KML/KMZ.</summary>
    public enum KmlHatchExportMode
    {
        /// <summary>Giữ nguyên như CAD: SOLID/Gradient tô vùng, Hatch có mẫu sọc xuất nét.</summary>
        CadFidelity = 0,
        /// <summary>Tô vùng màu kín cho mọi Hatch (KML Polygon).</summary>
        PolygonFillOnly = 1,
        /// <summary>Kết hợp nét sọc mẫu Hatch + Tô vùng nền mờ.</summary>
        PatternAndPolygonFill = 2
    }

    /// <summary>Form cấu hình xuất KML/KMZ với Persistent State và tương tác 2 chiều AutoCAD.</summary>
    public class ExportKmlSettingsForm : Form
    {
        private sealed class HatchModeItem
        {
            public KmlHatchExportMode Mode { get; }
            public string DisplayText { get; }

            public HatchModeItem(KmlHatchExportMode mode, string displayText)
            {
                Mode = mode;
                DisplayText = displayText;
            }

            public override string ToString() => DisplayText;
        }

        // Persistent state trong phiên AutoCAD
        private static Size _lastFormSize = Size.Empty;
        private static decimal _lastStandardWidth = 3.0m;
        private static decimal _lastBlockWidth = 1.5m;
        private static decimal _lastHatchWidth = 1.2m;
        private static decimal _lastTextWidth = 2.0m;
        private static KmlHatchExportMode _lastHatchMode = KmlHatchExportMode.CadFidelity;
        private static decimal _lastHatchOpacityPercent = 80m;
        private static bool _lastRespectCadTransparency = true;
        private static bool _lastOverrideTextColor = false;
        private static Color _lastSelectedTextColor = Color.Yellow;

        internal static List<ObjectId> LastSelectedIds { get; set; } = new List<ObjectId>();
        internal static string LastSaveDirectory { get; set; } = string.Empty;
        internal static int LastFilterIndex { get; set; } = 1;

        public double StandardLineWidth { get; private set; } = 3.0;
        public double BlockLineWidth { get; private set; } = 1.5;
        public double HatchLineWidth { get; private set; } = 1.2;
        public double TextLineWidth { get; private set; } = 2.0;
        public KmlHatchExportMode HatchMode { get; private set; } = KmlHatchExportMode.CadFidelity;
        public int HatchOpacityPercent { get; private set; } = 80;
        public bool RespectCadTransparency { get; private set; } = true;
        public bool OverrideTextColor { get; private set; } = false;
        public Color SelectedTextColor { get; private set; } = Color.Yellow;
        public List<ObjectId> SelectedObjectIds { get; private set; } = new List<ObjectId>();
        public bool FormAccepted { get; private set; } = false;

        private readonly Document? _doc;
        private readonly ToolTip _toolTip;
        private List<ObjectId> _workingSelection = new List<ObjectId>();
        private bool _loadedFromImplied = false;

        private WinFormsLabel lblSelectionStatus = null!;
        private WinFormsButton btnPickOnCad = null!;
        private WinFormsButton btnPickAfter = null!;

        private NumericUpDown numStandard = null!;
        private NumericUpDown numBlock = null!;
        private NumericUpDown numHatchWidth = null!;
        private NumericUpDown numText = null!;

        private WinFormsComboBox cboHatchMode = null!;
        private NumericUpDown numHatchOpacity = null!;
        private CheckBox chkRespectCadTransparency = null!;

        private CheckBox chkOverrideColor = null!;
        private Panel pnlColorPreview = null!;
        private WinFormsButton btnChooseColor = null!;

        private WinFormsButton btnOk = null!;
        private WinFormsButton btnCancel = null!;

        public ExportKmlSettingsForm(Document? doc = null)
        {
            _doc = doc ?? AcadApp.DocumentManager.MdiActiveDocument;
            _toolTip = FormBuilder.CreateToolTip(this);
            BuildLayout();
            LoadInitialSelection();
            RestoreLastSettings();
            UpdateSelectionStatusText();
        }

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Cấu hình xuất Google Earth KML / KMZ", new Size(580, 620));

            // 1. Nhóm đối tượng xuất
            lblSelectionStatus = FormBuilder.Label("Chưa chọn đối tượng nào.", bold: true);
            lblSelectionStatus.MaximumSize = new Size(520, 0);

            btnPickOnCad = FormBuilder.ActionButton("Chọn đối tượng trên CAD...", ButtonKind.Normal, 195);
            btnPickOnCad.Click += BtnPickOnCad_Click;

            btnPickAfter = FormBuilder.ActionButton("Quét chọn sau", ButtonKind.Normal, 140);
            btnPickAfter.Click += BtnPickAfter_Click;

            var selBtnPanel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Margin = new Padding(0, 4, 0, 2)
            };
            selBtnPanel.Controls.Add(btnPickOnCad);
            selBtnPanel.Controls.Add(btnPickAfter);

            var grpSelection = new FieldGroup("1. Đối tượng xuất", _toolTip)
                .AddFullRow(lblSelectionStatus, "Số lượng đối tượng hiện đang được chọn để xuất")
                .AddFullRow(selBtnPanel, "Chọn trực tiếp đối tượng trên bản vẽ hoặc để trống để quét chọn sau khi bấm Đồng ý");

            // 2. Nhóm độ dày nét vẽ
            numStandard = CreateWidthInput(3.0m);
            numBlock = CreateWidthInput(1.5m);
            numHatchWidth = CreateWidthInput(1.2m);
            numText = CreateWidthInput(2.0m);

            var grpLines = new FieldGroup("2. Độ dày nét vẽ KML (px)", _toolTip)
                .AddRow("Đường thông thường:", numStandard, null, "Độ dày nét cho Line, Polyline, Alignment, Leader")
                .AddRow("Đường trong Block / XRef:", numBlock, null, "Độ dày nét cho các đường nằm trong Block hoặc XRef")
                .AddRow("Nét mẫu Hatch / Viền Hatch:", numHatchWidth, null, "Độ dày nét cho gạch sọc mẫu Hatch và viền Polygon Hatch")
                .AddRow("Nét chữ Text / Label:", numText, null, "Độ dày nét vẽ vector cho Text, MText và Civil 3D Label");

            // 3. Nhóm thiết lập xuất Hatch
            cboHatchMode = DrawingComboBoxes.CreateDropDown(330);
            cboHatchMode.Items.Add(new HatchModeItem(KmlHatchExportMode.CadFidelity, "Giữ nguyên như CAD (SOLID/Gradient tô vùng, Hatch sọc xuất nét)"));
            cboHatchMode.Items.Add(new HatchModeItem(KmlHatchExportMode.PolygonFillOnly, "Tô vùng màu kín cho mọi Hatch (KML Polygon)"));
            cboHatchMode.Items.Add(new HatchModeItem(KmlHatchExportMode.PatternAndPolygonFill, "Kết hợp nét sọc mẫu Hatch + Tô vùng nền mờ"));
            cboHatchMode.DropDownWidth = 420;

            numHatchOpacity = FormBuilder.Number(10m, 100m, 80m, 0, 5m);
            numHatchOpacity.Width = 110;

            chkRespectCadTransparency = FormBuilder.CheckBox("Ưu tiên độ trong suốt (Transparency) gán trong CAD nếu có", true);

            var grpHatch = new FieldGroup("3. Thiết lập xuất Hatch", _toolTip)
                .AddRow("Chế độ xuất Hatch:", cboHatchMode, null, "Chọn cách hiển thị Hatch trên Google Earth")
                .AddRow("Độ đục tô vùng Hatch (%):", numHatchOpacity, null, "Độ đục mặc định (10% - 100%) cho Polygon tô màu Hatch")
                .AddFullRow(chkRespectCadTransparency, "Nếu Hatch hoặc Layer có đặt Transparency trong AutoCAD thì ưu tiên dùng giá trị đó");

            // 4. Nhóm màu chữ
            chkOverrideColor = FormBuilder.CheckBox("Ghi đè màu chữ / nhãn", false);
            chkOverrideColor.CheckedChanged += ChkOverrideColor_CheckedChanged;

            pnlColorPreview = new Panel
            {
                Size = new Size(44, 28),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.Yellow,
                Enabled = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(6, 6, 6, 6)
            };
            pnlColorPreview.Click += (_, _) => ChooseColor();

            btnChooseColor = FormBuilder.ActionButton("Chọn màu...", ButtonKind.Normal, 115);
            btnChooseColor.Enabled = false;
            btnChooseColor.Click += (_, _) => ChooseColor();

            var colorPanel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true
            };
            colorPanel.Controls.Add(chkOverrideColor);
            colorPanel.Controls.Add(pnlColorPreview);
            colorPanel.Controls.Add(btnChooseColor);

            var grpColor = new FieldGroup("4. Màu sắc chữ / Label", _toolTip)
                .AddFullRow(colorPanel, "Ghi đè toàn bộ màu Text / MText / Civil 3D Label khi xuất sang Google Earth");

            // Thanh nút đáy Form
            btnOk = FormBuilder.ActionButton("Đồng ý", ButtonKind.Primary, 120);
            btnOk.DialogResult = DialogResult.OK;
            btnOk.Click += BtnOk_Click;

            btnCancel = FormBuilder.ActionButton("Hủy bỏ", ButtonKind.Normal, 120);
            btnCancel.DialogResult = DialogResult.Cancel;

            var bar = FormBuilder.ButtonBar(btnOk, btnCancel);
            FormBuilder.BuildBody(this, bar, grpSelection.Box, grpLines.Box, grpHatch.Box, grpColor.Box);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        private static NumericUpDown CreateWidthInput(decimal defaultVal)
        {
            var nud = FormBuilder.Number(0.5m, 10.0m, defaultVal, 1, 0.5m);
            nud.Width = 110;
            return nud;
        }

        private void LoadInitialSelection()
        {
            _workingSelection.Clear();
            _loadedFromImplied = false;

            if (_doc == null) return;
            Database db = _doc.Database;
            Editor ed = _doc.Editor;

            try
            {
                PromptSelectionResult implied = ed.SelectImplied();
                if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
                {
                    foreach (SelectedObject sel in implied.Value)
                    {
                        if (sel != null && PersistentState.IsAlive(sel.ObjectId, db))
                        {
                            _workingSelection.Add(sel.ObjectId);
                        }
                    }
                    if (_workingSelection.Count > 0)
                    {
                        _loadedFromImplied = true;
                        return;
                    }
                }
            }
            catch { }

            List<ObjectId> aliveLast = PersistentState.FilterAlive(LastSelectedIds, db);
            if (aliveLast.Count > 0)
            {
                _workingSelection.AddRange(aliveLast);
            }
        }

        private void UpdateSelectionStatusText()
        {
            if (_workingSelection.Count > 0)
            {
                string sourceNote = _loadedFromImplied ? "đang chọn sẵn trên CAD" : "khôi phục từ lần chạy trước";
                lblSelectionStatus.Text = $"Đã nạp {_workingSelection.Count} đối tượng ({sourceNote}).";
                lblSelectionStatus.ForeColor = Color.FromArgb(0, 102, 204);
            }
            else
            {
                lblSelectionStatus.Text = "Chưa chọn đối tượng (sẽ hỏi quét chọn trên CAD sau khi bấm Đồng ý).";
                lblSelectionStatus.ForeColor = SystemColors.ControlText;
            }
        }

        private void BtnPickOnCad_Click(object? sender, EventArgs e)
        {
            if (_doc == null) return;
            Editor ed = _doc.Editor;

            using (ed.StartUserInteraction(this))
            {
                PromptSelectionOptions selOpts = new PromptSelectionOptions
                {
                    MessageForAdding = "\nChọn các đối tượng (Curve, Polyline, Hatch, Solid, Block, XRef, Text, MText, CogoPoint, Label) để xuất sang KML: "
                };
                PromptSelectionResult selRes = ed.GetSelection(selOpts);
                if (selRes.Status == PromptStatus.OK && selRes.Value != null && selRes.Value.Count > 0)
                {
                    _workingSelection.Clear();
                    foreach (SelectedObject sel in selRes.Value)
                    {
                        if (sel != null && PersistentState.IsAlive(sel.ObjectId, _doc.Database))
                        {
                            _workingSelection.Add(sel.ObjectId);
                        }
                    }
                    _loadedFromImplied = false;
                    UpdateSelectionStatusText();
                }
            }
        }

        private void BtnPickAfter_Click(object? sender, EventArgs e)
        {
            _workingSelection.Clear();
            _loadedFromImplied = false;
            UpdateSelectionStatusText();
        }

        private void ChkOverrideColor_CheckedChanged(object? sender, EventArgs e)
        {
            pnlColorPreview.Enabled = chkOverrideColor.Checked;
            btnChooseColor.Enabled = chkOverrideColor.Checked;
        }

        private void ChooseColor()
        {
            using ColorDialog cd = new ColorDialog { Color = pnlColorPreview.BackColor };
            if (cd.ShowDialog(this) == DialogResult.OK)
            {
                pnlColorPreview.BackColor = cd.Color;
                SelectedTextColor = cd.Color;
            }
        }

        private void RestoreLastSettings()
        {
            PersistentState.RestoreFormSize(this, _lastFormSize);
            PersistentState.SetValueSafe(numStandard, _lastStandardWidth);
            PersistentState.SetValueSafe(numBlock, _lastBlockWidth);
            PersistentState.SetValueSafe(numHatchWidth, _lastHatchWidth);
            PersistentState.SetValueSafe(numText, _lastTextWidth);

            int modeIndex = (int)_lastHatchMode;
            if (modeIndex >= 0 && modeIndex < cboHatchMode.Items.Count)
            {
                cboHatchMode.SelectedIndex = modeIndex;
            }
            else if (cboHatchMode.Items.Count > 0)
            {
                cboHatchMode.SelectedIndex = 0;
            }

            PersistentState.SetValueSafe(numHatchOpacity, _lastHatchOpacityPercent);
            chkRespectCadTransparency.Checked = _lastRespectCadTransparency;

            chkOverrideColor.Checked = _lastOverrideTextColor;
            pnlColorPreview.BackColor = _lastSelectedTextColor;
            pnlColorPreview.Enabled = chkOverrideColor.Checked;
            btnChooseColor.Enabled = chkOverrideColor.Checked;
        }

        private void SaveCurrentSettings()
        {
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
            _lastStandardWidth = numStandard.Value;
            _lastBlockWidth = numBlock.Value;
            _lastHatchWidth = numHatchWidth.Value;
            _lastTextWidth = numText.Value;

            if (cboHatchMode.SelectedItem is HatchModeItem item)
            {
                _lastHatchMode = item.Mode;
            }

            _lastHatchOpacityPercent = numHatchOpacity.Value;
            _lastRespectCadTransparency = chkRespectCadTransparency.Checked;
            _lastOverrideTextColor = chkOverrideColor.Checked;
            _lastSelectedTextColor = pnlColorPreview.BackColor;

            StandardLineWidth = (double)_lastStandardWidth;
            BlockLineWidth = (double)_lastBlockWidth;
            HatchLineWidth = (double)_lastHatchWidth;
            TextLineWidth = (double)_lastTextWidth;
            HatchMode = _lastHatchMode;
            HatchOpacityPercent = (int)_lastHatchOpacityPercent;
            RespectCadTransparency = _lastRespectCadTransparency;
            OverrideTextColor = _lastOverrideTextColor;
            SelectedTextColor = _lastSelectedTextColor;
            SelectedObjectIds = new List<ObjectId>(_workingSelection);
        }

        private void BtnOk_Click(object? sender, EventArgs e)
        {
            SaveCurrentSettings();
            FormAccepted = true;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveCurrentSettings();
            base.OnFormClosing(e);
        }
    }
}
