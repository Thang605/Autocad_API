using Civil3D.Assistant;
using System.Text.Json.Nodes;

internal static class PlanChecks
{
    public static async Task Run(string folder)
    {
        var bridge = new FakeBridge();
        var plans = new ProfilePlans(bridge, Path.Combine(folder, "normal"));
        var plan = await plans.PrepareAsync("doc-A", "AB", 2.5, 50, 150, default);
        Checks.That(bridge.Writes == 0 && plan["changes"]!.AsArray().Count == 1, "preview changes only selected station range without writing");
        await Checks.Throws(() => plans.ApplyAsync(plan.Text("plan_id"), false, default), "no write without explicit approval");
        var result = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(result.Text("status") == "verified" && result.Number("verified_pvi_count") == 3, "readback verifies changed and unchanged PVI");
        Checks.That(result["undo_recorded"]!.GetValue<bool>(), "Undo reported from actual bridge response");
        await Checks.Throws(() => plans.ApplyAsync(plan.Text("plan_id"), true, default), "plan cannot be replayed");
        Checks.That(bridge.Writes == 1, "only one mutation dispatched");
        Checks.That(plans.Recent()[0]!["status"]!.GetValue<string>() == "verified", "verified operation history survives a lost UI response");

        plan = await plans.PrepareAsync("doc-A", "AB", 1, null, null, default);
        bridge.Revision++;
        result = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(result.Text("error_code") == "stale_revision", "concurrent drawing edits reject plan");

        bridge = new FakeBridge { ThrowAfterCommit = true };
        string recoveryFolder = Path.Combine(folder, "recovery");
        plans = new ProfilePlans(bridge, recoveryFolder);
        plan = await plans.PrepareAsync("doc-A", "AB", 1, null, null, default);
        result = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(result.Text("status") == "verified" && bridge.Writes == 1 && bridge.Reconciles == 1, "lost commit response reconciles journal without retry");

        bridge = new FakeBridge { ThrowAfterCommit = true, Unknown = true };
        recoveryFolder = Path.Combine(folder, "unknown");
        plans = new ProfilePlans(bridge, recoveryFolder);
        plan = await plans.PrepareAsync("doc-A", "AB", 1, null, null, default);
        result = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(result.Text("status") == "unknown_commit", "running journal remains uncertain");
        plans = new ProfilePlans(bridge, recoveryFolder);
        Checks.That(plans.Pending().Count == 1, "pending operation survives host restart");
        plan = await plans.PrepareAsync("doc-A", "AB", 1, null, null, default);
        await Checks.Throws(() => plans.ApplyAsync(plan.Text("plan_id"), true, default), "unresolved operation blocks subsequent writes");
        bridge.Unknown = false;
        result = await plans.ReconcileAsync(result.Text("operation_id"), default);
        Checks.That(result.Text("status") == "verified" && bridge.Writes == 1, "restart reconciliation reads without repeating write");

        bridge = new FakeBridge { TamperReadback = true };
        plans = new ProfilePlans(bridge, Path.Combine(folder, "tamper"));
        plan = await plans.PrepareAsync("doc-A", "AB", 1, 50, 150, default);
        result = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(result.Text("status") == "verification_failed", "unexpected modification of an out-of-range PVI fails verification");

        plans = new ProfilePlans(new FakeBridge(), Path.Combine(folder, "validation"));
        await Checks.Throws(() => plans.PrepareAsync("doc-A", "AB", double.NaN, null, null, default), "NaN delta rejected");
        await Checks.Throws(() => plans.PrepareAsync("doc-A", "AB", 1, 300, 400, default), "empty range rejected");
        bridge = new FakeBridge(); plans = new ProfilePlans(bridge, Path.Combine(folder, "session"));
        plan = await plans.PrepareAsync("doc-A", "AB", 1, null, null, default);
        bridge.Session = new BridgeSession { Pid = 124, BuildId = "new" };
        await Checks.Throws(() => plans.ApplyAsync(plan.Text("plan_id"), true, default), "changed CAD session rejects old plan");
        Checks.That(bridge.Writes == 0, "session mismatch never sends mutation");

        bridge = new FakeBridge(); plans = new ProfilePlans(bridge, Path.Combine(folder, "cancel"));
        plan = await plans.PrepareAsync("doc-A", "AB", 1, null, null, default);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Checks.Throws(() => plans.ApplyAsync(plan.Text("plan_id"), true, cancelled.Token), "cancel before dispatch aborts safely");
        Checks.That(bridge.Writes == 0 && plans.Pending().Count == 0, "pre-dispatch cancellation leaves no mutation or unknown journal");

        bridge = new FakeBridge(); bridge.Profile["is_reference"] = true;
        plans = new ProfilePlans(bridge, Path.Combine(folder, "reference"));
        await Checks.Throws(() => plans.PrepareAsync("doc-A", "AB", 1, null, null, default), "Data Reference profile cannot be planned for mutation");
    }
}
