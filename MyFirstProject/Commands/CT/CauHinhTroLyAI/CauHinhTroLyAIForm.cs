using System.Windows.Forms;
namespace MyFirstProject.Commands.CT.CauHinhTroLyAI;

public partial class CauHinhTroLyAIForm : Form
{
    private readonly ToolTip _tips;
    public CauHinhTroLyAIOptions Options { get; private set; } = new();

    public CauHinhTroLyAIForm()
    {
        _tips = Shared.UI.FormBuilder.CreateToolTip(this);
        BuildLayout();
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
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
        if (disposing) _tips.Dispose();
        base.Dispose(disposing);
    }
}
