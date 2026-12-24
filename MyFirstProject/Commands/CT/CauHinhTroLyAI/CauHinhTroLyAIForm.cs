using System.Threading;
using System.Windows.Forms;
using Civil3D.Assistant;

namespace MyFirstProject.Commands.CT.CauHinhTroLyAI;

public partial class CauHinhTroLyAIForm : Form
{
    private readonly ToolTip _tips;
    private CancellationTokenSource? _loginCheck;
    private bool UsesAntigravity => _provider.SelectedIndex == AntigravityIndex;
    public CauHinhTroLyAIOptions Options { get; private set; } = new();

    public CauHinhTroLyAIForm()
    {
        _tips = Shared.UI.FormBuilder.CreateToolTip(this);
        BuildLayout();
        RestoreLastSettings();
        FormClosing += (_, _) => { CancelLoginCheck(); SaveCurrentSettings(); };
    }

    private void UpdateProviderControls()
    {
        CancelLoginCheck();
        bool cli = UsesAntigravity;
        // Chỉ khóa các ô API, giữ nguyên nội dung khi chuyển giao thức.
        _endpoint.Enabled = _model.Enabled = _keyVariable.Enabled = _reasoning.Enabled = !cli;
        _loginActions.Visible = _loginStatus.Visible = cli;
        _loginActions.Enabled = cli;
        _loginStatus.Text = cli ? "Dùng phiên Google của Antigravity CLI. Không cần nhập API key." : "";
    }

    private void LoginGoogle(object? sender, EventArgs e)
    {
        if (!UsesAntigravity || _loginCheck != null) return;
        try
        {
            AntigravityCli.Login(_keyVariable.Text.Trim());
            _loginStatus.Text = "Hoàn tất đăng nhập Google rồi bấm Kiểm tra đăng nhập.";
        }
        catch (Exception ex) { _loginStatus.Text = LoginError(ex); }
    }

    private async void CheckLoginAsync(object? sender, EventArgs e)
    {
        if (!UsesAntigravity || _loginCheck != null) return;
        using var check = new CancellationTokenSource();
        _loginCheck = check;
        _loginActions.Enabled = false;
        _loginStatus.Text = "Đang kiểm tra đăng nhập…";
        string message;
        try
        {
            bool loggedIn = await AntigravityCli.IsLoggedInAsync(check.Token, _keyVariable.Text.Trim());
            message = loggedIn ? "Đã đăng nhập Google trong Antigravity CLI."
                : "Chưa đăng nhập. Bấm Đăng nhập Google rồi kiểm tra lại.";
        }
        catch (OperationCanceledException) { message = "Đã hết thời gian kiểm tra đăng nhập. Vui lòng thử lại."; }
        catch (Exception ex) { message = LoginError(ex); }

        // Không cập nhật kết quả cũ khi đã đổi giao thức hoặc đóng cửa sổ.
        if (_loginCheck != check || IsDisposed || Disposing) return;
        _loginCheck = null;
        _loginActions.Enabled = true;
        _loginStatus.Text = message;
    }

    private static string LoginError(Exception ex) => ex switch
    {
        InvalidOperationException or System.IO.FileNotFoundException => ex.Message,
        TimeoutException => "Đã hết thời gian kiểm tra đăng nhập. Vui lòng thử lại.",
        _ => "Không thể chạy Antigravity CLI. Kiểm tra cài đặt rồi thử lại."
    };

    private void CancelLoginCheck()
    {
        var check = _loginCheck;
        _loginCheck = null;
        check?.Cancel();
    }

    private void Save(object? sender, EventArgs e)
    {
        try
        {
            Options = ReadOptionsFromControls();
            Options.Settings.Validate(requireProvider: false);
            Options.Settings.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (System.Exception ex) { MessageBox.Show(this, ex.Message, "Cấu hình chưa hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelLoginCheck();
            _tips.Dispose();
        }
        base.Dispose(disposing);
    }
}
