namespace MyFirstProject.Commands.AT.VeNgatDoan;

internal sealed partial class VeNgatDoanForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
