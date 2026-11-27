using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.UI;
using CadBody = Autodesk.AutoCAD.DatabaseServices.Body;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    /// <summary>
    /// Form lệnh AT_Xuat_Solid_Body_Ra_Ifc - phần SỰ KIỆN và LOGIC UI.
    /// </summary>
    public partial class XuatSolidBodyRaIfcForm : Form
    {
        private readonly Database _db;
        private readonly Editor _ed;
        private readonly List<ObjectId> _sourceIds = new List<ObjectId>();
        private readonly string _drawingKey;

        private int _modelSolidCount;
        private int _modelBodyCount;
        private int _modelSurfaceCount;
        private int _modelOtherCount;

        public XuatSolidBodyRaIfcOptions Options { get; private set; } = new XuatSolidBodyRaIfcOptions();

        public XuatSolidBodyRaIfcForm(Database db, Editor ed)
        {
            _db = db;
            _ed = ed;
            _drawingKey = string.IsNullOrWhiteSpace(db.Filename) ? "(untitled)" : db.Filename;

            BuildLayout();
            ScanModelSpaceCounts();
            RestoreLastSettings();
            ApplyDrawingDefaultsIfNeeded();
            UpdateScopeState();
            FormClosing += (s, e) => SaveCurrentSettings();
        }

        private void ScanModelSpaceCounts()
        {
            _modelSolidCount = 0;
            _modelBodyCount = 0;
            _modelSurfaceCount = 0;
            _modelOtherCount = 0;

            try
            {
                RXClass solidRx = RXClass.GetClass(typeof(Solid3d));
                RXClass bodyRx = RXClass.GetClass(typeof(CadBody));
                RXClass surfRx = RXClass.GetClass(typeof(Autodesk.AutoCAD.DatabaseServices.Surface));
                RXClass subdRx = RXClass.GetClass(typeof(SubDMesh));
                RXClass pfmRx = RXClass.GetClass(typeof(PolyFaceMesh));
                RXClass faceRx = RXClass.GetClass(typeof(Autodesk.AutoCAD.DatabaseServices.Face));

                using Transaction tr = _db.TransactionManager.StartTransaction();
                var bt = (BlockTable)tr.GetObject(_db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    if (!id.IsValid || id.IsErased) continue;
                    RXClass cls = id.ObjectClass;
                    if (cls.IsDerivedFrom(solidRx)) _modelSolidCount++;
                    else if (cls.IsDerivedFrom(bodyRx)) _modelBodyCount++;
                    else if (cls.IsDerivedFrom(surfRx)) _modelSurfaceCount++;
                    else if (cls.IsDerivedFrom(subdRx) || cls.IsDerivedFrom(pfmRx) || cls.IsDerivedFrom(faceRx))
                        _modelOtherCount++;
                }
                tr.Commit();
            }
            catch { }
        }

        private void ApplyDrawingDefaultsIfNeeded()
        {
            if (string.IsNullOrWhiteSpace(txtProjectName.Text))
            {
                txtProjectName.Text = SuggestProjectName();
            }

            if (string.IsNullOrWhiteSpace(txtOutputPath.Text)
                || !string.Equals(_lastDrawingKey, _drawingKey, StringComparison.OrdinalIgnoreCase))
            {
                txtOutputPath.Text = SuggestDefaultIfcPath();
            }
        }

        private string SuggestProjectName()
        {
            if (!string.IsNullOrWhiteSpace(_db.Filename))
            {
                return Path.GetFileNameWithoutExtension(_db.Filename);
            }
            return "AutoCAD_BIM_Export";
        }

        private string SuggestDefaultIfcPath()
        {
            if (!string.IsNullOrWhiteSpace(_db.Filename))
            {
                string? dir = Path.GetDirectoryName(_db.Filename);
                string baseName = Path.GetFileNameWithoutExtension(_db.Filename);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    return Path.Combine(dir, baseName + ".ifc");
                }
            }
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(docs, "AutoCAD_Export.ifc");
        }

        private void BtnPickSource_Click(object? sender, EventArgs e)
        {
            using (_ed.StartUserInteraction(this))
            {
                var pso = new PromptSelectionOptions
                {
                    MessageForAdding = "\nChọn các đối tượng 3D Solid, Body, Surface hoặc Block chứa Solid/Body: "
                };
                PromptSelectionResult psr = _ed.GetSelection(pso);
                if (psr.Status != PromptStatus.OK || psr.Value == null) return;

                _sourceIds.Clear();
                _sourceIds.AddRange(psr.Value.GetObjectIds());
            }

            cboScope.SelectedIndex = (int)IfcSourceScope.SelectedEntities;
            UpdateScopeState();
        }

        private void BtnBrowseOutput_Click(object? sender, EventArgs e)
        {
            using var sfd = new SaveFileDialog
            {
                Title = "Chọn vị trí lưu file IFC",
                Filter = "IFC Files (*.ifc)|*.ifc|All Files (*.*)|*.*",
                DefaultExt = "ifc",
                AddExtension = true
            };

            string current = txtOutputPath.Text.Trim();
            if (!string.IsNullOrWhiteSpace(current))
            {
                string? dir = Path.GetDirectoryName(current);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    sfd.InitialDirectory = dir;
                }
                sfd.FileName = Path.GetFileName(current);
            }

            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                txtOutputPath.Text = sfd.FileName;
            }
        }

        private void BtnExecute_Click(object? sender, EventArgs e)
        {
            if (!ValidateInput()) return;

            Options = ReadOptionsFromControls();
            DialogResult = DialogResult.OK;
            Close();
        }

        private bool ValidateInput()
        {
            if (!chkSolid3d.Checked && !chkBody.Checked && !chkSurface.Checked && !chkOtherMeshes.Checked)
            {
                MessageBox.Show(this, "Vui lòng chọn ít nhất một loại đối tượng hình học (3D Solid, Body, Surface hoặc Mesh).", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                chkSolid3d.Focus();
                return false;
            }

            if (cboScope.SelectedIndex == (int)IfcSourceScope.SelectedEntities && _sourceIds.Count == 0)
            {
                MessageBox.Show(this, "Chưa chọn đối tượng nào trên bản vẽ. Bấm 'Chọn trên bản vẽ...' hoặc chuyển phạm vi sang ModelSpace.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnPickSource.Focus();
                return false;
            }

            string outPath = txtOutputPath.Text.Trim();
            if (string.IsNullOrWhiteSpace(outPath))
            {
                MessageBox.Show(this, "Vui lòng chỉ định đường dẫn file IFC đầu ra.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtOutputPath.Focus();
                return false;
            }

            if (!outPath.EndsWith(".ifc", StringComparison.OrdinalIgnoreCase))
            {
                txtOutputPath.Text = outPath + ".ifc";
            }

            return true;
        }

        private void UpdateScopeState()
        {
            bool isSelectedMode = cboScope.SelectedIndex == (int)IfcSourceScope.SelectedEntities;
            string insunitsText = _db.Insunits.ToString();
            if (isSelectedMode)
            {
                lblSourceSummary.Text = $"Đã chọn thủ công: {_sourceIds.Count} đối tượng | INSUNITS: {insunitsText}";
            }
            else
            {
                lblSourceSummary.Text =
                    $"ModelSpace: {_modelSolidCount} Solid3d, {_modelBodyCount} Body, {_modelSurfaceCount} Surface | INSUNITS: {insunitsText}";
            }
        }
    }
}
