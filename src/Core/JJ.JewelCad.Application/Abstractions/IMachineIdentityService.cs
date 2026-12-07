namespace JJ.JewelCad.Application.Abstractions;

/// <summary>Automatically collected, hashed identifiers. Not TPM attestation.</summary>
public interface IMachineIdentityService
{
    public Task<MachineIdentitySnapshot> ReadAsync(CancellationToken cancellationToken);
}

public sealed class MachineIdentitySnapshot
{
    public MachineIdentitySnapshot(string machineId, IReadOnlyDictionary<string, string> fingerprints)
    {
        MachineId = machineId;
        Fingerprints = fingerprints;
    }

    public string MachineId { get; }
    public IReadOnlyDictionary<string, string> Fingerprints { get; }
}
