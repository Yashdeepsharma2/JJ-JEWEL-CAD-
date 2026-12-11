using JJ.JewelCad.Presentation;

internal static class SingleInstanceChecks
{
    public static void Run()
    {
        var directory = Path.Combine(Path.GetTempPath(), "JJ-Instance-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "customer.instance");
        try
        {
            using (var first = SingleInstanceLease.TryAcquire(path) ?? throw new InvalidOperationException("First instance refused."))
            {
                using var duplicate = SingleInstanceLease.TryAcquire(path);
                if (duplicate is not null) throw new InvalidOperationException("Second instance acquired a held lease.");
            }
            using var reopened = SingleInstanceLease.TryAcquire(path);
            if (reopened is null) throw new InvalidOperationException("Stale lease file blocked restart after handle release.");
        }
        finally { Directory.Delete(directory, true); }
        Console.WriteLine("PASS: exclusive instance lease, duplicate refusal and stale-file restart. GUI/crash QA remains separate.");
    }
}
