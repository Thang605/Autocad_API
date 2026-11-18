using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Civil_Tool_2
{
    public enum OutputObjectType
    {
        SolidsBasedOnCorridorSampling = 0,
        SolidsSweptSolids = 1,
        Bodies = 2
    }

    public enum OutputDestination
    {
        InsertIntoCurrentDrawing = 0,
        AddToExistingDrawing = 1,
        AddToNewDrawing = 2
    }

    public partial class ExtractCorridorSolidsForm : Form
    {
        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();
        private static readonly char[] InvalidPathChars = Path.GetInvalidPathChars();

        private readonly Database _db;
        private string _cachedDrawingDir = string.Empty;
        private string _cachedDrawingBaseName = "Drawing";

        private bool _isUpdatingUi;
        private bool _validationQueued;
        private bool _userEditedFilePath;
        private bool _pendingInitialCodeLoad;

        public ObjectId SelectedCorridorId { get; private set; } = ObjectId.Null;
        public OutputObjectType ObjectType { get; private set; } = OutputObjectType.SolidsBasedOnCorridorSampling;
        public OutputDestination Destination { get; private set; } = OutputDestination.AddToNewDrawing;

        public bool ExportShapes => chkExportShapes.Checked;
        public bool ExportLinks => chkExportLinks.Checked;
        public bool CreateSolidForShape => ObjectType != OutputObjectType.Bodies;
        public bool SweepSolidForShape => ObjectType == OutputObjectType.SolidsSweptSolids;
        public bool FilterCodes => radSelectedCodes.Checked;
        public List<string> IncludedCodes { get; private set; } = new();

        public bool AttachXData => chkAttachXData.Checked;

        public string OutputFilePath => txtFilePath.Text.Trim();
        public bool OverwriteIfExists => chkOverwrite.Checked;
        public bool OpenAfterExport => chkOpenAfterExport.Checked;
        public bool OpenFolderAfterExport => chkOpenFolderAfterExport.Checked;
        public bool FormAccepted { get; private set; }

        public ExtractCorridorSolidsForm(Database db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            CacheCurrentDrawingPathInfo();
            InitializeComponent();
            LoadData();
            RestoreLastSettings();
            this.Shown += OnFormShown;
        }

        private void CacheCurrentDrawingPathInfo()
        {
            string? drawingPath = null;
            try
            {
                drawingPath = _db.Filename;
            }
            catch
            {
                drawingPath = null;
            }

            if (!string.IsNullOrWhiteSpace(drawingPath))
            {
                try
                {
                    string? dir = Path.GetDirectoryName(drawingPath);
                    if (!string.IsNullOrWhiteSpace(dir))
                        _cachedDrawingDir = dir;

                    string baseName = Path.GetFileNameWithoutExtension(drawingPath);
                    if (!string.IsNullOrWhiteSpace(baseName))
                        _cachedDrawingBaseName = baseName;
                }
                catch
                {
                    _cachedDrawingDir = string.Empty;
                }
            }

            if (string.IsNullOrWhiteSpace(_cachedDrawingDir))
            {
                _cachedDrawingDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }
        }

        private void OnFormShown(object? sender, EventArgs e)
        {
            if (!_pendingInitialCodeLoad) return;
            _pendingInitialCodeLoad = false;

            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed)
                    {
                        EnsureCodesLoadedForCurrentCorridor(forceReload: false);
                    }
                }));
            }
        }

        private void LoadData()
        {
            cmbCorridor.BeginUpdate();
            try
            {
                cmbCorridor.Items.Clear();
                using var tr = _db.TransactionManager.StartTransaction();
                CivilDocument? cdoc = CivilDocument.GetCivilDocument(_db);
                if (cdoc != null)
                {
                    foreach (ObjectId id in cdoc.CorridorCollection)
                    {
                        if (!PersistentState.IsAlive(id, _db)) continue;
                        if (tr.GetObject(id, OpenMode.ForRead) is Corridor corridor && !string.IsNullOrEmpty(corridor.Name))
                        {
                            int baselineCount = corridor.Baselines.Count;
                            int regionCount = 0;
                            foreach (Baseline bl in corridor.Baselines)
                            {
                                regionCount += bl.BaselineRegions.Count;
                            }

                            bool isOutOfDate = false;
                            try { isOutOfDate = corridor.IsOutOfDate; } catch { }

                            cmbCorridor.Items.Add(new ExtractCorridorComboItem(
                                corridor.Name, id, baselineCount, regionCount, isOutOfDate));
                        }
                    }
                }
                tr.Commit();
            }
            catch (Exception ex)
            {
                SetStatus($"Lỗi nạp danh sách Corridor: {ex.Message}", Color.Red);
            }
            finally
            {
                cmbCorridor.EndUpdate();
            }
        }

        private void OnCorridorChanged()
        {
            if (_isUpdatingUi) return;

            var item = cmbCorridor.SelectedItem as ExtractCorridorComboItem;
            if (item == null || item.Id.IsNull)
            {
                lblCorridorInfo.Text = "Thông tin: Chưa chọn Corridor";
                ClearCodeLists();
                SetFilePathControls(string.Empty, fromUser: false);
                btnReloadCodes.Enabled = false;
                ValidateForm();
                return;
            }

            btnReloadCodes.Enabled = true;

            if (!_userEditedFilePath)
            {
                GenerateDefaultFilePath(item.Name);
            }

            ApplyCorridorSummaryAndCodes(item, loadUncachedOnlyWhenFiltering: true);
            ValidateForm();
        }

        private void ApplyCorridorSummaryAndCodes(ExtractCorridorComboItem item, bool loadUncachedOnlyWhenFiltering)
        {
            string outOfDateHint = item.IsOutOfDate ? " | ⚠ Corridor chưa cập nhật (Out of date)" : string.Empty;

            if (TryGetCachedCodes(_db, item.Id, out string[] shapes, out string[] links))
            {
                PopulateCodeLists(shapes, links);
                lblCorridorInfo.Text =
                    $"Thông tin: {item.BaselineCount} Baseline, {item.RegionCount} Phân đoạn. " +
                    $"{shapes.Length} mã Shape, {links.Length} mã Link (đã đệm){outOfDateHint}.";
                return;
            }

            ClearCodeLists();

            if (loadUncachedOnlyWhenFiltering && !radSelectedCodes.Checked)
            {
                lblCorridorInfo.Text =
                    $"Thông tin: {item.BaselineCount} Baseline, {item.RegionCount} Phân đoạn{outOfDateHint} — " +
                    "Chế độ xuất toàn bộ mã (chọn lọc mã hoặc bấm 'Tải / Làm mới mã' để nạp danh sách).";
                return;
            }

            EnsureCodesLoadedForCurrentCorridor(forceReload: false);
        }

        private void EnsureCodesLoadedForCurrentCorridor(bool forceReload)
        {
            var item = cmbCorridor.SelectedItem as ExtractCorridorComboItem;
            if (item == null || item.Id.IsNull) return;

            if (!forceReload && TryGetCachedCodes(_db, item.Id, out string[] cachedShapes, out string[] cachedLinks))
            {
                PopulateCodeLists(cachedShapes, cachedLinks);
                string hint = item.IsOutOfDate ? " | ⚠ Corridor chưa cập nhật (Out of date)" : string.Empty;
                lblCorridorInfo.Text =
                    $"Thông tin: {item.BaselineCount} Baseline, {item.RegionCount} Phân đoạn. " +
                    $"{cachedShapes.Length} mã Shape, {cachedLinks.Length} mã Link{hint}.";
                ValidateForm();
                return;
            }

            Cursor? previousCursor = this.Cursor;
            this.Cursor = Cursors.WaitCursor;
            SetStatus($"⏳ Đang đọc mã Shape & Link từ Corridor '{item.Name}' ({item.RegionCount} phân đoạn)...", Color.DarkBlue);
            lblStatus.Refresh();

            try
            {
                string[] shapes = Array.Empty<string>();
                string[] links = Array.Empty<string>();

                using (var tr = _db.TransactionManager.StartTransaction())
                {
                    if (tr.GetObject(item.Id, OpenMode.ForRead) is Corridor corridor)
                    {
                        shapes = NormalizeCodes(corridor.GetShapeCodes());
                        links = NormalizeCodes(corridor.GetLinkCodes());
                    }
                    tr.Commit();
                }

                SetCachedCodes(_db, item.Id, shapes, links);
                PopulateCodeLists(shapes, links);

                string outOfDateHint = item.IsOutOfDate ? " | ⚠ Corridor chưa cập nhật (Out of date)" : string.Empty;
                lblCorridorInfo.Text =
                    $"Thông tin: {item.BaselineCount} Baseline, {item.RegionCount} Phân đoạn. " +
                    $"{shapes.Length} mã Shape, {links.Length} mã Link{outOfDateHint}.";
            }
            catch (Exception ex)
            {
                SetStatus($"Lỗi đọc mã từ Corridor: {ex.Message}", Color.Red);
            }
            finally
            {
                this.Cursor = previousCursor ?? Cursors.Default;
            }

            ValidateForm();
        }

        private static string[] NormalizeCodes(string[]? rawCodes)
        {
            if (rawCodes == null || rawCodes.Length == 0) return Array.Empty<string>();
            return rawCodes
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private void ClearCodeLists()
        {
            bool prev = _isUpdatingUi;
            _isUpdatingUi = true;
            chkListShapes.BeginUpdate();
            chkListLinks.BeginUpdate();
            try
            {
                chkListShapes.Items.Clear();
                chkListLinks.Items.Clear();
            }
            finally
            {
                chkListShapes.EndUpdate();
                chkListLinks.EndUpdate();
                _isUpdatingUi = prev;
            }
        }

        private void PopulateCodeLists(string[] shapes, string[] links)
        {
            bool prev = _isUpdatingUi;
            _isUpdatingUi = true;
            chkListShapes.BeginUpdate();
            chkListLinks.BeginUpdate();
            try
            {
                chkListShapes.Items.Clear();
                bool defaultAllShapes = _lastSelectedShapeCodes.Count == 0;
                foreach (string sc in shapes)
                {
                    chkListShapes.Items.Add(sc, defaultAllShapes || _lastSelectedShapeCodes.Contains(sc));
                }

                chkListLinks.Items.Clear();
                bool defaultAllLinks = _lastSelectedLinkCodes.Count == 0;
                foreach (string lc in links)
                {
                    chkListLinks.Items.Add(lc, defaultAllLinks || _lastSelectedLinkCodes.Contains(lc));
                }
            }
            finally
            {
                chkListShapes.EndUpdate();
                chkListLinks.EndUpdate();
                _isUpdatingUi = prev;
            }
        }

        private void GenerateDefaultFilePath(string corridorName)
        {
            string targetDir = (!string.IsNullOrWhiteSpace(_lastExportFolder))
                ? _lastExportFolder
                : _cachedDrawingDir;

            string safeCorridorName = string.Join("_", corridorName.Split(InvalidFileNameChars));
            string fileName = $"{_cachedDrawingBaseName}_{safeCorridorName}_Solids.dwg";
            string fullPath = Path.Combine(targetDir, fileName);

            SetFilePathControls(fullPath, fromUser: false);
            _userEditedFilePath = false;
        }

        private void SetFilePathControls(string path, bool fromUser)
        {
            bool prev = _isUpdatingUi;
            _isUpdatingUi = true;
            try
            {
                if (txtFilePath.Text != path) txtFilePath.Text = path;
                if (txtStep1FilePath.Text != path) txtStep1FilePath.Text = path;
                if (fromUser) _userEditedFilePath = true;
            }
            finally
            {
                _isUpdatingUi = prev;
            }
        }

        private void OnFilePathTextChanged(object? sender, EventArgs e)
        {
            if (_isUpdatingUi) return;

            _isUpdatingUi = true;
            try
            {
                _userEditedFilePath = true;
                if (ReferenceEquals(sender, txtStep1FilePath) && txtFilePath.Text != txtStep1FilePath.Text)
                {
                    txtFilePath.Text = txtStep1FilePath.Text;
                }
                else if (ReferenceEquals(sender, txtFilePath) && txtStep1FilePath.Text != txtFilePath.Text)
                {
                    txtStep1FilePath.Text = txtFilePath.Text;
                }
            }
            finally
            {
                _isUpdatingUi = false;
            }

            ValidateForm();
        }

        private void BtnPickCorridor_Click(object? sender, EventArgs e)
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            using var interaction = ed.StartUserInteraction(this);
            var peo = new PromptEntityOptions("\nChọn Corridor trên bản vẽ: ");
            peo.SetRejectMessage("\nĐối tượng chọn phải là Corridor Civil 3D.");
            peo.AddAllowedClass(typeof(Corridor), exactMatch: false);

            var per = ed.GetEntity(peo);
            interaction.End();

            if (per.Status == PromptStatus.OK)
            {
                if (!SelectCorridorById(per.ObjectId))
                {
                    MessageBox.Show(
                        "Corridor vừa chọn không thuộc danh sách Corridor của bản vẽ hiện hành.",
                        "Thông báo",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
        }

        public bool SelectCorridorById(ObjectId id)
        {
            if (!PersistentState.IsAlive(id, _db)) return false;

            for (int i = 0; i < cmbCorridor.Items.Count; i++)
            {
                if (cmbCorridor.Items[i] is ExtractCorridorComboItem item && item.Id == id)
                {
                    cmbCorridor.SelectedIndex = i;
                    return true;
                }
            }

            return false;
        }

        private void BtnBrowse_Click(object? sender, EventArgs e)
        {
            string current = txtFilePath.Text.Trim();
            if (radAddExisting.Checked)
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Chọn file bản vẽ AutoCAD DWG có sẵn để thêm Solids",
                    Filter = "AutoCAD Drawing (*.dwg)|*.dwg|All files (*.*)|*.*"
                };
                TrySetInitialDirectory(ofd, current);
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    SetFilePathControls(ofd.FileName, fromUser: true);
                    ValidateForm();
                }
            }
            else
            {
                using var sfd = new SaveFileDialog
                {
                    Title = "Chọn vị trí lưu file AutoCAD 3D Solids DWG mới",
                    Filter = "AutoCAD Drawing (*.dwg)|*.dwg|All files (*.*)|*.*",
                    DefaultExt = "dwg"
                };
                TrySetInitialDirectory(sfd, current);
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    SetFilePathControls(sfd.FileName, fromUser: true);
                    ValidateForm();
                }
            }
        }

        private static void TrySetInitialDirectory(FileDialog dialog, string currentPath)
        {
            if (string.IsNullOrWhiteSpace(currentPath)) return;
            try
            {
                string? dir = Path.GetDirectoryName(currentPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    dialog.InitialDirectory = dir;
                }
                string fn = Path.GetFileName(currentPath);
                if (!string.IsNullOrEmpty(fn))
                {
                    dialog.FileName = fn;
                }
            }
            catch { }
        }

        private void SetAllChecked(CheckedListBox list, bool check)
        {
            bool prev = _isUpdatingUi;
            _isUpdatingUi = true;
            list.BeginUpdate();
            try
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    list.SetItemChecked(i, check);
                }
            }
            finally
            {
                list.EndUpdate();
                _isUpdatingUi = prev;
            }
            ValidateForm();
        }

        private void QueueValidateForm()
        {
            if (_isUpdatingUi || _validationQueued || !IsHandleCreated || IsDisposed) return;

            _validationQueued = true;
            BeginInvoke(new Action(() =>
            {
                _validationQueued = false;
                if (!IsDisposed) ValidateForm();
            }));
        }

        private void ValidateForm()
        {
            if (_isUpdatingUi) return;

            var item = cmbCorridor.SelectedItem as ExtractCorridorComboItem;
            if (item == null || item.Id.IsNull)
            {
                SetValidationError("⚠ Vui lòng chọn Corridor cần trích xuất solid.");
                return;
            }

            if (!chkExportShapes.Checked && !chkExportLinks.Checked)
            {
                SetValidationError("⚠ Vui lòng tích chọn ít nhất Shapes hoặc Links.");
                return;
            }

            if (radSelectedCodes.Checked)
            {
                int selectedCount = 0;
                if (chkExportShapes.Checked) selectedCount += chkListShapes.CheckedItems.Count;
                if (chkExportLinks.Checked) selectedCount += chkListLinks.CheckedItems.Count;

                if (selectedCount == 0)
                {
                    SetValidationError("⚠ Bạn đang chọn lọc mã code nhưng chưa đánh dấu mã nào.");
                    return;
                }
            }

            if (!radInsertCurrent.Checked && !ValidateOutputPathSyntax(txtFilePath.Text.Trim()))
            {
                return;
            }

            SetStatus("✓ Sẵn sàng trích xuất 3D Solids từ Corridor.", Color.DarkGreen);
            btnExtract.Enabled = true;
        }

        private bool ValidateOutputPathSyntax(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                SetValidationError("⚠ Vui lòng chỉ định đường dẫn file DWG (dùng nút Chọn file...).");
                return false;
            }

            if (path.IndexOfAny(InvalidPathChars) >= 0)
            {
                SetValidationError("⚠ Đường dẫn file chứa ký tự không hợp lệ.");
                return false;
            }

            try
            {
                if (!Path.IsPathRooted(path))
                {
                    SetValidationError("⚠ Vui lòng nhập đường dẫn đầy đủ tới file DWG.");
                    return false;
                }

                string fileName = Path.GetFileName(path);
                if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(InvalidFileNameChars) >= 0)
                {
                    SetValidationError("⚠ Tên file DWG không hợp lệ.");
                    return false;
                }
            }
            catch
            {
                SetValidationError("⚠ Đường dẫn file không hợp lệ.");
                return false;
            }

            return true;
        }

        private void SetValidationError(string message)
        {
            SetStatus(message, Color.Red);
            btnExtract.Enabled = false;
        }

        private void SetStatus(string message, Color color)
        {
            lblStatus.Text = message;
            lblStatus.ForeColor = color;
        }

        private void BtnExtract_Click(object? sender, EventArgs e)
        {
            var item = cmbCorridor.SelectedItem as ExtractCorridorComboItem;
            if (item == null || item.Id.IsNull) return;

            SelectedCorridorId = item.Id;
            ObjectType = (OutputObjectType)cmbObjectType.SelectedIndex;

            if (radInsertCurrent.Checked) Destination = OutputDestination.InsertIntoCurrentDrawing;
            else if (radAddExisting.Checked) Destination = OutputDestination.AddToExistingDrawing;
            else Destination = OutputDestination.AddToNewDrawing;

            if (Destination != OutputDestination.InsertIntoCurrentDrawing && !VerifyOutputFileOnDisk())
            {
                return;
            }

            IncludedCodes.Clear();
            if (radSelectedCodes.Checked)
            {
                if (chkExportShapes.Checked)
                {
                    foreach (var sc in chkListShapes.CheckedItems)
                    {
                        if (sc != null) IncludedCodes.Add(sc.ToString()!);
                    }
                }
                if (chkExportLinks.Checked)
                {
                    foreach (var lc in chkListLinks.CheckedItems)
                    {
                        if (lc != null) IncludedCodes.Add(lc.ToString()!);
                    }
                }
            }

            SaveCurrentSettings();
            FormAccepted = true;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private bool VerifyOutputFileOnDisk()
        {
            string outputPath = OutputFilePath;
            if (!ValidateOutputPathSyntax(outputPath)) return false;

            try
            {
                string fullTarget = Path.GetFullPath(outputPath);
                foreach (Autodesk.AutoCAD.ApplicationServices.Document openDoc in Application.DocumentManager)
                {
                    string openPath = openDoc?.Database?.Filename ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(openPath) &&
                        string.Equals(Path.GetFullPath(openPath), fullTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(
                            $"File '{Path.GetFileName(outputPath)}' đang được mở trong AutoCAD.\n" +
                            "Vui lòng đóng file đích hoặc chọn tên file khác.",
                            "File đích đang mở",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return false;
                    }
                }
            }
            catch { }

            if (Destination == OutputDestination.AddToExistingDrawing && !File.Exists(outputPath))
            {
                MessageBox.Show(
                    $"File bản vẽ có sẵn '{outputPath}' không tồn tại.",
                    "Thiếu file đích",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return false;
            }

            if (Destination == OutputDestination.AddToNewDrawing && File.Exists(outputPath) && !chkOverwrite.Checked)
            {
                var confirm = MessageBox.Show(
                    $"File '{Path.GetFileName(outputPath)}' đã tồn tại.\nBạn có muốn ghi đè lên file này không?",
                    "Xác nhận ghi đè file",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (confirm != DialogResult.Yes) return false;
            }

            string? dir = Path.GetDirectoryName(outputPath);
            if (Destination == OutputDestination.AddToNewDrawing && !string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
            {
                var createConfirm = MessageBox.Show(
                    $"Thư mục '{dir}' chưa tồn tại.\nBạn có muốn tự động tạo thư mục này không?",
                    "Tạo thư mục lưu file",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (createConfirm != DialogResult.Yes) return false;
            }

            return true;
        }
    }

    internal sealed class ExtractCorridorComboItem
    {
        public string Name { get; }
        public ObjectId Id { get; }
        public int BaselineCount { get; }
        public int RegionCount { get; }
        public bool IsOutOfDate { get; }

        public ExtractCorridorComboItem(string name, ObjectId id, int baselineCount, int regionCount, bool isOutOfDate)
        {
            Name = name;
            Id = id;
            BaselineCount = baselineCount;
            RegionCount = regionCount;
            IsOutOfDate = isOutOfDate;
        }

        public override string ToString() => Name;
    }
}
