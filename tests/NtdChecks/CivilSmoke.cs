using System.Reflection;
using System.Security.Cryptography;

// Opt-in integration test: exercise the production assembly, not a mock implementation.
internal static class CivilSmoke
{
    public static async Task Run(string[] args)
    {
        if (args.Length < 6) throw new ArgumentException("--civil <plugin.dll> <input directory> <template.dwg> <output directory> TNB [TNN TCQL1 LOCAL]");
        string dll = Path.GetFullPath(args[1]);
        string template = Path.GetFullPath(args[3]);
        string root = Directory.CreateDirectory(Path.GetFullPath(args[4])).FullName;
        var plugin = Assembly.LoadFrom(dll);
        Type Get(string name) => plugin.GetType("MyFirstProject.Commands.CT.ChuyenNtd." + name, true)!;
        var settings = Get("ChuyenNtdOptions");
        var service = Get("ChuyenNtdService").GetMethod("ExecuteAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        var prepare = settings.GetMethod("Prepare", [typeof(CancellationToken)])!;
        var source = SHA256.HashData(File.ReadAllBytes(template));
        foreach (string route in args.Skip(5))
        {
            var (index, x, y, az) = route switch
            {
                "TNB" => (6, 603497.884, 1409777.813, 347.215981007437),
                "TCQL1" => (4, 605853.624, 1405509.548, 281.9495712411425),
                "TNN" => (5, 600493.239, 1407806.473, 2.37914137073),
                "LOCAL" => (6, 0d, 0d, 90d),
                _ => throw new ArgumentException(route)
            };
            string input = Path.GetFullPath(Path.Combine(args[2], $"f{index}.ntd"));
            string output = Path.Combine(root, $"{route}-{Guid.NewGuid():N}.dwg");
            var options = Activator.CreateInstance(settings, input, template, output, route, x, y, az,
                route == "LOCAL", route == "TCQL1");
            var model = prepare.Invoke(options, [CancellationToken.None]);
            var progress = new Progress<string>(s => Console.WriteLine($"{route}: {s}"));
            Console.WriteLine(await (Task<string>)service.Invoke(null, [options, model, progress, CancellationToken.None])!);
            if (!source.SequenceEqual(SHA256.HashData(File.ReadAllBytes(template))) || new FileInfo(output).Length < 1024)
                throw new InvalidDataException("Mẫu đã thay đổi hoặc DWG rỗng.");
            try { prepare.Invoke(options, [CancellationToken.None]); throw new Exception("Cho phép ghi đè"); }
            catch (TargetInvocationException ex) when (ex.InnerException is IOException) { }
            Console.WriteLine($"PASS {route}: tạo mới, đọc lại, chặn ghi đè, bảo toàn mẫu.");
        }
    }
}
