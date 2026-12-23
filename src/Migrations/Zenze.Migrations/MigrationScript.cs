using System;
using System.Security.Cryptography;

namespace Zenze.Migrations;

/// <summary>
/// Represents a migration script read from the directory of the migrations
/// </summary>
/// <param name="Version">The number of the script, from the start of its file name</param>
/// <param name="FileName">The file name</param>
/// <param name="Content">The bytes of the file, UTF-8 text</param>
public sealed record MigrationScript(uint Version, string FileName, ReadOnlyMemory<byte> Content)
{
    /// <summary>
    /// Gets the SHA-256 of the bytes of the file, in lowercase hexadecimal: the history keeps it, to find a script changed after it was applied
    /// </summary>
    public string Hash => Convert.ToHexStringLower(SHA256.HashData(Content.Span));
}
