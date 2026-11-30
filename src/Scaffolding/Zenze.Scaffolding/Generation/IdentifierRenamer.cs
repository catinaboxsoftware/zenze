using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Renames identifiers in a syntax tree, also inside the documentation comments (e.g. the template class names with the names of a table)
/// </summary>
/// <param name="names">The new name of each identifier, by old name</param>
internal sealed class IdentifierRenamer(IReadOnlyDictionary<string, string> names) : CSharpSyntaxRewriter(visitIntoStructuredTrivia: true)
{
    /// <inheritdoc />
    public override SyntaxToken VisitToken(SyntaxToken token) => token.IsKind(SyntaxKind.IdentifierToken) && names.TryGetValue(token.ValueText, out string? name) ? SyntaxFactory.Identifier(token.LeadingTrivia, name, token.TrailingTrivia) : base.VisitToken(token);
}
