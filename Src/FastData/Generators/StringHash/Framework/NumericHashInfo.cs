using System.Linq.Expressions;

namespace Genbox.FastData.Generators.StringHash.Framework;

/// <summary>Describes a numeric hash expression.</summary>
/// <param name="expression">The hash expression.</param>
/// <param name="name">The hash strategy display name.</param>
public sealed class NumericHashInfo(Expression expression, string name)
{
    /// <summary>Gets the hash expression.</summary>
    public Expression Expression { get; } = expression;

    /// <summary>Gets the hash strategy display name.</summary>
    public string Name { get; } = name;
}