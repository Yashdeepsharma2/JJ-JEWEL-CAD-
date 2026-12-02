namespace JJ.JewelCad.Contracts;

/// <summary>A bounded major/minor protocol range advertised during pipe negotiation.</summary>
public sealed class IpcProtocolVersionRange
{
    public IpcProtocolVersionRange(int minimumMajorVersion, int maximumMajorVersion, int minimumMinorVersion, int maximumMinorVersion)
    {
        if (minimumMajorVersion < 1 || maximumMajorVersion < minimumMajorVersion)
            throw new ArgumentOutOfRangeException(nameof(minimumMajorVersion));
        if (minimumMinorVersion < 0 || maximumMinorVersion < minimumMinorVersion)
            throw new ArgumentOutOfRangeException(nameof(minimumMinorVersion));

        MinimumMajorVersion = minimumMajorVersion;
        MaximumMajorVersion = maximumMajorVersion;
        MinimumMinorVersion = minimumMinorVersion;
        MaximumMinorVersion = maximumMinorVersion;
    }

    public int MinimumMajorVersion { get; }
    public int MaximumMajorVersion { get; }
    public int MinimumMinorVersion { get; }
    public int MaximumMinorVersion { get; }

    public bool Contains(int majorVersion, int minorVersion) =>
        majorVersion >= MinimumMajorVersion && majorVersion <= MaximumMajorVersion &&
        minorVersion >= MinimumMinorVersion && minorVersion <= MaximumMinorVersion;
}
