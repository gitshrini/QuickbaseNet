using System.Text.Json.Serialization;

namespace QuickbaseNet;

/// <summary>Value of a file attachment field.</summary>
public sealed class FileAttachment
{
    /// <summary>API path of the latest version, such as <c>/files/bqx7xre7m/12/8/3</c>.</summary>
    public string? Url { get; init; }

    /// <summary>Stored versions, oldest first.</summary>
    public IReadOnlyList<FileVersion> Versions { get; init; } = [];

    /// <summary>Newest version.</summary>
    [JsonIgnore]
    public FileVersion? Latest => Versions.OrderBy(static version => version.VersionNumber).LastOrDefault();
}

/// <summary>One stored version of a file attachment.</summary>
public sealed class FileVersion
{
    /// <summary>Version number, starting at 1.</summary>
    public int VersionNumber { get; init; }

    /// <summary>File name.</summary>
    public string FileName { get; init; } = "";

    /// <summary>Upload time.</summary>
    public DateTimeOffset? Uploaded { get; init; }

    /// <summary>Uploader.</summary>
    public FileCreator? Creator { get; init; }
}

/// <summary>User who uploaded a file version.</summary>
public sealed class FileCreator
{
    /// <summary>Quickbase user ID.</summary>
    public string? Id { get; init; }

    /// <summary>Full name.</summary>
    public string? Name { get; init; }

    /// <summary>Email address.</summary>
    public string? Email { get; init; }

    /// <summary>User name, if different from the email address.</summary>
    public string? UserName { get; init; }
}

/// <summary>A downloaded file.</summary>
/// <param name="FileName">Name from <c>Content-Disposition</c>, if any.</param>
/// <param name="Content">File contents.</param>
public sealed record FileDownload(string? FileName, byte[] Content);
