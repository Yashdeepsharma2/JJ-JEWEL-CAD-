using JJ.JewelCad.Contracts;

internal static class IpcContractChecks
{
    public static void Run()
    {
        foreach (var length in new[] { 1, 255, 256, 65535, 1048576 })
        {
            var prefix = IpcFrameCodec.CreateLengthPrefix(length);
            if (IpcFrameCodec.ReadLengthPrefix(prefix, 1048576) != length)
                throw new InvalidOperationException("IPC frame boundary did not round-trip.");
        }
        foreach (var prefix in new[]
        {
            new byte[4], new byte[] { 0x80, 0, 0, 0 }, new byte[] { 0, 0x10, 0, 1 },
            new byte[3], new byte[5]
        })
        {
            try { _ = IpcFrameCodec.ReadLengthPrefix(prefix, 1048576); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Invalid frame prefix accepted.");
        }
        var envelope = new IpcEnvelope<string>("request", "correlation", "inspect", "revision",
            DateTimeOffset.UtcNow.AddSeconds(10), "payload");
        if (envelope.Validate() is not null) throw new InvalidOperationException("Valid envelope refused.");
        foreach (var bad in new[] { "", " ", "target\n", new string('a', 161) })
        {
            envelope.DocumentRevision = bad;
            if (envelope.Validate() is null) throw new InvalidOperationException("Bad revision field accepted.");
        }
        envelope.DocumentRevision = "revision";
        envelope.Deadline = default;
        if (envelope.Validate() is null) throw new InvalidOperationException("Missing deadline accepted.");
        Console.WriteLine("PASS: production IPC frame codec boundaries and envelope field validation.");
    }
}
