using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using WinFormsColor = System.Drawing.Color;
using WinFormsFont = System.Drawing.Font;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Civil_Tool_2
{
    public partial class TrichXuatSolidKetCauAoDuongForm
    {
        private static PavementSolidOutputDestination _lastDestination = PavementSolidOutputDestination.NewDrawing;
        private static string _lastOutputFilePath = string.Empty;
        private static string _lastOutputFolder = string.Empty;
        private static bool _lastUserEditedOutputPath = false;
        private static bool _lastOverwriteExisting = true;
        private static bool _lastOpenAfterExport = true;
        private static bool _lastOpenFolderAfterExport = false;

        private bool _isUpdatingOutputPath = false;
        private bool _userEditedOutputPath = false;

        private GroupBox grpOutput = null!;
        private ComboBox cboDestination = null!;
        private TextBox txtOutputFilePath = null!;
        private Button btnBrowseOutput = null!;
        private CheckBox chkOverwriteExisting = null!;
        private CheckBox chkOpenAfterExport = null!;
        private CheckBox chkOpenFolderAfterExport = null!;

        public string PendingExportedFilePath { get; private set; } = string.Empty;
        public bool PendingOpenAfterExport { get; private set; }
        public bool PendingOpenFolderAfterExport { get; private set; }

        private void BuildOutputGroup()
        {
            grpOutput = new GroupBox
            {
                Text = "4. Đích xuất file CAD (.dwg)",
                Font = new WinFormsFont("Segoe UI", 9.5F, FontStyle.Bold),
                Dock = DockStyle.Bottom,
                Height = 94,
                Padding = new Padding(12, 8, 12, 8)
            };

            WinFormsLabel lblDestination = new WinFormsLabel
            {
                Text = "Nơi xuất đối tượng:",
                Font = new WinFormsFont("Segoe UI", 9F, FontStyle.Regular),
                Left = 14,
                Top = 26,
                Width = 130,
                UseMnemonic = false
            };

            cboDestination = new ComboBox
            {
                Left = 148,
                Top = 23,
                Width = 250,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new WinFormsFont("Segoe UI", 9F, FontStyle.Bold)
            };
            cboDestination.Items.Add("Xuất ra file CAD mới (.dwg)");
            cboDestination.Items.Add("Thêm vào file CAD có sẵn (.dwg)");
            cboDestination.Items.Add("Chèn vào bản vẽ hiện hành");
            cboDestination.SelectedIndex = 0;
            cboDestination.SelectedIndexChanged += (s, e) => UpdateOutputDestinationState();

            chkOverwriteExisting = new CheckBox
            {
                Text = "Ghi đè nếu đã tồn tại",
                Font = new WinFormsFont("Segoe UI", 8.5F, FontStyle.Regular),
                Left = 414,
                Top = 25,
                Width = 165,
                Checked = true,
                UseMnemonic = false
            };

            chkOpenAfterExport = new CheckBox
            {
                Text = "Mở file DWG sau khi xuất",
                Font = new WinFormsFont("Segoe UI", 8.5F, FontStyle.Regular),
                Left = 584,
                Top = 25,
                Width = 185,
                Checked = true,
                UseMnemonic = false
            };

            chkOpenFolderAfterExport = new CheckBox
            {
                Text = "Mở thư mục",
                Font = new WinFormsFont("Segoe UI", 8.5F, FontStyle.Regular),
                Left = 774,
                Top = 25,
                Width = 120,
                Checked = false,
                UseMnemonic = false
            };

            WinFormsLabel lblOutputPath = new WinFormsLabel
            {
                Text = "File CAD (.dwg) đích:",
                Font = new WinFormsFont("Segoe UI", 9F, FontStyle.Regular),
                Left = 14,
                Top = 58,
                Width = 130,
                UseMnemonic = false
            };

            txtOutputFilePath = new TextBox
            {
                Left = 148,
                Top = 55,
                Width = 610,
                Font = new WinFormsFont("Segoe UI", 9F, FontStyle.Regular),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            txtOutputFilePath.TextChanged += (s, e) =>
            {
                if (!_isUpdatingOutputPath)
                {
                    _userEditedOutputPath = true;
                }
            };

            btnBrowseOutput = new Button
            {
                Text = "📂 Chọn file...",
                Left = 768,
                Top = 53,
                Width = 164,
                Height = 29,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = WinFormsColor.FromArgb(24, 76, 120),
                ForeColor = WinFormsColor.White,
                FlatStyle = FlatStyle.Flat,
                Font = new WinFormsFont("Segoe UI", 8.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            btnBrowseOutput.FlatAppearance.BorderSize = 0;
            btnBrowseOutput.Click += BtnBrowseOutput_Click;

            grpOutput.Controls.Add(lblDestination);
            grpOutput.Controls.Add(cboDestination);
            grpOutput.Controls.Add(chkOverwriteExisting);
            grpOutput.Controls.Add(chkOpenAfterExport);
            grpOutput.Controls.Add(chkOpenFolderAfterExport);
            grpOutput.Controls.Add(lblOutputPath);
            grpOutput.Controls.Add(txtOutputFilePath);
            grpOutput.Controls.Add(btnBrowseOutput);
        }

        private PavementSolidOutputDestination GetSelectedOutputDestination()
        {
            return cboDestination?.SelectedIndex switch
            {
                1 => PavementSolidOutputDestination.ExistingDrawing,
                2 => PavementSolidOutputDestination.CurrentDrawing,
                _ => PavementSolidOutputDestination.NewDrawing
            };
        }

        private void UpdateOutputDestinationState()
        {
            if (cboDestination == null) return;

            var dest = GetSelectedOutputDestination();
            bool isExternalFile = dest != PavementSolidOutputDestination.CurrentDrawing;

            txtOutputFilePath.Enabled = isExternalFile;
            btnBrowseOutput.Enabled = isExternalFile;
            chkOverwriteExisting.Enabled = dest == PavementSolidOutputDestination.NewDrawing;
            chkOpenAfterExport.Enabled = isExternalFile;
            chkOpenFolderAfterExport.Enabled = isExternalFile;

            if (isExternalFile && string.IsNullOrWhiteSpace(txtOutputFilePath.Text))
            {
                SetOutputPathText(BuildDefaultOutputFilePath(), markUserEdited: false);
            }
        }

        private void BtnBrowseOutput_Click(object? sender, EventArgs e)
        {
            var dest = GetSelectedOutputDestination();
            string initialPath = txtOutputFilePath.Text.Trim();
            if (string.IsNullOrWhiteSpace(initialPath))
            {
                initialPath = BuildDefaultOutputFilePath();
            }

            string initialDir = GetExistingDirectoryOrFallback(initialPath);
            string initialName = Path.GetFileName(initialPath);
            if (string.IsNullOrWhiteSpace(initialName))
            {
                initialName = "CauKien_3DSolid.dwg";
            }

            if (dest == PavementSolidOutputDestination.ExistingDrawing)
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Chọn file CAD (.dwg) có sẵn để thêm đối tượng",
                    Filter = "AutoCAD Drawing (*.dwg)|*.dwg",
                    InitialDirectory = initialDir,
                    FileName = initialName,
                    CheckFileExists = true
                };

                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    SetOutputPathText(ofd.FileName, markUserEdited: true);
                }
            }
            else
            {
                using var sfd = new SaveFileDialog
                {
                    Title = "Chọn vị trí lưu file CAD (.dwg) mới",
                    Filter = "AutoCAD Drawing (*.dwg)|*.dwg",
                    DefaultExt = "dwg",
                    AddExtension = true,
                    OverwritePrompt = false,
                    InitialDirectory = initialDir,
                    FileName = initialName
                };

                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    SetOutputPathText(sfd.FileName, markUserEdited: true);
                }
            }
        }

        private void RefreshDefaultOutputFilePathIfAuto()
        {
            if (txtOutputFilePath == null || _userEditedOutputPath) return;
            SetOutputPathText(BuildDefaultOutputFilePath(), markUserEdited: false);
        }

        private void SetOutputPathText(string path, bool markUserEdited)
        {
            _isUpdatingOutputPath = true;
            try
            {
                txtOutputFilePath.Text = path;
                _userEditedOutputPath = markUserEdited;
            }
            finally
            {
                _isUpdatingOutputPath = false;
            }
        }

        private string BuildDefaultOutputFilePath()
        {
            string baseDir = GetDefaultOutputDirectory();
            string surfacePart = GetPrimarySelectedSurfaceDisplayName();
            string structPart = GetCurrentDefaultStructureName();

            string rawFileName;
            if (!string.IsNullOrWhiteSpace(surfacePart) && !string.IsNullOrWhiteSpace(structPart))
            {
                rawFileName = surfacePart.IndexOf(structPart, StringComparison.OrdinalIgnoreCase) >= 0
                    ? $"{surfacePart}_Solid"
                    : $"{surfacePart}_{structPart}";
            }
            else if (!string.IsNullOrWhiteSpace(surfacePart))
            {
                rawFileName = $"{surfacePart}_Solid";
            }
            else if (!string.IsNullOrWhiteSpace(structPart))
            {
                rawFileName = $"{structPart}_Solid";
            }
            else
            {
                rawFileName = "CauKien_3DSolid";
            }

            string safeName = SanitizeWindowsFileName(rawFileName);
            return Path.Combine(baseDir, safeName + ".dwg");
        }

        private string GetDefaultOutputDirectory()
        {
            if (!string.IsNullOrWhiteSpace(_lastOutputFolder) && Directory.Exists(_lastOutputFolder))
            {
                return _lastOutputFolder;
            }

            try
            {
                string dbPath = _db?.Filename ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(dbPath))
                {
                    string? dbDir = Path.GetDirectoryName(dbPath);
                    if (!string.IsNullOrWhiteSpace(dbDir) && Directory.Exists(dbDir))
                    {
                        return dbDir;
                    }
                }
            }
            catch { }

            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private string GetExistingDirectoryOrFallback(string filePath)
        {
            try
            {
                string? dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    return dir;
                }
            }
            catch { }

            return GetDefaultOutputDirectory();
        }

        private string GetPrimarySelectedSurfaceDisplayName()
        {
            if (_selectedSurfaceIds != null && _selectedSurfaceIds.Count > 1)
            {
                return "TongHop";
            }

            if (cboSurfaces?.SelectedItem is SurfaceDropdownItem item &&
                item.SurfaceIds.Count == 1 &&
                !string.IsNullOrWhiteSpace(item.DisplayText))
            {
                return item.DisplayText.Trim();
            }

            return string.Empty;
        }

        private static string SanitizeWindowsFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "CauKien_3DSolid";

            char[] invalid = Path.GetInvalidFileNameChars();
            string cleaned = new string(name.Trim().Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
            while (cleaned.Contains("  "))
            {
                cleaned = cleaned.Replace("  ", " ");
            }
            cleaned = cleaned.Trim(' ', '.');
            return string.IsNullOrWhiteSpace(cleaned) ? "CauKien_3DSolid" : cleaned;
        }

        private bool ValidateOutputOptions(out PavementSolidOutputOptions options)
        {
            var dest = GetSelectedOutputDestination();
            string path = (txtOutputFilePath?.Text ?? string.Empty).Trim();

            if (dest != PavementSolidOutputDestination.CurrentDrawing)
            {
                if (string.IsNullOrWhiteSpace(path))
                {
                    MessageBox.Show(
                        this,
                        "Vui lòng nhập hoặc chọn đường dẫn file CAD (.dwg) đích!",
                        "Thiếu Đường Dẫn File CAD",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    options = new PavementSolidOutputOptions();
                    return false;
                }

                if (!path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase))
                {
                    path += ".dwg";
                    SetOutputPathText(path, markUserEdited: _userEditedOutputPath);
                }

                if (dest == PavementSolidOutputDestination.ExistingDrawing && !File.Exists(path))
                {
                    MessageBox.Show(
                        this,
                        $"File CAD đích không tồn tại:\n{path}\n\nHãy chọn file có sẵn hoặc chuyển sang chế độ 'Xuất ra file CAD mới (.dwg)'.",
                        "Không Tìm Thấy File CAD",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    options = new PavementSolidOutputOptions();
                    return false;
                }

                if (dest == PavementSolidOutputDestination.NewDrawing &&
                    File.Exists(path) &&
                    !chkOverwriteExisting.Checked)
                {
                    MessageBox.Show(
                        this,
                        $"File CAD đích đã tồn tại:\n{path}\n\nHãy tick 'Ghi đè nếu đã tồn tại' hoặc đổi sang tên file mới.",
                        "File CAD Đã Tồn Tại",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    options = new PavementSolidOutputOptions();
                    return false;
                }
            }

            options = new PavementSolidOutputOptions
            {
                Destination = dest,
                OutputFilePath = path,
                OverwriteExisting = chkOverwriteExisting.Checked,
                OpenAfterExport = chkOpenAfterExport.Checked,
                OpenFolderAfterExport = chkOpenFolderAfterExport.Checked,
                UseFastChunkedEngine = chkUseFastChunkedSolid?.Checked ?? true
            };
            return true;
        }

        private void RestoreOutputSettings()
        {
            if (cboDestination == null) return;

            int destIdx = (int)_lastDestination;
            cboDestination.SelectedIndex = (destIdx >= 0 && destIdx < cboDestination.Items.Count) ? destIdx : 0;
            chkOverwriteExisting.Checked = _lastOverwriteExisting;
            chkOpenAfterExport.Checked = _lastOpenAfterExport;
            chkOpenFolderAfterExport.Checked = _lastOpenFolderAfterExport;

            if (_lastUserEditedOutputPath && !string.IsNullOrWhiteSpace(_lastOutputFilePath))
            {
                SetOutputPathText(_lastOutputFilePath, markUserEdited: true);
            }
            else
            {
                SetOutputPathText(BuildDefaultOutputFilePath(), markUserEdited: false);
            }

            UpdateOutputDestinationState();
        }

        private void SaveOutputSettings()
        {
            if (cboDestination == null) return;

            _lastDestination = GetSelectedOutputDestination();
            _lastOverwriteExisting = chkOverwriteExisting.Checked;
            _lastOpenAfterExport = chkOpenAfterExport.Checked;
            _lastOpenFolderAfterExport = chkOpenFolderAfterExport.Checked;
            _lastUserEditedOutputPath = _userEditedOutputPath;

            string path = (txtOutputFilePath?.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(path))
            {
                _lastOutputFilePath = path;
                try
                {
                    string? dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    {
                        _lastOutputFolder = dir;
                    }
                }
                catch { }
            }
        }

        private static void OpenFolderSelectingFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
                {
                    UseShellExecute = true
                });
            }
            catch { }
        }
    }
}
