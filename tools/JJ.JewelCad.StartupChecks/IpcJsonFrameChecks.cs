using System.Text;
using System.Text.Json;
using JJ.JewelCad.Ipc;

internal static class IpcJsonFrameChecks
{
    public static void Run()
    {
        var accepted = new[]
        {
            "{}", "{\"payload\":{\"x\":1},\"result\":{\"x\":2}}",
            "{\"items\":[{\"id\":1},{\"id\":2}],\"label\":\"gem\"}"
        };
        foreach (var json in accepted) IpcJsonFrameValidator.Validate(Encoding.UTF8.GetBytes(json));
        var refused = new[]
        {
            "null", "[]", "42", "\"text\"", "",
            "{\"operation\":1,\"operation\":2}",
            "{\"Operation\":1,\"operation\":2}",
            "{\"oper\\u0061tion\":1,\"operation\":2}",
            "{\"payload\":{\"target\":1,\"TARGET\":2}}",
            "{\"items\":[{\"id\":1,\"Id\":2}]}",
            "{\"x\":1,}", "{/*comment*/\"x\":1}", "{}{}", "{",
            new string('[', 33) + "0" + new string(']', 33)
        };
        foreach (var json in refused)
        {
            try { IpcJsonFrameValidator.Validate(Encoding.UTF8.GetBytes(json)); }
            catch (JsonException) { continue; }
            throw new InvalidOperationException("Ambiguous or malformed IPC JSON was accepted.");
        }
        try
        {
            IpcJsonFrameValidator.Validate(new byte[] { 123, 34, 120, 34, 58, 34, 0xFF, 34, 125 });
            throw new InvalidOperationException("Invalid UTF-8 was accepted.");
        }
        catch (JsonException) { }
        // Rejection must not poison subsequent independent frames.
        IpcJsonFrameValidator.Validate(Encoding.UTF8.GetBytes("{\"ok\":true}"));
        Console.WriteLine("PASS: IPC JSON object/duplicate/case/escape/nesting/UTF-8 boundaries and recovery.");
    }
}
