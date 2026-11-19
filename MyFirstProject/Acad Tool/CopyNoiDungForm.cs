using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Acad_Tool
{
    /// <summary>
    /// Form tuỳ chọn cho lệnh CN (Copy Nội dung Text)
    /// - Link: khi text nguồn thay đổi, text đích cũng tự động cập nhật (dùng Field)
    /// - Không link: chỉ copy nội dung một lần
    /// </summary>
    public class CopyNoiDungForm : Form
    {
        // Static fields nhớ giá trị lần trước
        private static bool _lastIsLinked;
        private static Size _lastFormSize;

        // Properties trả về
        public bool IsLinked { get; private set; }
        public bool FormAccepted { get; private set; }

        // Controls
        private readonly RadioButton rdoNoLink = FormBuilder.Radio("Copy nội dung tĩnh (không liên kết)");
        private readonly RadioButton rdoLink = FormBuilder.Radio("Liên kết nội dung bằng Field");
        private readonly Label _description = FormBuilder.Label("");

        /// <summary>Builds one mode dialog while retaining the existing subsequent canvas workflow.</summary>
        public CopyNoiDungForm()
        {
            InitializeComponent();
            RestoreLastSettings();
            FormClosing += (_, _) => SaveCurrentSettings();
        }

        /// <summary>Uses shared responsive controls without allocating private fonts.</summary>
        private void InitializeComponent()
        {
            FormBuilder.ApplyStandardStyle(this, "Copy / liên kết nội dung Text", new Size(500, 320));
            var ok = FormBuilder.ActionButton("Tiếp tục", ButtonKind.Primary);
            var cancel = FormBuilder.ActionButton("Hủy");
            ok.Click += BtnOK_Click;
            cancel.Click += BtnCancel_Click;
            AcceptButton = ok;
            CancelButton = cancel;
            _description.MaximumSize = new Size(440, 0);
            rdoLink.CheckedChanged += (_, _) => UpdateDescription();
            var mode = new FieldGroup("Chế độ truyền nội dung")
                .AddFullRow(rdoNoLink).AddFullRow(rdoLink).AddFullRow(_description);
            FormBuilder.BuildBody(this, FormBuilder.ButtonBar(ok, cancel), mode.Box);
        }

        /// <summary>Explains static plain text versus a live source field.</summary>
        private void UpdateDescription() => _description.Text = rdoLink.Checked
            ? "Text đích liên kết với nguồn bằng Field. Khi nguồn đổi, dùng REGEN để cập nhật. MText nguồn dùng thuộc tính Contents."
            : "Sao chép nội dung một lần. MText được đọc dưới dạng văn bản thuần; thay đổi nguồn sau đó không cập nhật đích.";

        /// <summary>Restores the last mode and normal window size.</summary>
        private void RestoreLastSettings()
        {
            rdoLink.Checked = _lastIsLinked;
            rdoNoLink.Checked = !_lastIsLinked;
            PersistentState.RestoreFormSize(this, _lastFormSize);
            UpdateDescription();
        }

        /// <summary>Remembers preferences even when cancellation prevents execution.</summary>
        private void SaveCurrentSettings()
        {
            _lastIsLinked = rdoLink.Checked;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }

        /// <summary>Accepts only an explicit confirmation.</summary>
        private void BtnOK_Click(object? sender, EventArgs e)
        {
            IsLinked = rdoLink.Checked;
            FormAccepted = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>Cancels without accepting any drawing operation.</summary>
        private void BtnCancel_Click(object? sender, EventArgs e)
        {
            FormAccepted = false;
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}