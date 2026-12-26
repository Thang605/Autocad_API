using Civil3D.Assistant;

if (args is ["--fixture-acp"]) { await FixtureAcp.RunAsync(); return; }

string root = Path.Combine(Path.GetTempPath(), "Civil3D-AssistantChecks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    if (args is ["--real-acp" or "--real-acp-profile", var exe])
    {
        await RealAcpChecks.Run(root, Path.GetFullPath(exe), args[0] == "--real-acp-profile");
        return;
    }
    if (args.Length == 2 && args[0] == "--real-provider")
    {
        await RealProviderChecks.Run(Path.Combine(root, "real-provider"), Path.GetFullPath(args[1]));
        return;
    }
    if (args.Contains("--voice-smoke"))
    {
        await VoiceChecks.AudioSmoke(Path.Combine(root, "voice"));
        Console.WriteLine($"RESULT: {Checks.Passed} local voice checks passed; no microphone, speaker, CAD or AI provider used.");
        return;
    }
    await AntigravityChecks.Run(root);
    await ProfileRedrawChecks.Run(root);
    await PlanChecks.Run(root);
    await ProviderChecks.Run();
    await AnthropicProviderChecks.Run();
    await VoiceRuntimeChecks.Run();
    string library = Path.Combine(root, "library");
    Directory.CreateDirectory(library);
    File.WriteAllText(Path.Combine(library, "huong-dan.md"), "# Tài liệu thử\nCao độ thiết kế Profile được kiểm tra.\n");
    File.WriteAllText(Path.Combine(root, "outside.md"), "Cao độ bí mật ngoài thư viện");
    var settings = new AssistantSettings { LibraryRoots = [library] };
    var found = new LibrarySearch(settings).Search("cao do");
    Checks.That(found["matches"]!.AsArray().Count == 1 &&
        found["matches"]![0]!["line"]!.GetValue<int>() == 2, "Vietnamese library search returns configured source and exact line");
    Checks.That(!found.ToJsonString().Contains("outside.md"), "library never searches outside configured roots");
    await McpIntegrationChecks.Run(Path.Combine(root, "integration"));
    await RuntimeChecks.Run(Path.Combine(root, "runtime"));
    if (args.Length == 1) await RuntimeChecks.Run(Path.Combine(root, "apphost & Unicode tiếng Việt"), Path.GetFullPath(args[0]));
    Console.WriteLine($"RESULT: {Checks.Passed} checks passed; no live CAD or real provider used.");
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    Environment.ExitCode = 1;
}
finally
{
    // Only our unique test directory, never user configuration or DWGs.
    Directory.Delete(root, recursive: true);
}
