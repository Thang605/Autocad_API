namespace MyFirstProject.Commands.AT.VeDuongDoc;

internal sealed partial class VeDuongDocForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
