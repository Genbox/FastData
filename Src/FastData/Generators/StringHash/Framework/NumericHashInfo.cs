using System.Linq.Expressions;
using Genbox.FastData.Internal.Analysis.Expressions;

namespace Genbox.FastData.Generators.StringHash.Framework;

/// <summary>Describes a numeric hash over its normalized unsigned 64-bit representation.</summary>
/// <param name="expression">The hash expression over normalized key bits.</param>
/// <param name="name">The hash strategy display name.</param>
public sealed class NumericHashInfo(Expression<Func<ulong, ulong>> expression, string name)
{
    /// <summary>Gets the hash expression.</summary>
    public Expression<Func<ulong, ulong>> Expression { get; } = expression;

    /// <summary>Gets the number of operations in the hash expression.</summary>
    public int HashInstructionCount { get; } = ExpressionOperationCounter.Count(expression);

    /// <summary>Gets the hash strategy display name.</summary>
    public string Name { get; } = name;
}