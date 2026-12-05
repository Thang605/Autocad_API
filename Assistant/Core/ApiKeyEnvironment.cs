namespace Civil3D.Assistant;

public static class ApiKeyEnvironment
{
    public static string? Read(string variable,
        Func<string, EnvironmentVariableTarget, string?>? getVariable = null)
    {
        getVariable ??= Environment.GetEnvironmentVariable;
        string? key = getVariable(variable, EnvironmentVariableTarget.Process);
        if (!string.IsNullOrWhiteSpace(key)) return key;
        // A CAD process opened before a User variable was set has an older environment.
        return OperatingSystem.IsWindows()
            ? getVariable(variable, EnvironmentVariableTarget.User)
            : null;
    }
}
