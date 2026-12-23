namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Represents a file produced by the code generator
/// </summary>
/// <param name="RelativePath">The path of the file, relative to the output directory, with <c>/</c> as separator (e.g. <c>Entities/Generated/Users.g.cs</c>)</param>
/// <param name="Content">The content of the file</param>
/// <param name="IsUserFile">Whether the file is the part of a class written by hand: it is created when missing and never overwritten</param>
public sealed record GeneratedFile(string RelativePath, string Content, bool IsUserFile);
