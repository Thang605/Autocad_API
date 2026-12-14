// (C) Copyright 2026 by T27
// Form giao diện người dùng cho lệnh Cắt / Clip 3D Solid bằng Polyline khép kín trên mặt bằng
//
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Acad_Tool
{
    public enum ClipSolidMode
    {
        KeepInside = 0,   // Giữ bên trong (Intersect)
        KeepOutside = 1,  // Giữ bên ngoài (Subtract)
        SplitBoth = 2     // Tách thành 2 khối (Inside + Outside)
    }

    /// <summary>
    /// Form giao diện điều khiển lệnh Clip 3D Solid
    /// </summary>
    public class Clip3dSolidForm : Form
    {
        #region Persistent State (Ghi nhớ lựa chọn)
        private static List<ObjectId> _lastSolidIds = new List<ObjectId>();
        private static List<ObjectId> _lastBoundaryIds = new List<ObjectId>();
        private static ObjectId _lastBoundaryId = ObjectId.Null;
        private static ClipSolidMode _lastMode = ClipSolidMode.KeepOutside;
        private static bool _lastDeleteOriginal = true;
        private static bool _lastAssignLayer = false;
        private static string _lastLayerInside = "SOLID_INSIDE";
        private static string _lastLayerOutside = "SOLID_OUTSIDE";
        private static decimal _lastBuffer = 1.0m;
        private static Size _lastFormSize = Size.Empty;
        #endregion

        #region Public Properties
        public List<ObjectId> SelectedSolidIds { get; private set; } = new List<ObjectId>();
        public List<ObjectId> SelectedBoundaryIds { get; private set; } = new List<ObjectId>();
        public ObjectId BoundaryId => SelectedBoundaryIds.Count > 0 ? SelectedBoundaryIds[0] : ObjectId.Null;
        public ClipSolidMode ClipMode { get; private set; } = ClipSolidMode.KeepOutside;
        public bool DeleteOriginal { get; private set; } = true;
        public bool AssignLayer { get; private set; } = false;
        public string LayerInside { get; private set; } = "SOLID_INSIDE";
        public string LayerOutside { get; private set; } = "SOLID_OUTSIDE";
        public double BufferHeight { get; private set; } = 1.0;
        public bool IsConfirmed { get; private set; } = false;
        #endregion

        #region UI Controls
        private ToolTip _toolTip;
        private WinFormsButton btnPickSolids;
        private WinFormsButton btnSelectAllSolids;
        private WinFormsLabel lblSolidStatus;

        private WinFormsButton btnPickBoundary;
        private WinFormsLabel lblBoundaryStatus;

        private RadioButton radInside;
        private RadioButton radOutside;
        private RadioButton radSplit;

        private CheckBox chkDeleteOriginal;
        private NumericUpDown nudBuffer;
        private CheckBox chkAssignLayer;
        private WinFormsComboBox cboLayerInside;
        private WinFormsComboBox cboLayerOutside;

        private WinFormsButton btnExecute;
        private WinFormsButton btnCancel;
        #endregion

        public Clip3dSolidForm()
        {
            InitializeComponent();
            LoadLayerDropdowns();
            RestoreLastSettings();
        }

        private void InitializeComponent()
        {
            FormBuilder.ApplyStandardStyle(
                this,
                "Cắt / Clip 3D Solid & Body Theo Polyline Mặt Bằng",
                new Size(640, 650));

            _toolTip = FormBuilder.CreateToolTip(this);

            // 1. Nhóm đối tượng 3D Solid / Body / Surface
            btnPickSolids = FormBuilder.ActionButton("Chọn 3D Solid / Body trên CAD", ButtonKind.Normal, 220);
            btnPickSolids.Margin = new Padding(0, 4, 8, 4);
            btnPickSolids.Click += BtnPickSolids_Click;
            FormBuilder.SetAccessible(btnPickSolids, "Chọn 3D Solid, Body hoặc Surface trên bản vẽ");
            _toolTip.SetToolTip(btnPickSolids, "Quét chọn trực tiếp các đối tượng 3D Solid, Body hoặc Surface trên bản vẽ");

            btnSelectAllSolids = FormBuilder.ActionButton("Chọn tất cả 3D Solid & Body", ButtonKind.Normal, 210);
            btnSelectAllSolids.Margin = new Padding(0, 4, 0, 4);
            btnSelectAllSolids.Click += BtnSelectAllSolids_Click;
            FormBuilder.SetAccessible(btnSelectAllSolids, "Chọn tất cả 3D Solid, Body và Surface đang hiển thị");
            _toolTip.SetToolTip(btnSelectAllSolids, "Tự động chọn toàn bộ 3D Solid, Body, Surface trên các Layer đang bật và mở khóa");

            var solidBtnPanel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = new Padding(0)
            };
            solidBtnPanel.Controls.Add(btnPickSolids);
            solidBtnPanel.Controls.Add(btnSelectAllSolids);

            lblSolidStatus = FormBuilder.Label("Chưa chọn đối tượng nào.");
            lblSolidStatus.Font = StandardFonts.Small;
            lblSolidStatus.ForeColor = Color.DarkSlateGray;
            FormBuilder.SetAccessible(lblSolidStatus, "Trạng thái đối tượng 3D Solid đã chọn");

            var grpSolids = new FieldGroup(" 1. Đối tượng 3D Solid / Body / Surface cần cắt ", _toolTip)
                .AddFullRow(solidBtnPanel)
                .AddFullRow(lblSolidStatus);

            // 2. Nhóm ranh giới cắt
            btnPickBoundary = FormBuilder.ActionButton("Chọn các Polyline khép kín trên CAD", ButtonKind.Normal, 260);
            btnPickBoundary.Margin = new Padding(0, 4, 0, 4);
            btnPickBoundary.Click += BtnPickBoundary_Click;
            FormBuilder.SetAccessible(btnPickBoundary, "Chọn Polyline hoặc Region khép kín làm ranh giới cắt");
            _toolTip.SetToolTip(btnPickBoundary, "Chọn một hoặc nhiều Polyline, Circle, Ellipse hoặc Region khép kín làm ranh giới cắt theo mặt bằng");

            lblBoundaryStatus = FormBuilder.Label("Chưa chọn đường ranh giới.");
            lblBoundaryStatus.Font = StandardFonts.Small;
            lblBoundaryStatus.ForeColor = Color.DarkSlateGray;
            FormBuilder.SetAccessible(lblBoundaryStatus, "Trạng thái ranh giới cắt đã chọn");

            var grpBoundary = new FieldGroup(" 2. Ranh giới cắt (Một hoặc nhiều Polyline / Region khép kín) ", _toolTip)
                .AddFullRow(btnPickBoundary)
                .AddFullRow(lblBoundaryStatus);

            // 3. Nhóm chế độ cắt
            radInside = FormBuilder.Radio("Giữ phần BÊN TRONG ranh giới (Intersect - Khuôn cắt)");
            radInside.CheckedChanged += (s, e) => UpdateLayerUiState();
            FormBuilder.SetAccessible(radInside, "Chế độ giữ phần bên trong ranh giới");

            radOutside = FormBuilder.Radio("Giữ phần BÊN NGOÀI ranh giới (Subtract - Khoét bỏ phần bên trong)", isChecked: true);
            radOutside.CheckedChanged += (s, e) => UpdateLayerUiState();
            FormBuilder.SetAccessible(radOutside, "Chế độ giữ phần bên ngoài ranh giới");

            radSplit = FormBuilder.Radio("TÁCH THÀNH CẢ 2 PHẦN (Split - Tạo cả khối Trong và Ngoài)");
            radSplit.CheckedChanged += (s, e) => UpdateLayerUiState();
            FormBuilder.SetAccessible(radSplit, "Chế độ tách thành cả hai phần");

            var grpMode = new FieldGroup(" 3. Chế độ cắt (Clipping Mode) ", _toolTip)
                .AddFullRow(radInside, "Chỉ giữ lại phần khối nằm bên trong ranh giới")
                .AddFullRow(radOutside, "Cắt bỏ phần nằm trong ranh giới, chỉ giữ phần nằm bên ngoài")
                .AddFullRow(radSplit, "Chia đôi đối tượng giao cắt thành khối bên trong và khối bên ngoài");

            // 4. Nhóm tùy chọn & Layer
            chkDeleteOriginal = FormBuilder.CheckBox("Xóa đối tượng gốc sau khi cắt hoàn tất", isChecked: true);
            FormBuilder.SetAccessible(chkDeleteOriginal, "Xóa đối tượng gốc sau khi cắt");
            nudBuffer = FormBuilder.Number(0.1m, 1000m, 1.0m, decimalPlaces: 2, increment: 0.5m);
            FormBuilder.SetAccessible(nudBuffer, "Độ đệm chiều cao Z");

            chkAssignLayer = FormBuilder.CheckBox("Tự động phân bổ đối tượng kết quả vào Layer:");
            chkAssignLayer.CheckedChanged += (s, e) => UpdateLayerUiState();
            FormBuilder.SetAccessible(chkAssignLayer, "Tự động phân bổ đối tượng kết quả vào Layer");

            cboLayerInside = CreateEditableLayerComboBox();
            FormBuilder.SetAccessible(cboLayerInside, "Layer cho phần bên trong");
            cboLayerOutside = CreateEditableLayerComboBox();
            FormBuilder.SetAccessible(cboLayerOutside, "Layer cho phần bên ngoài");

            var grpOptions = new FieldGroup(" 4. Tùy chọn nâng cao && Layer ", _toolTip)
                .AddFullRow(chkDeleteOriginal, "Xóa đối tượng gốc nếu đối tượng thực sự bị cắt hoặc nằm trọn trong vùng xóa")
                .AddRow("Độ đệm chiều cao Z (m):", nudBuffer, tooltip: "Khoảng mở rộng thêm theo phương Z trên/dưới khối dao cắt")
                .AddFullRow(chkAssignLayer, "Gán đối tượng kết quả vào Layer chỉ định (tự tạo Layer nếu chưa có)")
                .AddRow("Layer Bên Trong:", cboLayerInside, tooltip: "Chọn Layer có sẵn hoặc nhập tên Layer mới cho phần bên trong")
                .AddRow("Layer Bên Ngoài:", cboLayerOutside, tooltip: "Chọn Layer có sẵn hoặc nhập tên Layer mới cho phần bên ngoài");

            // Thanh nút đáy
            btnExecute = FormBuilder.ActionButton("THỰC HIỆN CẮT", ButtonKind.Primary, 165);
            btnExecute.Click += BtnExecute_Click;
            FormBuilder.SetAccessible(btnExecute, "Thực hiện cắt 3D Solid");

            btnCancel = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 105);
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Click += (s, e) => { this.Close(); };
            FormBuilder.SetAccessible(btnCancel, "Đóng hộp thoại");

            var buttonBar = FormBuilder.ButtonBar(btnExecute, btnCancel);
            FormBuilder.BuildBody(this, buttonBar, grpSolids.Box, grpBoundary.Box, grpMode.Box, grpOptions.Box);
            FitHeightToContent();

            this.CancelButton = btnCancel;
            this.AcceptButton = btnExecute;
            this.FormClosing += Clip3dSolidForm_FormClosing;

            UpdateLayerUiState();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FitHeightToContent();
        }

        private void FitHeightToContent()
        {
            Panel body = null;
            foreach (Control c in this.Controls)
            {
                if (c is Panel p && p.AutoScroll)
                {
                    body = p;
                    break;
                }
            }
            if (body == null) return;

            int contentHeight = body.Padding.Vertical;
            foreach (Control c in body.Controls)
            {
                contentHeight += c.Height + c.Margin.Vertical;
            }

            int diff = contentHeight - body.ClientSize.Height;
            if (diff > 0)
            {
                int maxAllowedHeight = Screen.FromControl(this).WorkingArea.Height - 40;
                int targetHeight = Math.Min(this.Height + diff + 12, maxAllowedHeight);
                if (targetHeight > this.Height)
                {
                    this.Height = targetHeight;
                    this.MinimumSize = new Size(
                        this.MinimumSize.Width,
                        Math.Min(targetHeight, maxAllowedHeight));
                }
            }
        }

        private static WinFormsComboBox CreateEditableLayerComboBox()
        {
            return new WinFormsComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                MaxDropDownItems = 20,
                IntegralHeight = false,
                Width = 240,
                Anchor = AnchorStyles.Left | AnchorStyles.Right
            };
        }

        private void LoadLayerDropdowns()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            List<string> layers = DrawingComboBoxes.GetLayerNames(doc.Database);
            PopulateLayerCombo(cboLayerInside, layers, _lastLayerInside);
            PopulateLayerCombo(cboLayerOutside, layers, _lastLayerOutside);
        }

        private static void PopulateLayerCombo(WinFormsComboBox cbo, List<string> layers, string preferred)
        {
            cbo.BeginUpdate();
            try
            {
                cbo.Items.Clear();
                foreach (string name in layers)
                {
                    cbo.Items.Add(name);
                }
            }
            finally
            {
                cbo.EndUpdate();
            }

            if (!DrawingComboBoxes.SelectByName(cbo, preferred) || !string.Equals(cbo.Text, preferred, StringComparison.OrdinalIgnoreCase))
            {
                cbo.SelectedIndex = -1;
                cbo.Text = preferred;
            }
        }

        private void UpdateLayerUiState()
        {
            bool enable = chkAssignLayer.Checked;
            cboLayerInside.Enabled = enable && (radInside.Checked || radSplit.Checked);
            cboLayerOutside.Enabled = enable && (radOutside.Checked || radSplit.Checked);
        }

        #region Event Handlers - Selection
        private void BtnPickSolids_Click(object sender, EventArgs e)
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;

            using (EditorUserInteraction ui = ed.StartUserInteraction(this))
            {
                TypedValue[] tv = new TypedValue[]
                {
                    new TypedValue((int)DxfCode.Operator, "<or"),
                    new TypedValue((int)DxfCode.Start, "3DSOLID"),
                    new TypedValue((int)DxfCode.Start, "BODY"),
                    new TypedValue((int)DxfCode.Start, "*SURFACE"),
                    new TypedValue((int)DxfCode.Operator, "or>")
                };
                SelectionFilter filter = new SelectionFilter(tv);

                PromptSelectionOptions pso = new PromptSelectionOptions
                {
                    MessageForAdding = "\nChọn các đối tượng 3D Solid / Body / Surface cần cắt: "
                };

                PromptSelectionResult psr = ed.GetSelection(pso, filter);
                if (psr.Status == PromptStatus.OK && psr.Value != null && psr.Value.Count > 0)
                {
                    SelectedSolidIds.Clear();
                    var seen = new HashSet<ObjectId>();
                    foreach (SelectedObject so in psr.Value)
                    {
                        if (so != null && PersistentState.IsAlive(so.ObjectId) && seen.Add(so.ObjectId))
                        {
                            SelectedSolidIds.Add(so.ObjectId);
                        }
                    }
                    UpdateSolidStatusLabel();
                }
            }
        }

        private void BtnSelectAllSolids_Click(object sender, EventArgs e)
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Database db = doc.Database;

            using (FormBuilder.WaitCursor(this))
            {
                SelectedSolidIds.Clear();
                int skippedHiddenOrLocked = 0;

                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    BlockTableRecord btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                    var layerSelectableCache = new Dictionary<ObjectId, bool>();

                    RXClass solidClass = RXClass.GetClass(typeof(Solid3d));
                    RXClass bodyClass = RXClass.GetClass(typeof(Body));
                    RXClass surfClass = RXClass.GetClass(typeof(Autodesk.AutoCAD.DatabaseServices.Surface));

                    foreach (ObjectId id in btr)
                    {
                        if (!PersistentState.IsAlive(id, db)) continue;
                        if (!id.ObjectClass.IsDerivedFrom(solidClass) &&
                            !id.ObjectClass.IsDerivedFrom(bodyClass) &&
                            !id.ObjectClass.IsDerivedFrom(surfClass))
                        {
                            continue;
                        }

                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null || ent.IsErased) continue;

                        if (!layerSelectableCache.TryGetValue(ent.LayerId, out bool isLayerSelectable))
                        {
                            LayerTableRecord ltr = tr.GetObject(ent.LayerId, OpenMode.ForRead) as LayerTableRecord;
                            isLayerSelectable = ltr != null && !ltr.IsOff && !ltr.IsFrozen && !ltr.IsLocked;
                            layerSelectableCache[ent.LayerId] = isLayerSelectable;
                        }

                        if (!isLayerSelectable || !ent.Visible)
                        {
                            skippedHiddenOrLocked++;
                            continue;
                        }

                        SelectedSolidIds.Add(id);
                    }
                    tr.Commit();
                }

                UpdateSolidStatusLabel(skippedHiddenOrLocked);
            }
        }

        private void BtnPickBoundary_Click(object sender, EventArgs e)
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Database db = doc.Database;
            Editor ed = doc.Editor;

            using (EditorUserInteraction ui = ed.StartUserInteraction(this))
            {
                PromptSelectionOptions pso = new PromptSelectionOptions
                {
                    MessageForAdding = "\nQuét chọn một hoặc nhiều Polyline / Circle / Ellipse / Region khép kín làm ranh giới: "
                };

                TypedValue[] tvs = new TypedValue[]
                {
                    new TypedValue((int)DxfCode.Operator, "<or"),
                    new TypedValue((int)DxfCode.Start, "LWPOLYLINE"),
                    new TypedValue((int)DxfCode.Start, "POLYLINE"),
                    new TypedValue((int)DxfCode.Start, "CIRCLE"),
                    new TypedValue((int)DxfCode.Start, "ELLIPSE"),
                    new TypedValue((int)DxfCode.Start, "REGION"),
                    new TypedValue((int)DxfCode.Operator, "or>")
                };
                SelectionFilter filter = new SelectionFilter(tvs);

                PromptSelectionResult psr = ed.GetSelection(pso, filter);
                if (psr.Status == PromptStatus.OK && psr.Value != null && psr.Value.Count > 0)
                {
                    SelectedBoundaryIds.Clear();
                    var seen = new HashSet<ObjectId>();
                    int unclosedCount = 0;

                    using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                    {
                        foreach (SelectedObject so in psr.Value)
                        {
                            if (so == null || !PersistentState.IsAlive(so.ObjectId)) continue;

                            Entity ent = tr.GetObject(so.ObjectId, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;

                            if (IsClosedBoundaryEntity(ent))
                            {
                                if (seen.Add(so.ObjectId))
                                    SelectedBoundaryIds.Add(so.ObjectId);
                            }
                            else
                            {
                                unclosedCount++;
                            }
                        }
                        tr.Commit();
                    }

                    if (SelectedBoundaryIds.Count > 0)
                    {
                        lblBoundaryStatus.Text = $"Đã chọn: {SelectedBoundaryIds.Count} đường ranh giới khép kín." +
                            (unclosedCount > 0 ? $" (Bỏ qua {unclosedCount} đối tượng hở)" : "");
                        lblBoundaryStatus.ForeColor = Color.DarkGreen;
                    }
                    else
                    {
                        lblBoundaryStatus.Text = "Không có đường khép kín nào hợp lệ được chọn.";
                        lblBoundaryStatus.ForeColor = Color.Red;
                    }
                }
            }
        }

        private static bool IsClosedBoundaryEntity(Entity ent)
        {
            if (ent is Polyline pl)
                return pl.Closed || (pl.NumberOfVertices >= 3 && pl.StartPoint.DistanceTo(pl.EndPoint) < 1e-4);

            if (ent is Polyline2d p2d)
                return p2d.Closed || p2d.StartPoint.DistanceTo(p2d.EndPoint) < 1e-4;

            if (ent is Polyline3d p3d)
                return p3d.Closed || p3d.StartPoint.DistanceTo(p3d.EndPoint) < 1e-4;

            if (ent is Circle || ent is Autodesk.AutoCAD.DatabaseServices.Region)
                return true;

            if (ent is Ellipse el)
                return el.Closed;

            return false;
        }

        private void UpdateSolidStatusLabel(int skippedHiddenOrLocked = 0)
        {
            if (SelectedSolidIds.Count > 0)
            {
                int solidCount = 0;
                int bodyCount = 0;
                int surfCount = 0;

                RXClass solidClass = RXClass.GetClass(typeof(Solid3d));
                RXClass bodyClass = RXClass.GetClass(typeof(Body));
                RXClass surfClass = RXClass.GetClass(typeof(Autodesk.AutoCAD.DatabaseServices.Surface));

                foreach (ObjectId id in SelectedSolidIds)
                {
                    if (!PersistentState.IsAlive(id)) continue;
                    if (id.ObjectClass.IsDerivedFrom(solidClass)) solidCount++;
                    else if (id.ObjectClass.IsDerivedFrom(bodyClass)) bodyCount++;
                    else if (id.ObjectClass.IsDerivedFrom(surfClass)) surfCount++;
                }

                List<string> parts = new List<string>();
                if (solidCount > 0) parts.Add($"{solidCount} Solid");
                if (bodyCount > 0) parts.Add($"{bodyCount} Body");
                if (surfCount > 0) parts.Add($"{surfCount} Surface");

                string detail = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : "";
                string skippedText = skippedHiddenOrLocked > 0
                    ? $" — bỏ qua {skippedHiddenOrLocked} đối tượng ẩn/khóa"
                    : "";
                lblSolidStatus.Text = $"Đã chọn: {SelectedSolidIds.Count} đối tượng{detail}{skippedText}.";
                lblSolidStatus.ForeColor = Color.DarkGreen;
            }
            else
            {
                lblSolidStatus.Text = skippedHiddenOrLocked > 0
                    ? $"Chưa chọn được đối tượng nào (bỏ qua {skippedHiddenOrLocked} đối tượng ẩn/khóa)."
                    : "Chưa chọn đối tượng nào.";
                lblSolidStatus.ForeColor = Color.DarkSlateGray;
            }
        }
        #endregion

        #region Execution & Validation
        private void BtnExecute_Click(object sender, EventArgs e)
        {
            using (FormBuilder.WaitCursor(this))
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Database db = doc?.Database;

                SelectedSolidIds = PersistentState.FilterAlive(SelectedSolidIds, db);
                SelectedBoundaryIds = PersistentState.FilterAlive(SelectedBoundaryIds, db);

                if (SelectedSolidIds.Count == 0)
                {
                    UpdateSolidStatusLabel();
                    MessageBox.Show(this, "Vui lòng chọn ít nhất một đối tượng 3D Solid, Body hoặc Surface cần cắt!",
                        "Chưa chọn đối tượng", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (SelectedBoundaryIds.Count == 0)
                {
                    lblBoundaryStatus.Text = "Chưa chọn đường ranh giới.";
                    lblBoundaryStatus.ForeColor = Color.DarkSlateGray;
                    MessageBox.Show(this, "Vui lòng chọn ít nhất một Polyline / Region khép kín làm ranh giới cắt!",
                        "Chưa chọn ranh giới", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (radInside.Checked) ClipMode = ClipSolidMode.KeepInside;
                else if (radOutside.Checked) ClipMode = ClipSolidMode.KeepOutside;
                else ClipMode = ClipSolidMode.SplitBoth;

                DeleteOriginal = chkDeleteOriginal.Checked;
                AssignLayer = chkAssignLayer.Checked;
                LayerInside = string.IsNullOrWhiteSpace(cboLayerInside.Text) ? "SOLID_INSIDE" : cboLayerInside.Text.Trim();
                LayerOutside = string.IsNullOrWhiteSpace(cboLayerOutside.Text) ? "SOLID_OUTSIDE" : cboLayerOutside.Text.Trim();
                BufferHeight = (double)nudBuffer.Value;

                SaveCurrentSettings();
                IsConfirmed = true;
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
        }
        #endregion

        #region Settings Persistence
        private void RestoreLastSettings()
        {
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);

                radInside.Checked = (_lastMode == ClipSolidMode.KeepInside);
                radOutside.Checked = (_lastMode == ClipSolidMode.KeepOutside);
                radSplit.Checked = (_lastMode == ClipSolidMode.SplitBoth);

                chkDeleteOriginal.Checked = _lastDeleteOriginal;
                chkAssignLayer.Checked = _lastAssignLayer;
                SetLayerComboText(cboLayerInside, _lastLayerInside);
                SetLayerComboText(cboLayerOutside, _lastLayerOutside);
                PersistentState.SetValueSafe(nudBuffer, _lastBuffer);

                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc != null)
                {
                    Database db = doc.Database;
                    SelectedSolidIds = PersistentState.FilterAlive(_lastSolidIds, db);
                    UpdateSolidStatusLabel();

                    SelectedBoundaryIds = PersistentState.FilterAlive(_lastBoundaryIds, db);
                    if (SelectedBoundaryIds.Count == 0 && PersistentState.IsAlive(_lastBoundaryId, db))
                    {
                        SelectedBoundaryIds.Add(_lastBoundaryId);
                    }

                    if (SelectedBoundaryIds.Count > 0)
                    {
                        lblBoundaryStatus.Text = $"Đã nạp lại {SelectedBoundaryIds.Count} đường ranh giới trước.";
                        lblBoundaryStatus.ForeColor = Color.DarkGreen;
                    }
                }
                UpdateLayerUiState();
            }
            catch { }
        }

        private static void SetLayerComboText(WinFormsComboBox cbo, string layerName)
        {
            if (string.IsNullOrWhiteSpace(layerName)) return;
            if (!DrawingComboBoxes.SelectByName(cbo, layerName) || !string.Equals(cbo.Text, layerName, StringComparison.OrdinalIgnoreCase))
            {
                cbo.SelectedIndex = -1;
                cbo.Text = layerName;
            }
        }

        private void SaveCurrentSettings()
        {
            try
            {
                _lastSolidIds = new List<ObjectId>(SelectedSolidIds);
                _lastBoundaryIds = new List<ObjectId>(SelectedBoundaryIds);
                _lastBoundaryId = BoundaryId;
                if (radInside.Checked) _lastMode = ClipSolidMode.KeepInside;
                else if (radOutside.Checked) _lastMode = ClipSolidMode.KeepOutside;
                else _lastMode = ClipSolidMode.SplitBoth;

                _lastDeleteOriginal = chkDeleteOriginal.Checked;
                _lastAssignLayer = chkAssignLayer.Checked;
                _lastLayerInside = string.IsNullOrWhiteSpace(cboLayerInside.Text) ? "SOLID_INSIDE" : cboLayerInside.Text.Trim();
                _lastLayerOutside = string.IsNullOrWhiteSpace(cboLayerOutside.Text) ? "SOLID_OUTSIDE" : cboLayerOutside.Text.Trim();
                _lastBuffer = nudBuffer.Value;
                _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
            }
            catch { }
        }

        private void Clip3dSolidForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            SaveCurrentSettings();
        }
        #endregion
    }
}
