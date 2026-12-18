using System.Text.Json.Serialization;

namespace QuickbaseNet;

/// <summary>The value of a file attachment field as queries and reports return it.</summary>
public sealed class FileAttachment
{
    /// <summary>Path of the latest version relative to the API root, such as <c>/files/bqx7xre7m/12/8/3</c>.</summary>
    public string? Url { get; init; }

    /// <summary>Every stored version, oldest first.</summary>
    public IReadOnlyList<FileVersion> Versions { get; init; } = [];

    /// <summary>The newest version, or null when the field holds no file.</summary>
    [JsonIgnore]
    public FileVersion? Latest => Versions.OrderBy(static version => version.VersionNumber).LastOrDefault();
}

/// <summary>One stored version of a file attachment.</summary>
public sealed class FileVersion
{
    /// <summary>Version number, starting at 1. Pass it to <see cref="FilesClient.DownloadAsync"/>.</summary>
    public int VersionNumber { get; init; }

    /// <summary>File name as uploaded.</summary>
    public string FileName { get; init; } = "";

    /// <summary>When the version was uploaded.</summary>
    public DateTimeOffset? Uploaded { get; init; }

    /// <summary>The user who uploaded the version.</summary>
    public FileCreator? Creator { get; init; }
}

/// <summary>The user who uploaded a file version.</summary>
public sealed class FileCreator
{
    /// <summary>Quickbase user ID.</summary>
    public string? Id { get; init; }

    /// <summary>Full name.</summary>
    public string? Name { get; init; }

    /// <summary>Email address.</summary>
    public string? Email { get; init; }

    /// <summary>User name, when it differs from the email address.</summary>
    public string? UserName { get; init; }
}

/// <summary>A downloaded file.</summary>
/// <param name="FileName">Name from the <c>Content-Disposition</c> header, or null when Quickbase sent none.</param>
/// <param name="Content">Decoded file bytes.</param>
public sealed record FileDownload(string? FileName, byte[] Content);
