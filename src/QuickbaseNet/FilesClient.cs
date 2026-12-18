using System.Globalization;
using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Upload, download and delete file attachments.</summary>
/// <remarks>
/// Quickbase sends and receives file contents as base64 text. This client encodes on upload and decodes on download,
/// so callers only ever see bytes. Version numbers come from <see cref="Record.GetFile(int)"/> on a queried record.
/// </remarks>
public sealed class FilesClient
{
    /// <summary>Largest file, in bytes, that fits in one Quickbase request once base64 encoded.</summary>
    /// <remarks>
    /// Quickbase takes files only inside an upsert body, which is capped at 25 MB, and has no chunked upload.
    /// Base64 adds a third, so 17 MiB is the most that fits with room for the rest of the request.
    /// </remarks>
    public const int MaxFileSize = 17 * 1024 * 1024;

    private const int DecodeChunkChars = 64 * 1024;

    private readonly ApiConnection _api;
    private readonly RecordsClient _records;

    internal FilesClient(ApiConnection api, RecordsClient records)
    {
        _api = api;
        _records = records;
    }

    /// <summary>Downloads one version of a file attachment into memory.</summary>
    /// <remarks>Use <see cref="DownloadToAsync"/> for large files to avoid holding the whole file in memory.</remarks>
    public async Task<FileDownload> DownloadAsync(string tableId, long recordId, int fieldId, int versionNumber, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var fileName = await DownloadToAsync(tableId, recordId, fieldId, versionNumber, buffer, cancellationToken).ConfigureAwait(false);
        return new FileDownload(fileName, buffer.ToArray());
    }

    /// <summary>Downloads one version of a file attachment and writes the decoded bytes to <paramref name="destination"/>.</summary>
    /// <returns>The file name from the response, or null when Quickbase sent none.</returns>
    /// <remarks>The body is decoded as it arrives, so memory use stays flat regardless of file size.</remarks>
    public Task<string?> DownloadToAsync(string tableId, long recordId, int fieldId, int versionNumber, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var path = FilePath(tableId, recordId, fieldId, versionNumber);

        return _api.SendAsync(
            "files.download",
            tableId,
            HttpMethod.Get,
            path,
            null,
            async (response, ct) =>
            {
#if NET
                var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
#else
                var body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
                using (body)
                {
                    await DecodeBase64Async(body, destination, ct).ConfigureAwait(false);
                }

                return FileNameFrom(response);
            },
            cancellationToken);
    }

    /// <summary>Uploads a file to a file attachment field on an existing record, adding a new version.</summary>
    /// <returns>The field's attachment after the upload, or null if Quickbase did not return it.</returns>
    /// <exception cref="QuickbaseException">Quickbase rejected the row, for example because the record does not exist.</exception>
    public async Task<FileAttachment?> UploadAsync(string tableId, long recordId, int fieldId, string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentNullException.ThrowIfNull(content);
        ThrowIfTooLarge(fileName, content.Length);
        var value = FieldValue.File(fileName, content);

        // Merging on Record ID# updates the existing record. A missing record comes back as a line error
        // rather than a new record, so an upload never creates a stray row.
        var result = await _records.UpsertAsync(
            tableId,
            [new RecordData { [3] = recordId, [fieldId] = value }],
            new UpsertOptions { MergeFieldId = 3, FieldsToReturn = [fieldId] },
            cancellationToken).ConfigureAwait(false);

        if (result.LineErrors.Count > 0)
        {
            var errors = string.Join("; ", result.LineErrors.SelectMany(static error => error.Value));
            throw new QuickbaseException($"Quickbase rejected the upload of {fileName} to record {recordId.ToString(CultureInfo.InvariantCulture)}: {errors}");
        }

        return result.Records.Count == 0 ? null : result.Records[0].GetFile(fieldId);
    }

    /// <summary>Uploads a file read from <paramref name="content"/>, adding a new version.</summary>
    /// <remarks>Quickbase takes the file inside a JSON body, so the stream is read to the end before sending.</remarks>
    public async Task<FileAttachment?> UploadAsync(string tableId, long recordId, int fieldId, string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.CanSeek)
        {
            ThrowIfTooLarge(fileName, content.Length - content.Position);
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
#if NET
        while ((read = await content.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
#else
        while ((read = await content.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false)) > 0)
#endif
        {
            // Stop reading a stream that cannot report its length as soon as it is too big to send.
            ThrowIfTooLarge(fileName, buffer.Length + read);
            buffer.Write(chunk, 0, read);
        }

        return await UploadAsync(tableId, recordId, fieldId, fileName, buffer.ToArray(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes one version of a file attachment and returns what was deleted.</summary>
    public async Task<FileVersion> DeleteVersionAsync(string tableId, long recordId, int fieldId, int versionNumber, CancellationToken cancellationToken = default)
    {
        var path = FilePath(tableId, recordId, fieldId, versionNumber);
        return await _api.SendAsync(
            "files.delete", tableId, HttpMethod.Delete, path, null,
            QuickbaseJsonContext.Default.FileVersion, cancellationToken).ConfigureAwait(false);
    }

    private static void ThrowIfTooLarge(string fileName, long length)
    {
        if (length > MaxFileSize)
        {
            throw new ArgumentException(
                string.Format(CultureInfo.InvariantCulture, "{0} is larger than the {1:N0} bytes Quickbase accepts in one request. The REST API has no chunked upload, so store larger files elsewhere and save a link.", fileName, MaxFileSize),
                nameof(fileName));
        }
    }

    private static string FilePath(string tableId, long recordId, int fieldId, int versionNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recordId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fieldId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(versionNumber);
        return FormattableString.Invariant($"files/{Uri.EscapeDataString(tableId)}/{recordId}/{fieldId}/{versionNumber}");
    }

    private static string? FileNameFrom(HttpResponseMessage response)
    {
        var disposition = response.Content.Headers.ContentDisposition;
        var name = disposition?.FileNameStar is { Length: > 0 } star ? star : disposition?.FileName;
        return name?.Trim('"');
    }

    // The body is the file as base64 text. Characters outside the base64 alphabet are skipped, which
    // covers line breaks, a JSON string's quotes and the backslash in an escaped "\/". Decoding works in
    // whole four-character groups so a chunk boundary never splits one.
    internal static async Task DecodeBase64Async(Stream source, Stream destination, CancellationToken cancellationToken)
    {
        var raw = new byte[DecodeChunkChars];
        var chars = new char[DecodeChunkChars + 3];
        var pending = 0;

        int read;
#if NET
        while ((read = await source.ReadAsync(raw, cancellationToken).ConfigureAwait(false)) > 0)
#else
        while ((read = await source.ReadAsync(raw, 0, raw.Length, cancellationToken).ConfigureAwait(false)) > 0)
#endif
        {
            for (var i = 0; i < read; i++)
            {
                var c = (char)raw[i];
                if (c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '+' or '/' or '=')
                {
                    chars[pending++] = c;
                }
            }

            var whole = pending - (pending % 4);
            if (whole > 0)
            {
                await WriteDecodedAsync(chars, whole, destination, cancellationToken).ConfigureAwait(false);
                Array.Copy(chars, whole, chars, 0, pending - whole);
                pending -= whole;
            }
        }

        if (pending > 0)
        {
            throw new FormatException("The file body is not valid base64: its length is not a multiple of four.");
        }
    }

    private static async Task WriteDecodedAsync(char[] chars, int count, Stream destination, CancellationToken cancellationToken)
    {
        var bytes = Convert.FromBase64CharArray(chars, 0, count);
#if NET
        await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
#else
        await destination.WriteAsync(bytes, 0, bytes.Length, cancellationToken).ConfigureAwait(false);
#endif
    }
}
