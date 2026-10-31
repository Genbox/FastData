using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Visiting;

namespace Genbox.FastData.Generator.Harness.Features;

/// <summary>Lists the IR constructs that no feature program exercises.</summary>
/// <remarks>
/// Required constructs are derived from the IR itself: every concrete expression and statement node, every enum value of the
/// operations, conversions, types, and character kinds, and every lookup builtin. Adding any of them to the IR fails coverage
/// until a feature program uses it.
/// </remarks>
internal static class FeatureCoverage
{
    public static string[] FindMissing(IEnumerable<FastDataProgram> programs)
    {
        CoverageWalker walker = new CoverageWalker();

        foreach (FastDataProgram program in programs)
            walker.Collect(program.Program);

        List<string> missing = new List<string>();
        missing.AddRange(RequiredNodes().Where(node => !walker.Nodes.Contains(node)).Select(node => "node " + node.Name));
        missing.AddRange(Missing(walker.BinaryOperations, BinaryOperation.Unknown));
        missing.AddRange(Missing(walker.LogicalOperations, LogicalOperation.Unknown));
        missing.AddRange(Missing(walker.Conversions, ConversionKind.Unknown));
        missing.AddRange(Missing(walker.Types, IrTypeKind.Unknown));
        missing.AddRange(Missing(walker.CharacterKinds, IrCharacterKind.Unknown));
        missing.AddRange(Missing(walker.Builtins, IrBuiltinOperation.None));

        if (!walker.ElseBranch)
            missing.Add("if statement with an else branch");

        if (!walker.NestedRecord)
            missing.Add("record field of record type");

        return missing.ToArray();
    }

    private static IEnumerable<string> Missing<T>(HashSet<T> seen, T unknown) where T : struct, Enum =>
        Enum.GetValues<T>().Where(value => !EqualityComparer<T>.Default.Equals(value, unknown) && !seen.Contains(value)).Select(value => typeof(T).Name + "." + value);

    // Generic nodes are identified by their definition, so IrPackedArrayLiteral<T> counts once for any element type.
    private static IEnumerable<Type> RequiredNodes() => typeof(IrExpression).Assembly.GetTypes()
                                                                            .Where(type => type is { IsAbstract: false, IsPublic: true } && (typeof(IrExpression).IsAssignableFrom(type) || typeof(IrStatement).IsAssignableFrom(type)))
                                                                            .Select(Definition)
                                                                            .Distinct()
                                                                            .OrderBy(type => type.Name, StringComparer.Ordinal);

    private static Type Definition(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

    private sealed class CoverageWalker : IrWalker
    {
        public HashSet<Type> Nodes { get; } = new HashSet<Type>();
        public HashSet<BinaryOperation> BinaryOperations { get; } = new HashSet<BinaryOperation>();
        public HashSet<LogicalOperation> LogicalOperations { get; } = new HashSet<LogicalOperation>();
        public HashSet<ConversionKind> Conversions { get; } = new HashSet<ConversionKind>();
        public HashSet<IrTypeKind> Types { get; } = new HashSet<IrTypeKind>();
        public HashSet<IrCharacterKind> CharacterKinds { get; } = new HashSet<IrCharacterKind>();
        public HashSet<IrBuiltinOperation> Builtins { get; } = new HashSet<IrBuiltinOperation>();
        public bool ElseBranch { get; private set; }
        public bool NestedRecord { get; private set; }

        public void Collect(IrProgram program)
        {
            foreach (IrCallable callable in program.Callables)
            {
                AddType(callable.Signature.ReturnType);

                foreach (IrType parameter in callable.Signature.Parameters)
                    AddType(parameter);

                switch (callable)
                {
                    case IrFunction function:
                        foreach (IrVariable local in function.Locals)
                            AddType(local.Type);

                        Visit(function);
                        break;
                    case IrExternalFunction external when IrBuiltins.TryGetOperation(external.Symbol, out IrBuiltinOperation operation):
                        Builtins.Add(operation);
                        break;
                }
            }

            foreach (IrData data in program.Data)
                Visit(data.Value);

            foreach (IrRecord record in program.Records)
            {
                foreach (IrField field in record.Fields)
                {
                    AddType(field.Type);
                    NestedRecord |= field.Type.Kind == IrTypeKind.Record;
                }
            }
        }

        public override void Visit(IrExpression expression)
        {
            Nodes.Add(Definition(expression.GetType()));
            AddType(expression.Type);
            base.Visit(expression);
        }

        public override void Visit(IrStatement statement)
        {
            Nodes.Add(statement.GetType());
            base.Visit(statement);
        }

        public override void VisitBinary(IrBinaryExpression binary)
        {
            BinaryOperations.Add(binary.Operation);
            base.VisitBinary(binary);
        }

        public override void VisitLogical(IrLogicalExpression logical)
        {
            LogicalOperations.Add(logical.Operation);
            base.VisitLogical(logical);
        }

        public override void VisitConversion(IrConversionExpression conversion)
        {
            Conversions.Add(conversion.Conversion);
            base.VisitConversion(conversion);
        }

        public override void VisitIf(IrIfStatement conditional)
        {
            ElseBranch |= conditional.IfFalse != null;
            base.VisitIf(conditional);
        }

        private void AddType(IrType type)
        {
            Types.Add(type.Kind);

            if (type.CharacterKind is {} kind)
                CharacterKinds.Add(kind);

            if (type.ElementType is {} element)
                AddType(element);
        }
    }
}