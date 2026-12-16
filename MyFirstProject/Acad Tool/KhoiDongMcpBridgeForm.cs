// (C) Copyright 2026 by T27
// Giao diện Form điều khiển & giám sát AutoCAD / Civil 3D MCP Bridge Server (AT_Khoi_Dong_Mcp_Bridge - Bridge v4.0 P0 Hardened)
//
using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.Mcp;
using MyFirstProject.Shared.UI;
using FlowDirection = System.Windows.Forms.FlowDirection;
using Font = System.Drawing.Font;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsCheckBox = System.Windows.Forms.CheckBox;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace MyFirstProject.Acad_Tool
{
    public class KhoiDongMcpBridgeForm : Form
    {
        private sealed class AccessModeItem
        {
            public McpAccessMode Mode { get; }
            public string Display { get; }

            public AccessModeItem(McpAccessMode mode, string display)
            {
                Mode = mode;
                Display = display;
            }

            public override string ToString() => Display;
        }

        // ═══════════════════════════════════════════════════════════════════════
        // PERSISTENT STATE (Ghi nhớ toàn bộ thông số & tùy chọn giữa các lần mở)
        // ═══════════════════════════════════════════════════════════════════════
        // AppDomain dùng chung giữa các bản nạp nóng. Chỉ nhớ cổng, không chuyển token/quyền ghi.
        private const string PortKey = "Civil3DTools.McpBridge.Port";
        private static int _lastPort = AppDomain.CurrentDomain.GetData(PortKey) is int p && p is >= 1024 and <= 65535 ? p : 18888;
        internal static void RememberActivePort(int port)
        {
            _lastPort = port;
            AppDomain.CurrentDomain.SetData(PortKey, port);
        }
        private static bool _lastAutoStartOnLoad = true;
        private static bool _lastAutoZoomExtents = true;
        private static bool _lastIncludeCivilInStatus = true;
        private static McpAccessMode _lastAccessMode = McpAccessMode.ReadOnly;
        private static bool _lastRequireDestructiveConfirm = true;
        private static Size _lastFormSize = new Size(780, 740);

        public static int SavedPort => _lastPort;
        public static bool SavedAutoStart => _lastAutoStartOnLoad;
        public static bool SavedAutoZoom => _lastAutoZoomExtents;
        public static bool SavedIncludeCivilInStatus => _lastIncludeCivilInStatus;
        public static McpAccessMode SavedAccessMode => _lastAccessMode;
        public static bool SavedRequireDestructiveConfirm => _lastRequireDestructiveConfirm;

        // Màu hiển thị trạng thái chuẩn
        private static readonly Color ColorOk = Color.FromArgb(16, 137, 62);
        private static readonly Color ColorWarn = Color.FromArgb(180, 83, 9);
        private static readonly Color ColorError = Color.FromArgb(196, 43, 28);
        private static readonly Color ColorInfo = Color.FromArgb(0, 102, 180);
        private static readonly Color ColorReadOnlyBg = Color.FromArgb(248, 250, 252);
        private static readonly Color ColorDisabledBtnBg = Color.FromArgb(180, 180, 180);

        // Tài nguyên sở hữu riêng của Form (cần Dispose đúng vòng đời)
        private Font? _monoFont;
        private WinFormsTimer? _statusTimer;

        // Trạng thái nội bộ phiên Form
        private bool _isRestoringSettings;
        private bool _showFullToken;

        // Controls - Nhóm 1: Trạng thái
        private WinFormsLabel _lblStatusValue = null!;
        private WinFormsTextBox _txtEndpoint = null!;

        // Controls - Nhóm 2: An toàn & Quyền truy cập
        private WinFormsComboBox _cboAccessMode = null!;
        private WinFormsCheckBox _chkRequireDestructiveConfirm = null!;
        private WinFormsTextBox _txtBuildId = null!;
        private WinFormsTextBox _txtToken = null!;
        private WinFormsButton _btnToggleToken = null!;
        private WinFormsButton _btnCopyToken = null!;
        private WinFormsButton _btnRegenerateToken = null!;
        private WinFormsLabel _lblTokenFeedback = null!;
        private WinFormsLabel _lblQueueStatus = null!;

        // Controls - Nhóm 3: Cấu hình
        private NumericUpDown _numPort = null!;
        private WinFormsCheckBox _chkAutoStart = null!;
        private WinFormsCheckBox _chkAutoZoom = null!;
        private WinFormsCheckBox _chkIncludeCivil = null!;

        // Controls - Nhóm 4: Dữ liệu Civil 3D
        private WinFormsTextBox _txtCivilSummary = null!;

        // Controls - Thanh nút dưới đáy
        private WinFormsButton _btnScanCivil = null!;
        private WinFormsButton _btnStartRestart = null!;
        private WinFormsButton _btnStopBridge = null!;
        private WinFormsButton _btnClose = null!;

        public KhoiDongMcpBridgeForm()
        {
            _monoFont = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point);
            BuildLayout();
            RestoreLastSettings();
            SyncPolicyToRunningBridgeIfNeeded();
            RefreshBridgeStatusUI(refreshCivilSummary: true);

            _statusTimer = new WinFormsTimer { Interval = 1000 };
            _statusTimer.Tick += OnStatusTimerTick;
            _statusTimer.Start();
        }

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(
                this,
                "AT_Khoi_Dong_Mcp_Bridge - Cầu nối AI Antigravity MCP & Civil 3D (v4.0 P0 Hardened)",
                new Size(720, 580));

            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            FieldGroup grpStatus = BuildStatusGroup(toolTip);
            FieldGroup grpSecurity = BuildSecurityGroup(toolTip);
            FieldGroup grpConfig = BuildConfigGroup(toolTip);
            FieldGroup grpCivil = BuildCivilGroup(toolTip);
            FlowLayoutPanel buttonBar = BuildButtonBar(toolTip);

            this.CancelButton = _btnClose;
            this.FormClosing += OnFormClosing;

            FormBuilder.BuildBody(this, buttonBar, grpStatus.Box, grpSecurity.Box, grpConfig.Box, grpCivil.Box);
        }

        private FieldGroup BuildStatusGroup(ToolTip toolTip)
        {
            _lblStatusValue = FormBuilder.Label("Đang kiểm tra...", bold: true);
            _txtEndpoint = CreateReadOnlyTextBox(useMono: false);

            return new FieldGroup("1. Trạng thái kết nối MCP Server (Bridge v4.0 - P0 Hardened)", toolTip)
                .AddRow("Trạng thái Bridge:", _lblStatusValue, null, "Trạng thái hoạt động hiện tại của HTTP Bridge loopback trong tiến trình AutoCAD")
                .AddRow("Địa chỉ HTTP:", _txtEndpoint, null, "Địa chỉ lắng nghe nội bộ 127.0.0.1 và các endpoint hỗ trợ của Bridge v4.0");
        }

        private FieldGroup BuildSecurityGroup(ToolTip toolTip)
        {
            _cboAccessMode = new WinFormsComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(3, 4, 3, 4)
            };
            _cboAccessMode.Items.Add(new AccessModeItem(McpAccessMode.FullAccess, "Toàn quyền (FullAccess)"));
            _cboAccessMode.Items.Add(new AccessModeItem(McpAccessMode.SafeWrite, "Ghi an toàn - chặn xóa/LISP/Reload (SafeWrite)"));
            _cboAccessMode.Items.Add(new AccessModeItem(McpAccessMode.ReadOnly, "Chỉ đọc (ReadOnly)"));
            _cboAccessMode.SelectedIndexChanged += CboAccessMode_SelectedIndexChanged;

            _chkRequireDestructiveConfirm = FormBuilder.CheckBox(
                "Yêu cầu mã xác nhận dry-run cho thao tác xóa hàng loạt (clear)",
                isChecked: false);
            _chkRequireDestructiveConfirm.CheckedChanged += ChkRequireDestructiveConfirm_CheckedChanged;

            _txtBuildId = CreateReadOnlyTextBox(useMono: true);
            _txtToken = CreateReadOnlyTextBox(useMono: true);

            FlowLayoutPanel pnlTokenActions = BuildTokenActionPanel(toolTip);
            _lblQueueStatus = FormBuilder.Label("Đang tải trạng thái hàng đợi...", bold: true);

            return new FieldGroup("2. An toàn && Quyền truy cập (P0 Hardened)", toolTip)
                .AddRow("Chế độ quyền:", _cboAccessMode, null, "Kiểm soát mức thao tác AI được phép thực hiện trên bản vẽ AutoCAD / Civil 3D")
                .AddFullRow(_chkRequireDestructiveConfirm, "Bật để buộc thao tác xóa hàng loạt (/clear, clear_before_draw) phải qua bước xem trước dry-run và gửi mã xác nhận")
                .AddRow("Build ID:", _txtBuildId, null, "Định danh bản biên dịch DLL hiện đang nạp (dùng để kiểm chứng sau khi reload)")
                .AddRow("Pairing Token:", _txtToken, null, "Khóa xác thực Bearer cho phiên Bridge hiện hành (mặc định che bớt ký tự để bảo mật)")
                .AddFullRow(pnlTokenActions)
                .AddRow("Trạng thái hàng đợi:", _lblQueueStatus, null, "Số yêu cầu đang chờ (Queued), đang thực thi (InFlight) và sức chứa tối đa (Capacity) của Request Gate");
        }

        private FlowLayoutPanel BuildTokenActionPanel(ToolTip toolTip)
        {
            _btnToggleToken = FormBuilder.ActionButton("Hiện Token", ButtonKind.Normal, 115);
            _btnToggleToken.Margin = new Padding(0, 4, 0, 4);
            _btnToggleToken.Click += BtnToggleToken_Click;

            _btnCopyToken = FormBuilder.ActionButton("Sao chép Token", ButtonKind.Normal, 140);
            _btnCopyToken.Click += BtnCopyToken_Click;

            _btnRegenerateToken = FormBuilder.ActionButton("Đổi Token", ButtonKind.Normal, 115);
            _btnRegenerateToken.Click += BtnRegenerateToken_Click;

            _lblTokenFeedback = FormBuilder.Label(string.Empty);
            _lblTokenFeedback.ForeColor = ColorOk;
            _lblTokenFeedback.Margin = new Padding(10, 12, 3, 6);

            toolTip.SetToolTip(_btnToggleToken, "Chuyển đổi hiển thị 8 ký tự đầu (che bảo mật) hoặc toàn bộ Pairing Token");
            toolTip.SetToolTip(_btnCopyToken, "Sao chép toàn bộ Pairing Token hiện tại vào Clipboard");
            toolTip.SetToolTip(_btnRegenerateToken, "Tạo Pairing Token ngẫu nhiên mới và cập nhật ngay tệp phiên MCP");

            var panel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 2, 0, 2)
            };
            panel.Controls.Add(_btnToggleToken);
            panel.Controls.Add(_btnCopyToken);
            panel.Controls.Add(_btnRegenerateToken);
            panel.Controls.Add(_lblTokenFeedback);
            return panel;
        }

        private FieldGroup BuildConfigGroup(ToolTip toolTip)
        {
            _numPort = FormBuilder.Number(1024m, 65535m, 18888m, decimalPlaces: 0, increment: 1m);
            _numPort.ThousandsSeparator = false;
            _numPort.ValueChanged += NumPort_ValueChanged;

            _chkAutoStart = FormBuilder.CheckBox("Tự động bật MCP Bridge ngay khi nạp DLL vào AutoCAD / Civil 3D", true);
            _chkAutoStart.CheckedChanged += OnBasicOptionChanged;

            _chkAutoZoom = FormBuilder.CheckBox("Tự động Zoom Extents sau khi nhận lệnh vẽ từ AI", true);
            _chkAutoZoom.CheckedChanged += OnBasicOptionChanged;

            _chkIncludeCivil = FormBuilder.CheckBox("Tự động đính kèm thống kê đối tượng Civil 3D trong phản hồi /status", true);
            _chkIncludeCivil.CheckedChanged += OnBasicOptionChanged;

            return new FieldGroup("3. Cấu hình thông số MCP Bridge", toolTip)
                .AddRow("Cổng lắng nghe (Port):", _numPort, null, "Cổng TCP loopback 127.0.0.1 (1024 - 65535, mặc định 18888)")
                .AddFullRow(_chkAutoStart, "Tự động khởi chạy HTTP Bridge khi AutoCAD nạp Civil3D_Tools.dll")
                .AddFullRow(_chkAutoZoom, "Tự động Zoom Extents sau khi AI hoàn tất các lệnh vẽ mới")
                .AddFullRow(_chkIncludeCivil, "Đính kèm nhanh thống kê Surface / Alignment / Profile / Corridor khi truy vấn /status");
        }

        private FieldGroup BuildCivilGroup(ToolTip toolTip)
        {
            _txtCivilSummary = new WinFormsTextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = ColorReadOnlyBg,
                Font = _monoFont ?? StandardFonts.Regular,
                Margin = new Padding(3, 4, 3, 4)
            };

            return new FieldGroup("4. Dữ liệu Civil 3D trên bản vẽ hiện hành (/civil endpoint)", toolTip)
                .AddFullRow(_txtCivilSummary, 145, "Tóm tắt nhanh các đối tượng Civil 3D hiện có trên bản vẽ đang kích hoạt");
        }

        private FlowLayoutPanel BuildButtonBar(ToolTip toolTip)
        {
            _btnScanCivil = FormBuilder.ActionButton("Quét dữ liệu Civil 3D", ButtonKind.Normal, 165);
            _btnScanCivil.Click += BtnScanCivil_Click;

            _btnStartRestart = FormBuilder.ActionButton("Khởi động / Khởi động lại", ButtonKind.Primary, 195);
            _btnStartRestart.Click += BtnStartRestart_Click;

            _btnStopBridge = FormBuilder.ActionButton("Dừng Bridge", ButtonKind.Danger, 120);
            _btnStopBridge.Click += BtnStopBridge_Click;

            _btnClose = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 95);
            _btnClose.DialogResult = DialogResult.Cancel;
            _btnClose.Click += (s, e) =>
            {
                SaveCurrentSettings();
                this.Close();
            };

            toolTip.SetToolTip(_btnScanCivil, "Đọc lại thống kê đối tượng Civil 3D từ bản vẽ đang mở");
            toolTip.SetToolTip(_btnStartRestart, "Khởi động mới hoặc khởi động lại MCP Bridge theo cổng và cấu hình đã chọn");
            toolTip.SetToolTip(_btnStopBridge, "Dừng máy chủ HTTP Bridge, thu hồi hàng đợi chờ và xóa tệp phiên");
            toolTip.SetToolTip(_btnClose, "Lưu thông số và đóng cửa sổ (Bridge tiếp tục giữ nguyên trạng thái hiện tại)");

            return FormBuilder.ButtonBar(_btnScanCivil, _btnStartRestart, _btnStopBridge, _btnClose);
        }

        private WinFormsTextBox CreateReadOnlyTextBox(bool useMono)
        {
            return new WinFormsTextBox
            {
                ReadOnly = true,
                BackColor = ColorReadOnlyBg,
                Font = useMono ? (_monoFont ?? StandardFonts.Regular) : StandardFonts.Regular,
                Margin = new Padding(3, 4, 3, 4)
            };
        }

        private void OnStatusTimerTick(object? sender, EventArgs e)
        {
            try
            {
                RefreshBridgeStatusUI(refreshCivilSummary: false);
            }
            catch
            {
                // Bỏ qua lỗi thoáng qua trong chu kỳ cập nhật trạng thái UI
            }
        }

        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            _statusTimer?.Stop();
            SaveCurrentSettings();
        }

        private void NumPort_ValueChanged(object? sender, EventArgs e)
        {
            if (!_isRestoringSettings)
            {
                _lastPort = (int)_numPort.Value;
            }
            UpdateEndpointDisplay(Civil3DCsharp.AT_McpBridgeServer.IsRunning);
        }

        private void OnBasicOptionChanged(object? sender, EventArgs e)
        {
            if (_isRestoringSettings) return;
            _lastAutoStartOnLoad = _chkAutoStart.Checked;
            _lastAutoZoomExtents = _chkAutoZoom.Checked;
            _lastIncludeCivilInStatus = _chkIncludeCivil.Checked;
        }

        private void CboAccessMode_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_isRestoringSettings || _cboAccessMode.SelectedItem is not AccessModeItem item)
                return;

            try
            {
                _lastAccessMode = item.Mode;
                Civil3DCsharp.AT_McpBridgeServer.SetAccessMode(item.Mode);
                SetFeedback($"Đã chuyển chế độ quyền sang {item.Mode}.", ColorInfo);
            }
            catch (Exception ex)
            {
                SetFeedback($"Lỗi cập nhật quyền: {ex.Message}", ColorError);
            }
        }

        private void ChkRequireDestructiveConfirm_CheckedChanged(object? sender, EventArgs e)
        {
            if (_isRestoringSettings) return;

            try
            {
                bool require = _chkRequireDestructiveConfirm.Checked;
                _lastRequireDestructiveConfirm = require;
                Civil3DCsharp.AT_McpBridgeServer.SetRequireDestructiveConfirmation(require);
                SetFeedback(
                    require
                        ? "Đã bật yêu cầu mã xác nhận dry-run cho thao tác xóa."
                        : "Đã tắt yêu cầu mã xác nhận dry-run cho thao tác xóa.",
                    ColorInfo);
            }
            catch (Exception ex)
            {
                SetFeedback($"Lỗi cập nhật chính sách xác nhận: {ex.Message}", ColorError);
            }
        }

        private void BtnToggleToken_Click(object? sender, EventArgs e)
        {
            _showFullToken = !_showFullToken;
            RefreshTokenDisplay(Civil3DCsharp.AT_McpBridgeServer.IsRunning);
        }

        private void BtnCopyToken_Click(object? sender, EventArgs e)
        {
            string token = Civil3DCsharp.AT_McpBridgeServer.CurrentSessionToken ?? string.Empty;
            if (string.IsNullOrWhiteSpace(token))
            {
                SetFeedback("Chưa có Pairing Token để sao chép. Hãy khởi động Bridge trước.", ColorWarn);
                return;
            }

            try
            {
                Clipboard.SetText(token);
                SetFeedback("Đã sao chép Pairing Token vào Clipboard.", ColorOk);
            }
            catch (Exception ex)
            {
                SetFeedback("Không thể ghi Clipboard.", ColorError);
                MessageBox.Show(
                    this,
                    $"Không thể sao chép Pairing Token vào Clipboard:\n{ex.Message}",
                    "Lỗi sao chép Clipboard",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void BtnRegenerateToken_Click(object? sender, EventArgs e)
        {
            if (!Civil3DCsharp.AT_McpBridgeServer.IsRunning)
            {
                SetFeedback("Hãy khởi động Bridge trước khi đổi Pairing Token.", ColorWarn);
                return;
            }

            DialogResult confirm = MessageBox.Show(
                this,
                "Đổi Pairing Token sẽ tạo khóa phiên mới và ghi đè tệp phiên MCP hiện tại.\nBạn có muốn tiếp tục?",
                "Xác nhận đổi Pairing Token",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes)
                return;

            UseWaitCursor = true;
            try
            {
                string newToken = Civil3DCsharp.AT_McpBridgeServer.RegenerateSessionToken();
                RefreshTokenDisplay(Civil3DCsharp.AT_McpBridgeServer.IsRunning);
                SetFeedback(
                    string.IsNullOrWhiteSpace(newToken)
                        ? "Không thể tạo Pairing Token mới."
                        : "Đã tạo Pairing Token mới và cập nhật tệp phiên.",
                    string.IsNullOrWhiteSpace(newToken) ? ColorError : ColorOk);
            }
            catch (Exception ex)
            {
                SetFeedback($"Lỗi đổi Token: {ex.Message}", ColorError);
            }
            finally
            {
                UseWaitCursor = false;
            }
        }

        private void BtnScanCivil_Click(object? sender, EventArgs e)
        {
            RefreshCivilSummary();
        }

        private void BtnStartRestart_Click(object? sender, EventArgs e)
        {
            UseWaitCursor = true;
            try
            {
                SaveCurrentSettings();
                if (Civil3DCsharp.AT_McpBridgeServer.IsRunning)
                {
                    Civil3DCsharp.AT_McpBridgeServer.StopBridge();
                }

                Civil3DCsharp.AT_McpBridgeServer.EnsureStarted(_lastPort);
                SyncPolicyToRunningBridgeIfNeeded();
                _showFullToken = false;

                bool running = Civil3DCsharp.AT_McpBridgeServer.IsRunning;
                SetFeedback(
                    running
                        ? $"Đã khởi động MCP Bridge tại cổng {Civil3DCsharp.AT_McpBridgeServer.ActivePort}."
                        : $"Không thể khởi động MCP Bridge tại cổng {_lastPort} (cổng có thể đang bận).",
                    running ? ColorOk : ColorError);

                RefreshBridgeStatusUI(refreshCivilSummary: true);
            }
            catch (Exception ex)
            {
                SetFeedback($"Lỗi khởi động Bridge: {ex.Message}", ColorError);
            }
            finally
            {
                UseWaitCursor = false;
            }
        }

        private void BtnStopBridge_Click(object? sender, EventArgs e)
        {
            UseWaitCursor = true;
            try
            {
                SaveCurrentSettings();
                Civil3DCsharp.AT_McpBridgeServer.StopBridge();
                _showFullToken = false;
                SetFeedback("Đã dừng MCP Bridge và xóa tệp phiên kết nối.", ColorWarn);
                RefreshBridgeStatusUI(refreshCivilSummary: false);
            }
            catch (Exception ex)
            {
                SetFeedback($"Lỗi dừng Bridge: {ex.Message}", ColorError);
            }
            finally
            {
                UseWaitCursor = false;
            }
        }

        private void SyncPolicyToRunningBridgeIfNeeded()
        {
            if (!Civil3DCsharp.AT_McpBridgeServer.IsRunning)
                return;

            try
            {
                if (Civil3DCsharp.AT_McpBridgeServer.CurrentAccessMode != _lastAccessMode)
                {
                    Civil3DCsharp.AT_McpBridgeServer.SetAccessMode(_lastAccessMode);
                }

                if (Civil3DCsharp.AT_McpBridgeServer.RequireDestructiveConfirmation != _lastRequireDestructiveConfirm)
                {
                    Civil3DCsharp.AT_McpBridgeServer.SetRequireDestructiveConfirmation(_lastRequireDestructiveConfirm);
                }
            }
            catch (Exception ex)
            {
                SetFeedback($"Không thể đồng bộ chính sách bảo mật: {ex.Message}", ColorWarn);
            }
        }

        private void RefreshBridgeStatusUI(bool refreshCivilSummary)
        {
            if (IsDisposed || Disposing) return;

            bool running = Civil3DCsharp.AT_McpBridgeServer.IsRunning;
            string statusText = running
                ? $"ĐANG HOẠT ĐỘNG (Port {Civil3DCsharp.AT_McpBridgeServer.ActivePort} — Bridge v4.0 P0 Hardened)"
                : "ĐANG DỪNG (Bridge v4.0 P0 Hardened)";
            Color statusColor = running ? ColorOk : ColorError;
            if (running && !Civil3DCsharp.AT_McpBridgeServer.SessionFileReady)
            {
                statusText = "Đang chạy nhưng thiếu tệp phiên. Kiểm tra quyền LocalAppData, mở lại lệnh Bridge.";
                statusColor = ColorWarn;
            }

            if (_lblStatusValue.Text != statusText) _lblStatusValue.Text = statusText;
            if (_lblStatusValue.ForeColor != statusColor) _lblStatusValue.ForeColor = statusColor;

            UpdateEndpointDisplay(running);

            string buildId = Civil3DCsharp.AT_McpBridgeServer.BuildId;
            string displayBuildId = string.IsNullOrWhiteSpace(buildId) ? "(Chưa xác định)" : buildId;
            if (_txtBuildId.Text != displayBuildId) _txtBuildId.Text = displayBuildId;

            RefreshTokenDisplay(running);
            RefreshQueueDisplay(running);

            if (_btnStopBridge.Enabled != running) _btnStopBridge.Enabled = running;
            Color stopBg = running ? ColorError : ColorDisabledBtnBg;
            if (_btnStopBridge.BackColor != stopBg) _btnStopBridge.BackColor = stopBg;

            if (refreshCivilSummary)
            {
                RefreshCivilSummary();
            }
        }

        private void UpdateEndpointDisplay(bool running)
        {
            int selectedPort = (int)_numPort.Value;
            int activePort = Civil3DCsharp.AT_McpBridgeServer.ActivePort;
            string endpointText = running && selectedPort != activePort
                ? $"Đang chạy: http://127.0.0.1:{activePort}/ (Cổng mới {selectedPort} áp dụng khi Khởi động lại)"
                : $"http://127.0.0.1:{(running ? activePort : selectedPort)}/ (/health, /status, /operation, /civil, /draw, /inspect, /lisp)";

            if (_txtEndpoint.Text != endpointText)
            {
                _txtEndpoint.Text = endpointText;
            }
        }

        private void RefreshTokenDisplay(bool running)
        {
            string token = Civil3DCsharp.AT_McpBridgeServer.CurrentSessionToken ?? string.Empty;
            bool hasToken = !string.IsNullOrWhiteSpace(token);
            string displayText = !hasToken
                ? "(Bridge chưa cấp Pairing Token)"
                : (_showFullToken ? token : MaskToken(token));

            if (_txtToken.Text != displayText) _txtToken.Text = displayText;

            string toggleText = _showFullToken ? "Ẩn Token" : "Hiện Token";
            if (_btnToggleToken.Text != toggleText) _btnToggleToken.Text = toggleText;
            if (_btnToggleToken.Enabled != hasToken) _btnToggleToken.Enabled = hasToken;
            if (_btnCopyToken.Enabled != hasToken) _btnCopyToken.Enabled = hasToken;
            if (_btnRegenerateToken.Enabled != running) _btnRegenerateToken.Enabled = running;
        }

        private void RefreshQueueDisplay(bool running)
        {
            McpGateStats? stats = Civil3DCsharp.AT_McpBridgeServer.GetGateStats();
            int queued = stats?.QueuedCount ?? 0;
            int inFlight = stats?.HasInFlight == true ? 1 : 0;
            int capacity = stats?.Capacity ?? 16;

            string text;
            Color color;
            if (!running || stats == null || stats.IsStopped)
            {
                text = $"Đang dừng — Hàng chờ: {queued} / Đang chạy: {inFlight} / Sức chứa: {capacity}";
                color = ColorError;
            }
            else if (stats.HasInFlight)
            {
                string route = string.IsNullOrWhiteSpace(stats.InFlightRoute) ? string.Empty : $" [{stats.InFlightRoute}]";
                text = $"Đang xử lý{route} — Hàng chờ: {queued} / Đang chạy: 1 / Sức chứa: {capacity}";
                color = ColorWarn;
            }
            else
            {
                text = $"Sẵn sàng — Hàng chờ: {queued} / Đang chạy: 0 / Sức chứa: {capacity}";
                color = ColorOk;
            }

            if (_lblQueueStatus.Text != text) _lblQueueStatus.Text = text;
            if (_lblQueueStatus.ForeColor != color) _lblQueueStatus.ForeColor = color;
        }

        private void RefreshCivilSummary()
        {
            UseWaitCursor = true;
            try
            {
                _txtCivilSummary.Text = Civil3DCsharp.AT_McpBridgeServer.GetQuickCivilSummaryText()
                    ?? "(Không có dữ liệu Civil 3D)";
            }
            catch (Exception ex)
            {
                _txtCivilSummary.Text = $"Không thể quét dữ liệu Civil 3D: {ex.Message}";
            }
            finally
            {
                UseWaitCursor = false;
            }
        }

        private void SetFeedback(string message, Color color)
        {
            _lblTokenFeedback.ForeColor = color;
            _lblTokenFeedback.Text = message;
        }

        private static string MaskToken(string token)
        {
            string trimmed = token.Trim();
            if (trimmed.Length <= 8)
            {
                return new string('•', Math.Max(8, trimmed.Length));
            }

            int maskedLength = Math.Min(24, trimmed.Length - 8);
            return trimmed.Substring(0, 8) + new string('•', maskedLength);
        }

        private void SelectAccessMode(McpAccessMode mode)
        {
            for (int i = 0; i < _cboAccessMode.Items.Count; i++)
            {
                if (_cboAccessMode.Items[i] is AccessModeItem item && item.Mode == mode)
                {
                    _cboAccessMode.SelectedIndex = i;
                    return;
                }
            }

            if (_cboAccessMode.Items.Count > 0)
            {
                _cboAccessMode.SelectedIndex = 0;
            }
        }

        public void SaveCurrentSettings()
        {
            _lastPort = (int)_numPort.Value;
            _lastAutoStartOnLoad = _chkAutoStart.Checked;
            _lastAutoZoomExtents = _chkAutoZoom.Checked;
            _lastIncludeCivilInStatus = _chkIncludeCivil.Checked;
            if (_cboAccessMode.SelectedItem is AccessModeItem item)
            {
                _lastAccessMode = item.Mode;
            }
            _lastRequireDestructiveConfirm = _chkRequireDestructiveConfirm.Checked;
            _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
        }

        public void RestoreLastSettings()
        {
            _isRestoringSettings = true;
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);
                PersistentState.SetValueSafe(_numPort, _lastPort);
                _chkAutoStart.Checked = _lastAutoStartOnLoad;
                _chkAutoZoom.Checked = _lastAutoZoomExtents;
                _chkIncludeCivil.Checked = _lastIncludeCivilInStatus;
                SelectAccessMode(_lastAccessMode);
                _chkRequireDestructiveConfirm.Checked = _lastRequireDestructiveConfirm;
                UpdateEndpointDisplay(Civil3DCsharp.AT_McpBridgeServer.IsRunning);
            }
            finally
            {
                _isRestoringSettings = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _statusTimer != null)
            {
                _statusTimer.Stop();
                _statusTimer.Dispose();
                _statusTimer = null;
            }

            base.Dispose(disposing);

            if (disposing && _monoFont != null)
            {
                _monoFont.Dispose();
                _monoFont = null;
            }
        }
    }
}
