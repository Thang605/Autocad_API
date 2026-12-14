using System;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsLabel = System.Windows.Forms.Label;

namespace Civil3DCsharp
{
    /// <summary>
    /// Form chọn Polyline biên trái/phải và khoảng vượt cho lệnh Offset Sample Line theo Polyline.
    /// </summary>
    public class SampleLineOffsetPolylineForm : Form
    {
        #region Persistent State
        private static ObjectId _lastLeftPolylineId = ObjectId.Null;
        private static ObjectId _lastRightPolylineId = ObjectId.Null;
        private static decimal _lastLeftExcess = 0.0m;
        private static decimal _lastRightExcess = 0.0m;
        private static Size _lastFormSize = Size.Empty;
        #endregion

        #region Public Properties
        public ObjectId LeftPolylineId { get; private set; } = ObjectId.Null;
        public ObjectId RightPolylineId { get; private set; } = ObjectId.Null;
        public double LeftExcess { get; private set; } = 0.0;
        public double RightExcess { get; private set; } = 0.0;
        #endregion

        #region UI Controls
        private ToolTip _toolTip = null!;
        private WinFormsLabel lblLeftPl = null!;
        private WinFormsLabel lblRightPl = null!;
        private NumericUpDown nudLeftExcess = null!;
        private NumericUpDown nudRightExcess = null!;
        private WinFormsButton btnPickLeft = null!;
        private WinFormsButton btnPickRight = null!;
        private WinFormsButton btnOK = null!;
        private WinFormsButton btnCancel = null!;
        #endregion

        public SampleLineOffsetPolylineForm()
        {
            InitializeComponent();
            RestoreLastSettings();
        }

        private void InitializeComponent()
        {
            FormBuilder.ApplyStandardStyle(this, "Offset Sample Line theo Polyline", new Size(540, 360));
            _toolTip = FormBuilder.CreateToolTip(this);

            // Bên trái
            lblLeftPl = FormBuilder.Label("Chưa chọn Polyline");
            lblLeftPl.ForeColor = Color.DarkSlateGray;
            FormBuilder.SetAccessible(lblLeftPl, "Trạng thái Polyline bên trái");

            btnPickLeft = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 140);
            btnPickLeft.Click += (s, e) => PickPolyline(true);
            FormBuilder.SetAccessible(btnPickLeft, "Chọn Polyline biên bên trái trên bản vẽ");

            nudLeftExcess = FormBuilder.Number(-10000m, 10000m, 0m, decimalPlaces: 3, increment: 0.5m);
            FormBuilder.SetAccessible(nudLeftExcess, "Khoảng vượt bên trái");

            var grpLeft = new FieldGroup("1. Biên bên TRÁI", _toolTip)
                .AddRow("Polyline biên trái:", lblLeftPl, btnPickLeft, "Chọn Polyline giới hạn mở rộng Sample Line bên trái")
                .AddRow("Khoảng vượt (m):", nudLeftExcess, tooltip: "Khoảng mở rộng thêm sau điểm giao bên trái (m)");

            // Bên phải
            lblRightPl = FormBuilder.Label("Chưa chọn Polyline");
            lblRightPl.ForeColor = Color.DarkSlateGray;
            FormBuilder.SetAccessible(lblRightPl, "Trạng thái Polyline bên phải");

            btnPickRight = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 140);
            btnPickRight.Click += (s, e) => PickPolyline(false);
            FormBuilder.SetAccessible(btnPickRight, "Chọn Polyline biên bên phải trên bản vẽ");

            nudRightExcess = FormBuilder.Number(-10000m, 10000m, 0m, decimalPlaces: 3, increment: 0.5m);
            FormBuilder.SetAccessible(nudRightExcess, "Khoảng vượt bên phải");

            var grpRight = new FieldGroup("2. Biên bên PHẢI", _toolTip)
                .AddRow("Polyline biên phải:", lblRightPl, btnPickRight, "Chọn Polyline giới hạn mở rộng Sample Line bên phải")
                .AddRow("Khoảng vượt (m):", nudRightExcess, tooltip: "Khoảng mở rộng thêm sau điểm giao bên phải (m)");

            // Thanh nút đáy
            btnOK = FormBuilder.ActionButton("Thực hiện", ButtonKind.Primary, 130);
            btnOK.Click += BtnOK_Click;
            FormBuilder.SetAccessible(btnOK, "Xác nhận và thực hiện Offset Sample Line");

            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            btnCancel.DialogResult = DialogResult.Cancel;
            FormBuilder.SetAccessible(btnCancel, "Hủy thao tác");

            var buttonBar = FormBuilder.ButtonBar(btnOK, btnCancel);
            FormBuilder.BuildBody(this, buttonBar, grpLeft.Box, grpRight.Box);

            AcceptButton = btnOK;
            CancelButton = btnCancel;
            FormClosing += (s, e) => SaveCurrentSettings();
        }

        private void PickPolyline(bool isLeft)
        {
            Document? doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            Editor ed = doc.Editor;
            try
            {
                using (EditorUserInteraction ui = ed.StartUserInteraction(this))
                {
                    var peo = new PromptEntityOptions($"\nChọn Polyline biên {(isLeft ? "TRÁI" : "PHẢI")}: ");
                    peo.SetRejectMessage("\nPhải là Polyline.");
                    peo.AddAllowedClass(typeof(Polyline), true);
                    PromptEntityResult per = ed.GetEntity(peo);
                    if (per.Status == PromptStatus.OK && PersistentState.IsAlive(per.ObjectId, doc.Database))
                    {
                        if (isLeft)
                        {
                            LeftPolylineId = per.ObjectId;
                        }
                        else
                        {
                            RightPolylineId = per.ObjectId;
                        }
                        UpdatePolylineStatusLabels();
                    }
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                ed.WriteMessage($"\nLỗi chọn Polyline: {ex.Message}");
            }
        }

        private void BtnOK_Click(object? sender, EventArgs e)
        {
            using (FormBuilder.WaitCursor(this))
            {
                Document? doc = Application.DocumentManager.MdiActiveDocument;
                Database? db = doc?.Database;

                if (LeftPolylineId != ObjectId.Null && !PersistentState.IsAlive(LeftPolylineId, db))
                {
                    LeftPolylineId = ObjectId.Null;
                }
                if (RightPolylineId != ObjectId.Null && !PersistentState.IsAlive(RightPolylineId, db))
                {
                    RightPolylineId = ObjectId.Null;
                }
                UpdatePolylineStatusLabels();

                if (LeftPolylineId == ObjectId.Null && RightPolylineId == ObjectId.Null)
                {
                    MessageBox.Show(this, "Vui lòng chọn ít nhất một Polyline biên.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                LeftExcess = (double)nudLeftExcess.Value;
                RightExcess = (double)nudRightExcess.Value;

                SaveCurrentSettings();
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void UpdatePolylineStatusLabels()
        {
            if (LeftPolylineId != ObjectId.Null)
            {
                lblLeftPl.Text = $"Đã chọn (Handle: {LeftPolylineId.Handle})";
                lblLeftPl.ForeColor = Color.DarkGreen;
            }
            else
            {
                lblLeftPl.Text = "Chưa chọn Polyline";
                lblLeftPl.ForeColor = Color.DarkSlateGray;
            }

            if (RightPolylineId != ObjectId.Null)
            {
                lblRightPl.Text = $"Đã chọn (Handle: {RightPolylineId.Handle})";
                lblRightPl.ForeColor = Color.DarkGreen;
            }
            else
            {
                lblRightPl.Text = "Chưa chọn Polyline";
                lblRightPl.ForeColor = Color.DarkSlateGray;
            }
        }

        private void RestoreLastSettings()
        {
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);
                PersistentState.SetValueSafe(nudLeftExcess, _lastLeftExcess);
                PersistentState.SetValueSafe(nudRightExcess, _lastRightExcess);

                Document? doc = Application.DocumentManager.MdiActiveDocument;
                if (doc != null)
                {
                    Database db = doc.Database;
                    using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                    {
                        if (PersistentState.IsAlive(_lastLeftPolylineId, db) &&
                            tr.GetObject(_lastLeftPolylineId, OpenMode.ForRead) is Polyline)
                        {
                            LeftPolylineId = _lastLeftPolylineId;
                        }
                        if (PersistentState.IsAlive(_lastRightPolylineId, db) &&
                            tr.GetObject(_lastRightPolylineId, OpenMode.ForRead) is Polyline)
                        {
                            RightPolylineId = _lastRightPolylineId;
                        }
                        tr.Commit();
                    }
                }
                UpdatePolylineStatusLabels();
            }
            catch
            {
                // Giữ mặc định nếu ngữ cảnh bản vẽ chưa sẵn sàng
            }
        }

        private void SaveCurrentSettings()
        {
            try
            {
                _lastLeftPolylineId = LeftPolylineId;
                _lastRightPolylineId = RightPolylineId;
                _lastLeftExcess = nudLeftExcess.Value;
                _lastRightExcess = nudRightExcess.Value;
                _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
            }
            catch
            {
                // Không chặn việc đóng form
            }
        }
    }
}
