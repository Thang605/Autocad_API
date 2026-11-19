using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = Path.GetFullPath(args[0]);
var output = Path.Combine(root, "docs", "reviews");
Directory.CreateDirectory(output);
var git = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false };
foreach (var arg in new[] { "-c", "core.quotepath=false", "diff", "--name-only", "2f9a0c8" }) git.ArgumentList.Add(arg);
using var proc = Process.Start(git)!;
var changed = new HashSet<string>(proc.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(s => s.TrimEnd('\r')), StringComparer.OrdinalIgnoreCase);
proc.WaitForExit();
if (proc.ExitCode != 0) throw new Exception("git diff failed");
var commands = new List<CommandRecord>();
var files = new List<FileRecord>();
var methods = new List<MethodRecord>();
var syntaxErrors = new List<object>();
foreach (var project in new[] { "MyFirstProject", "CAD_Reloader", "NetReload" })
foreach (var path in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
{
    if (path.Split(Path.DirectorySeparatorChar).Any(s => s is "bin" or "obj")) continue;
    var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
    var source = File.ReadAllText(path);
    var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: new[] { "DEBUG", "TRACE", "NET", "NET10_0", "WINDOWS" }), path);
    var unit = tree.GetRoot();
    var isChanged = changed.Contains(relative) || relative.StartsWith("MyFirstProject/Commands/CTS/DichChuyenCoc/");
    files.Add(new(relative, tree.GetText().Lines.Count, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), isChanged));
    foreach (var error in tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
        syntaxErrors.Add(new { File = relative, Line = error.Location.GetLineSpan().StartLinePosition.Line + 1, Message = error.ToString() });
    foreach (var method in unit.DescendantNodes().OfType<MethodDeclarationSyntax>())
    {
        var location = method.GetLocation().GetLineSpan();
        var line = location.StartLinePosition.Line + 1;
        var lines = location.EndLinePosition.Line - location.StartLinePosition.Line + 1;
        var type = string.Join(".", method.Ancestors().OfType<TypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.ValueText));
        methods.Add(new(relative, line, lines, type, method.Identifier.ValueText, isChanged));
        var attrs = method.AttributeLists.SelectMany(l => l.Attributes).Where(a => a.Name.ToString().EndsWith("CommandMethod") || a.Name.ToString().EndsWith("CommandMethodAttribute")).ToArray();
        foreach (var attr in attrs)
        {
            var literals = attr.ArgumentList?.Arguments.Select(a => a.Expression).OfType<LiteralExpressionSyntax>().Where(e => e.IsKind(SyntaxKind.StringLiteralExpression)).Select(e => e.Token.ValueText).ToArray() ?? Array.Empty<string>();
            var name = literals.Length >= 2 ? literals[1] : literals.FirstOrDefault() ?? "<nonliteral>";
            var text = method.ToString();
            commands.Add(new(name, relative, attr.GetLocation().GetLineSpan().StartLinePosition.Line + 1, type, method.Identifier.ValueText, line, lines, isChanged, attrs.Length,
                Regex.IsMatch(name, @"^(AT|CT|CTA|CTC|CTP|CTS|CTT)_[A-Z0-9][A-Za-z0-9]*(?:_[A-Z0-9][A-Za-z0-9]*)*$"),
                method.DescendantNodes().OfType<CatchClauseSyntax>().Any(), text.Contains("CommandGuard.Run"), text.Contains("ShowModalDialog"), text.Contains("ShowModelessDialog")));
        }
    }
}
commands = commands.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
var duplicates = commands.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => new { Name = g.Key, Locations = g.Select(c => new { c.File, c.Line }).ToArray() }).ToArray();
var options = new JsonSerializerOptions { WriteIndented = true };
File.WriteAllText(Path.Combine(output, "COMMAND_INVENTORY.json"), JsonSerializer.Serialize(commands, options));
var csv = new StringBuilder("Name,File,Line,Type,Method,EntryLines,Changed,AttributeCount,StandardName,EntryCatch,CommandGuard,DirectModal,DirectModeless\n");
string Q(object value) => "\"" + value.ToString()!.Replace("\"", "\"\"") + "\"";
foreach (var c in commands) csv.AppendLine(string.Join(",", new object[] { c.Name, c.File, c.Line, c.Type, c.Method, c.EntryLines, c.Changed, c.AttributeCount, c.StandardName, c.EntryCatch, c.CommandGuard, c.DirectModal, c.DirectModeless }.Select(Q)));
File.WriteAllText(Path.Combine(output, "COMMAND_INVENTORY.csv"), csv.ToString(), new UTF8Encoding(true));
File.WriteAllText(Path.Combine(output, "STATIC_AUDIT.json"), JsonSerializer.Serialize(new { Files = files.OrderBy(f => f.File), LargeMethods = methods.Where(m => m.Lines > 120).OrderByDescending(m => m.Lines), Duplicates = duplicates, SyntaxErrors = syntaxErrors }, options));
Console.WriteLine(JsonSerializer.Serialize(new {
    SourceFiles = files.Count, Commands = commands.Count, UniqueCommands = commands.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
    ChangedCommands = commands.Where(c => c.Changed).Select(c => new { c.Name, c.File, c.Line, c.EntryLines, c.EntryCatch, c.CommandGuard }).ToArray(),
    Duplicates = duplicates, SyntaxErrors = syntaxErrors.Count, FilesOver800 = files.Count(f => f.Lines > 800), MethodsOver120 = methods.Count(m => m.Lines > 120),
    NonstandardNames = commands.Where(c => !c.StandardName).Select(c => c.Name).ToArray()
}, options));

if (args.Length > 1)
{
    var before = CollectMethods(args[1]);
    var after = CollectMethods(root);
    var changes = after.Where(p => !before.TryGetValue(p.Key, out var old) || old.Tokens != p.Value.Tokens)
        .Select(p => new { Key = p.Key, p.Value.File, p.Value.Line, p.Value.Lines, Kind = before.ContainsKey(p.Key) ? "changed" : "added" }).ToArray();
    File.WriteAllText(Path.Combine(output, "CHANGED_METHODS.json"), JsonSerializer.Serialize(new { Baseline = "2f9a0c8", Method = "Compare method/constructor body tokens ignoring whitespace and comments; matching namespace, type, method and parameter declarations. Not semantic equivalence or runtime coverage.", ChangedOrAdded = changes, Removed = before.Keys.Except(after.Keys).ToArray() }, options));
    Console.WriteLine($"Changed/added method bodies: {changes.Length}; removed: {before.Keys.Except(after.Keys).Count()}");
}

if (args.Length > 1)
{
    var results = new List<object>();
    foreach (var sourceRoot in new[] { args[1], root })
    {
        var path = Path.Combine(sourceRoot, "MyFirstProject", "Acad Tool", "BimPresetManager.cs");
        var unit = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot();
        var extracted = string.Join("\n", unit.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.ValueText is "LoadPresets" or "SavePresets").Select(m => m.ToString()));
        var sandbox = Path.Combine(Path.GetTempPath(), "codex-bim-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        var program = "using System; using System.IO; using System.Linq; using System.Collections.Generic; using System.Text.Json; " +
            "public class BimStandardPreset { public string MaterialName {get;set;} = \"\"; public string GroupName {get;set;} = \"\"; } " +
            "public static class CapNhatMauLayerForm { public static List<BimStandardPreset> GetDefaultPresets() => new() {new() {MaterialName = \"DEFAULT_SENTINEL\"}}; } " +
            "public static class Probe { static readonly string SettingsDirectory = " + JsonSerializer.Serialize(sandbox) + "; " +
            "static readonly string PresetsFilePath = Path.Combine(SettingsDirectory, \"BimStandardPresets.json\"); " +
            "static readonly JsonSerializerOptions JsonOptions = new() {WriteIndented=true, PropertyNameCaseInsensitive=true}; " + extracted +
            "public static string Run() { var fixture = new List<BimStandardPreset> { new() {MaterialName=\"Tường chắn tùy chỉnh\", GroupName=\"CUSTOM\"}, new() {MaterialName=\"Đất đắp K90\", GroupName=\"CUSTOM\"} }; SavePresets(fixture); var before=File.ReadAllText(PresetsFilePath); var loaded=LoadPresets(); return JsonSerializer.Serialize(new {Preserved=before==File.ReadAllText(PresetsFilePath), Loaded=loaded.Select(p=>p.MaterialName).ToArray()}); } }";
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create("Probe" + Guid.NewGuid().ToString("N"), new[] {CSharpSyntaxTree.ParseText(program)}, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream);
        if (!emitted.Success) throw new Exception(string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(stream.ToArray());
        var result = (string)assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, null)!;
        results.Add(new { Version = sourceRoot == root ? "reviewed" : "baseline", Sandbox = sandbox, Result = JsonSerializer.Deserialize<JsonElement>(result) });
    }
    File.WriteAllText(Path.Combine(output, "BIM_PRESET_REPRO.json"), JsonSerializer.Serialize(new { Method = "Executed original LoadPresets and SavePresets methods extracted by Roslyn. Only storage directory and default-list provider replaced with isolated fixtures. Actual APPDATA not accessed. Expected: reopening preserves a valid saved custom preset list.", Results = results }, options));
    Console.WriteLine("BIM probe saved.");
}

{
    var path = Path.Combine(root, "MyFirstProject", "Civil Tool 2", "13.AT_ExportKmlCustom_Helpers.cs");
    var method = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "BuildWgsCoordString").ToString();
    var program = "using System; using System.Linq; using System.Collections.Generic; using System.Globalization; using System.Text.Json; " +
        "public record struct Point3d(double X, double Y, double Z); public class MgCoordinateSystemTransform {} public class MgGeometryFactory {} " +
        "public static class KmlProbe { static Point3d? TransformPoint(Point3d p, MgCoordinateSystemTransform t, MgGeometryFactory g) => p; " + method +
        "public static string Run() { var saved=CultureInfo.CurrentCulture; try { var rows=new List<object>(); foreach(var locale in new[] {\"en-US\",\"vi-VN\",\"de-DE\"}) { CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(locale); var value=BuildWgsCoordString(new[]{new Point3d(105.5,21.25,10.125),new Point3d(105.75,21.5,20.25)},new(),new())!; rows.Add(new {Locale=locale,Output=value, ValidThreeComponentTuples=value.Split(' ').All(p=>p.Split(',').Length==3)}); } return JsonSerializer.Serialize(rows); } finally {CultureInfo.CurrentCulture=saved;} } }";
    var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
    var compilation = CSharpCompilation.Create("KmlProbe" + Guid.NewGuid().ToString("N"), new[] {CSharpSyntaxTree.ParseText(program)}, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    using var stream = new MemoryStream();
    var emitted = compilation.Emit(stream);
    if (!emitted.Success) throw new Exception(string.Join("\n", emitted.Diagnostics));
    var result = (string)System.Reflection.Assembly.Load(stream.ToArray()).GetType("KmlProbe")!.GetMethod("Run")!.Invoke(null,null)!;
    File.WriteAllText(Path.Combine(output, "KML_LOCALE_REPRO.json"), JsonSerializer.Serialize(new {Method="Executed original BuildWgsCoordString extracted by Roslyn. Point3d is a value stub; TransformPoint returns pre-transformed WGS84 input. Does not test Autodesk coordinate engine. Expected exactly longitude,latitude,altitude per tuple regardless of locale.",Results=JsonSerializer.Deserialize<JsonElement>(result)}, options));
}

static Dictionary<string, (string File, int Line, int Lines, string Tokens)> CollectMethods(string sourceRoot)
{
    var result = new Dictionary<string, (string File, int Line, int Lines, string Tokens)>();
    foreach (var project in new[] { "MyFirstProject", "CAD_Reloader", "NetReload" })
    foreach (var path in Directory.EnumerateFiles(Path.Combine(sourceRoot, project), "*.cs", SearchOption.AllDirectories))
    {
        if (path.Split(Path.DirectorySeparatorChar).Any(s => s is "bin" or "obj")) continue;
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path));
        foreach (var method in tree.GetRoot().DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
        {
            var ns = string.Join(".", method.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()));
            var type = string.Join(".", method.Ancestors().OfType<TypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.ValueText));
            var name = method is MethodDeclarationSyntax m ? m.Identifier.ValueText : method is ConstructorDeclarationSyntax c ? c.Identifier.ValueText : method.Kind().ToString();
            var key = ns + "." + type + "." + name + method.ParameterList.WithoutTrivia().ToString();
            var body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
            var tokens = body == null ? "" : string.Join("|", body.DescendantTokens().Select(t => t.Kind() + ":" + t.Text));
            var span = method.GetLocation().GetLineSpan();
            result[key] = (Path.GetRelativePath(sourceRoot, path).Replace('\\', '/'), span.StartLinePosition.Line + 1, span.EndLinePosition.Line - span.StartLinePosition.Line + 1, tokens);
        }
    }
    return result;
}

record CommandRecord(string Name, string File, int Line, string Type, string Method, int EntryLine, int EntryLines, bool Changed, int AttributeCount, bool StandardName, bool EntryCatch, bool CommandGuard, bool DirectModal, bool DirectModeless);
record FileRecord(string File, int Lines, string SHA256, bool Changed);
record MethodRecord(string File, int Line, int Lines, string Type, string Name, bool Changed);
