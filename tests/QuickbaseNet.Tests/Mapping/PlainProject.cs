namespace QuickbaseNet.Tests.Mapping;

// Deliberately not partial and holding a Uri, so the generator skips it and the reflection mapper has to cope.
// QBN001 and QBN002 are silenced for this file in .editorconfig.
public sealed class PlainProject
{
    [Fid(3)]
    public long Rid { get; set; }

    [Fid(6)]
    public string? Name { get; set; }

    [Fid(7)]
    public Uri? Link { get; set; }
}
