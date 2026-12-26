using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.Emission;

/// <summary>Operator symbols and parentheses shared by languages with C-style expressions.</summary>
public static class CStyleOperators
{
    /// <summary>Returns the short-circuit operator symbol.</summary>
    public static string Symbol(LogicalOperation operation) => operation == LogicalOperation.AndAlso ? "&&" : "||";

    /// <summary>Returns the binary operator symbol.</summary>
    public static string Symbol(BinaryOperation operation) => operation switch
    {
        BinaryOperation.Add => "+",
        BinaryOperation.Subtract => "-",
        BinaryOperation.Multiply => "*",
        BinaryOperation.Divide => "/",
        BinaryOperation.Modulo => "%",
        BinaryOperation.Equal => "==",
        BinaryOperation.NotEqual => "!=",
        BinaryOperation.LessThan => "<",
        BinaryOperation.LessThanOrEqual => "<=",
        BinaryOperation.GreaterThan => ">",
        BinaryOperation.GreaterThanOrEqual => ">=",
        BinaryOperation.And => "&",
        BinaryOperation.Or => "|",
        BinaryOperation.ExclusiveOr => "^",
        BinaryOperation.ShiftLeft => "<<",
        BinaryOperation.ShiftRight => ">>",
        _ => throw new NotSupportedException($"Operation '{operation}' is not supported by C-style operators.")
    };

    /// <summary>Removes the parentheses around a whole expression.</summary>
    public static string Unwrap(string expression)
    {
        if (expression.Length == 0 || expression[0] != '(')
            return expression;

        int depth = 0;
        char quote = '\0';

        for (int i = 0; i < expression.Length; i++)
        {
            char c = expression[i];

            if (quote != '\0')
            {
                if (c == '\\')
                    i++;
                else if (c == quote)
                    quote = '\0';
            }
            else if (c is '"' or '\'')
                quote = c;
            else if (c == '(')
                depth++;
            else if (c == ')' && --depth == 0)
                return i == expression.Length - 1 ? expression[1..^1] : expression;
        }

        return expression;
    }
}