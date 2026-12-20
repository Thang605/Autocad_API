using System.Reflection;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
var checks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["project"] = "ProjectChecks", ["batch"] = "BatchChecks", ["curves"] = "CurveChecks",
    ["audit"] = "AuditChecks", ["clearance"] = "ClearanceChecks", ["shortcuts"] = "ShortcutChecks",
    ["assembly"] = "AssemblyChecks", ["packages"] = "PackageChecks"
};
if (args.Length > 1 || (args.Length == 1 && !checks.ContainsKey(args[0])))
{
    Console.Error.WriteLine("Nhóm kiểm thử: " + string.Join(", ", checks.Keys));
    return 2;
}
var failed = 0;
foreach (var (key, typeName) in checks)
{
    if (args.Length == 1 && !key.Equals(args[0], StringComparison.OrdinalIgnoreCase)) continue;
    try
    {
        var type = Assembly.GetExecutingAssembly().GetTypes().Single(t => t.Name == typeName);
        var run = type.GetMethod("Run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, Type.EmptyTypes);
        if (run == null || run.ReturnType != typeof(void)) throw new MissingMethodException(typeName, "static void Run()");
        run.Invoke(null, null);
        Console.WriteLine($"PASS: {key}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.Error.WriteLine($"FAIL: {key} - {ex.GetBaseException()}");
    }
}
return failed == 0 ? 0 : 1;
