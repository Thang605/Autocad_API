using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Civil_Tool
{
    /// <summary>
    /// Form nhập dữ liệu cho lệnh tạo Corridor Rẽ Phải.
    /// Ghi nhớ ObjectId, cấu hình và kích thước form giữa các lần chạy.
    /// </summary>
    public partial class CorridorRePhai_InputForm : Form
    {
        // Properties to return data
        public ObjectId SelectedCorridorId { get; private set; } = ObjectId.Null;
        public ObjectId TargetAlignment1Id { get; private set; } = ObjectId.Null;
        public ObjectId TargetAlignment2Id { get; private set; } = ObjectId.Null;
        public ObjectId SelectedAssemblyId { get; private set; } = ObjectId.Null;
        public string SelectedAssemblyName { get; private set; } = "";
        public int NumberOfTurnAlignments { get; private set; } = 1;
        public bool FormAccepted { get; private set; } = false;

        // UI Controls
        private ToolTip _toolTip = null!;
        private WinFormsLabel lblTitle = null!;
        private WinFormsComboBox cmbCorridor = null!;
        private WinFormsComboBox cmbTargetAlignment1 = null!;
        private WinFormsComboBox cmbTargetAlignment2 = null!;
        private WinFormsComboBox cmbAssembly = null!;
        private NumericUpDown numNumberOfAlignments = null!;

        private WinFormsButton btnPickCorridor = null!;
        private WinFormsButton btnPickAlignment1 = null!;
        private WinFormsButton btnPickAlignment2 = null!;
        private WinFormsButton btnPickAssembly = null!;

        private WinFormsButton btnOK = null!;
        private WinFormsButton btnCancel = null!;

        // Data storage
        private readonly Dictionary<string, ObjectId> _corridorDict = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ObjectId> _alignmentDict = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ObjectId> _assemblyDict = new(StringComparer.OrdinalIgnoreCase);

        public CorridorRePhai_InputForm()
        {
            InitializeComponent();
            LoadData();
            RestoreLastSettings();
        }

        private void BtnPickCorridor_Click(object? sender, EventArgs e)
        {
            if (A.Doc == null || A.Db == null || A.Ed == null) return;
            try
            {
                ObjectId pickedId;
                using (A.Ed.StartUserInteraction(this))
                {
                    pickedId = UserInput.GCorridorId("\nChọn corridor trên model: ");
                }

                if (!PersistentState.IsAlive(pickedId, A.Db)) return;

                using (Transaction tr = A.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(pickedId, OpenMode.ForRead) is Corridor corridor)
                    {
                        string name = string.IsNullOrWhiteSpace(corridor.Name) ? "Unnamed" : corridor.Name;
                        _corridorDict[name] = pickedId;
                        if (!cmbCorridor.Items.Contains(name))
                        {
                            cmbCorridor.Items.Add(name);
                        }
                        cmbCorridor.SelectedItem = name;
                        A.Ed.WriteMessage($"\nĐã chọn corridor: {name}");
                    }
                    tr.Commit();
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi chọn corridor: {ex.Message}");
            }
        }

        private void BtnPickAlignment1_Click(object? sender, EventArgs e)
        {
            PickAlignmentIntoCombo(cmbTargetAlignment1, "Target Alignment 1");
        }

        private void BtnPickAlignment2_Click(object? sender, EventArgs e)
        {
            PickAlignmentIntoCombo(cmbTargetAlignment2, "Target Alignment 2");
        }

        private void PickAlignmentIntoCombo(WinFormsComboBox targetCombo, string label)
        {
            if (A.Doc == null || A.Db == null || A.Ed == null) return;
            try
            {
                ObjectId pickedId;
                using (A.Ed.StartUserInteraction(this))
                {
                    pickedId = UserInput.GAlignmentId($"\nChọn {label} trên model: ");
                }

                if (!PersistentState.IsAlive(pickedId, A.Db)) return;

                using (Transaction tr = A.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(pickedId, OpenMode.ForRead) is Alignment alignment)
                    {
                        string name = string.IsNullOrWhiteSpace(alignment.Name) ? "Unnamed" : alignment.Name;
                        _alignmentDict[name] = pickedId;
                        if (!cmbTargetAlignment1.Items.Contains(name)) cmbTargetAlignment1.Items.Add(name);
                        if (!cmbTargetAlignment2.Items.Contains(name)) cmbTargetAlignment2.Items.Add(name);
                        targetCombo.SelectedItem = name;
                        A.Ed.WriteMessage($"\nĐã chọn {label}: {name}");
                    }
                    tr.Commit();
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi chọn {label}: {ex.Message}");
            }
        }

        private void BtnPickAssembly_Click(object? sender, EventArgs e)
        {
            if (A.Doc == null || A.Db == null || A.Ed == null) return;
            try
            {
                ObjectId pickedId;
                using (A.Ed.StartUserInteraction(this))
                {
                    pickedId = UserInput.GSelectionAnObject("\nChọn assembly trên model: ");
                }

                if (!PersistentState.IsAlive(pickedId, A.Db)) return;

                using (Transaction tr = A.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(pickedId, OpenMode.ForRead) is Assembly assembly)
                    {
                        string name = string.IsNullOrWhiteSpace(assembly.Name) ? "Unnamed" : assembly.Name;
                        _assemblyDict[name] = pickedId;
                        if (!cmbAssembly.Items.Contains(name))
                        {
                            cmbAssembly.Items.Add(name);
                        }
                        cmbAssembly.SelectedItem = name;
                        A.Ed.WriteMessage($"\nĐã chọn assembly: {name}");
                    }
                    tr.Commit();
                }
            }
            catch (System.Exception ex)
            {
                A.Ed?.WriteMessage($"\nLỗi chọn assembly: {ex.Message}");
            }
        }

        private void BtnOK_Click(object? sender, EventArgs e)
        {
            using (FormBuilder.WaitCursor(this))
            {
                try
                {
                    if (cmbCorridor.SelectedIndex == -1)
                    {
                        MessageBox.Show(this, "Vui lòng chọn Corridor chính.",
                            "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        cmbCorridor.Focus();
                        return;
                    }

                    if (cmbTargetAlignment1.SelectedIndex == -1)
                    {
                        MessageBox.Show(this, "Vui lòng chọn Target Alignment 1.",
                            "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        cmbTargetAlignment1.Focus();
                        return;
                    }

                    if (cmbTargetAlignment2.SelectedIndex == -1)
                    {
                        MessageBox.Show(this, "Vui lòng chọn Target Alignment 2.",
                            "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        cmbTargetAlignment2.Focus();
                        return;
                    }

                    if (string.Equals(cmbTargetAlignment1.SelectedItem?.ToString(),
                        cmbTargetAlignment2.SelectedItem?.ToString(), StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, "Target Alignment 1 và 2 không được trùng nhau.",
                            "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        cmbTargetAlignment2.Focus();
                        return;
                    }

                    if (cmbAssembly.SelectedIndex == -1)
                    {
                        MessageBox.Show(this, "Vui lòng chọn Assembly.",
                            "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        cmbAssembly.Focus();
                        return;
                    }

                    string corridorName = cmbCorridor.SelectedItem?.ToString() ?? "";
                    string alignment1Name = cmbTargetAlignment1.SelectedItem?.ToString() ?? "";
                    string alignment2Name = cmbTargetAlignment2.SelectedItem?.ToString() ?? "";
                    string assemblyName = cmbAssembly.SelectedItem?.ToString() ?? "";

                    SelectedCorridorId = _corridorDict.TryGetValue(corridorName, out ObjectId corId) ? corId : ObjectId.Null;
                    TargetAlignment1Id = _alignmentDict.TryGetValue(alignment1Name, out ObjectId al1Id) ? al1Id : ObjectId.Null;
                    TargetAlignment2Id = _alignmentDict.TryGetValue(alignment2Name, out ObjectId al2Id) ? al2Id : ObjectId.Null;
                    SelectedAssemblyId = _assemblyDict.TryGetValue(assemblyName, out ObjectId asmId) ? asmId : ObjectId.Null;
                    SelectedAssemblyName = assemblyName;
                    NumberOfTurnAlignments = (int)numNumberOfAlignments.Value;

                    Database? db = A.Db;
                    if (!PersistentState.IsAlive(SelectedCorridorId, db) ||
                        !PersistentState.IsAlive(TargetAlignment1Id, db) ||
                        !PersistentState.IsAlive(TargetAlignment2Id, db) ||
                        !PersistentState.IsAlive(SelectedAssemblyId, db))
                    {
                        MessageBox.Show(this, "Không thể lấy ObjectId hợp lệ của các đối tượng đã chọn.",
                            "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    SaveCurrentSettings();

                    FormAccepted = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (System.Exception ex)
                {
                    MessageBox.Show(this, $"Lỗi: {ex.Message}",
                        "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnCancel_Click(object? sender, EventArgs e)
        {
            FormAccepted = false;
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
