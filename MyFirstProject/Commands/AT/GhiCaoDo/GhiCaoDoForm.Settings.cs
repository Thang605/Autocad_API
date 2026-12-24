namespace MyFirstProject.Commands.AT.GhiCaoDo;

internal sealed partial class GhiCaoDoForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
