namespace GhostBus.Web;

/// <summary>What changes when the application is open to everyone on the internet.</summary>
public sealed record HostingOptions
{
    public const string Section = "Hosting";

    /// <summary>
    /// The header in which the host's proxy gives each visitor's address. Without it, everyone behind a proxy
    /// would share one limit. Set it only when the proxy always writes this header, because it is trusted.
    /// </summary>
    public string? VisitorAddressHeader { get; init; }

    /// <summary>Plays the recording even when there is a key, so a public copy never uses it.</summary>
    public bool RecordingOnly { get; init; }
}
