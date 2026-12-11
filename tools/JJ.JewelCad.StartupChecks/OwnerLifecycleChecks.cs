using JJ.JewelCad.Licensing;
using JJ.JewelCad.Security.Windows;

internal static class OwnerLifecycleChecks
{
    public static void Run()
    {
        var now = DateTimeOffset.UtcNow;
        using var gate = new OwnerSessionGate();
        Fail(() => gate.Capture(now, true));
        var login = gate.Capture(now, false);
        gate.Unlock(login, new string('a', 64), now.AddMinutes(15), now);
        var request = gate.Capture(now, true);
        gate.Check(request, now.AddMinutes(1), true);
        gate.Lock();
        if (!request.Cancellation.IsCancellationRequested || gate.Token is not null) throw new Exception("Lock did not clear/cancel Owner session.");
        Fail(() => gate.Check(request, now, true));
        Fail(() => gate.Unlock(login, new string('b', 64), now.AddMinutes(15), now));
        var next = gate.Capture(now, false);
        gate.Unlock(next, new string('b', 64), now.AddMinutes(15), now);
        var expiring = gate.Capture(now, true);
        Fail(() => gate.Check(expiring, now.AddMinutes(16), true));
        if (gate.Token is not null) throw new Exception("Expired Owner session retained.");
        var invalid = gate.Capture(now, false);
        Fail(() => gate.Unlock(invalid, "invalid", now.AddMinutes(15), now));
        Fail(() => gate.Unlock(invalid, new string('a', 64), now.AddDays(1), now));
        foreach (var kind in new[] { "windows", "system", "board" })
        {
            foreach (var placeholder in new string?[] { null, "", "---", "0000-0000", "FFFF-FFFF", "UNKNOWN", "System Serial Number", "To be filled by OEM", "DEFAULT STRING", "not applicable", "ABC\n123" })
                if (MachineFingerprintInput.Hash(kind, placeholder) is not null) throw new Exception("Placeholder hardware accepted.");
            var a = MachineFingerprintInput.Hash(kind, "  synthetic-fixture-42  ");
            var b = MachineFingerprintInput.Hash(kind, "SYNTHETIC-FIXTURE-42");
            var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("JJ-JEWEL:v3:" + kind + ":SYNTHETIC-FIXTURE-42")));
            if (a != b || a != expected || a?.Length != 64) throw new Exception("Hardware normalization broke v3 bindings.");
        }
        if (MachineFingerprintInput.Hash("windows", "synthetic-42") == MachineFingerprintInput.Hash("board", "synthetic-42")) throw new Exception("Hardware hash namespaces collide.");
    }
    private static void Fail(Action operation)
    {
        try { operation(); } catch (Exception e) when (e is InvalidOperationException or OperationCanceledException) { return; }
        throw new Exception("Stale/invalid Owner session accepted.");
    }
}
