using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Generator.Prepared;

/// <summary>An original IR function with names and rendering metadata.</summary>
public sealed class PreparedFunction
{
    public PreparedFunction(string name, IrFunction function, IReadOnlyList<PreparedCall> calls)
    {
        Name = name;
        Function = function;
        int parameterCount = function.Parameters.Count;
        string[] variableNames = new string[function.VariableCount];
        for (int i = 0; i < parameterCount; i++)
            variableNames[i] = PreparedNames.Name("fdArg", i);

        for (int i = 0; i < function.Locals.Count; i++)
            variableNames[parameterCount + i] = PreparedNames.Name("fdVar", i);

        VariableNames = variableNames;
        Calls = calls;
    }

    public string Name { get; }
    public IrFunction Function { get; }
    public IReadOnlyList<string> VariableNames { get; }
    public IReadOnlyList<PreparedCall> Calls { get; }
}