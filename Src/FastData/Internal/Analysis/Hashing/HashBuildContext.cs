using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Internal.Analysis.Hashing;

/// <summary>Builds a hash over an immutable parameter signature; locals and data remain owned by this context.</summary>
internal sealed class HashBuildContext(params IrVariable[] parameters)
{
    // Declarations carry names and types, not runtime state. IDs remain local to each function.
    private static readonly IrVariable[] _stringParameters = [new IrVariable("data", IrType.ArrayOf(IrType.U8)), new IrVariable("length", IrType.I32)];
    private static readonly IrOptimizerOptions _optimizerOptions = new IrOptimizerOptions { FunctionEffects = static id => id.Value >= 0 && id.Value < HashRead.Count ? IrFunctionEffects.Pure : IrFunctionEffects.None };
    private static readonly IrOptimizerOptions _serialOptimizerOptions = new IrOptimizerOptions
    {
        FunctionEffects = _optimizerOptions.FunctionEffects,
        SerialHashReads = new IrSerialHashReadBuiltins(HashRead.FromSize(1).Id, HashRead.FromSize(2).Id, HashRead.FromSize(4).Id)
    };
    private readonly List<IrVariable> _locals = new List<IrVariable>();
    private readonly IrVariable[] _parameters = parameters;
    private List<IrData>? _data;

    // A returning hash needs a function, its parameters, a block, a return and a value.
    internal static int MinimumStringHashNodeCount => _stringParameters.Length + 4;

    internal static HashBuildContext ForStringHash() => new HashBuildContext(_stringParameters);

    internal IrVariableExpression Parameter(int index) => new IrVariableExpression(new IrVariableId(index, _parameters[index].Type));

    internal IrVariableExpression Variable(IrType type, string name)
    {
        IrVariableExpression result = new IrVariableExpression(new IrVariableId(_parameters.Length + _locals.Count, type));
        _locals.Add(new IrVariable(name, type));
        return result;
    }

    internal IrDataExpression Data(string name, IrPackedArrayLiteral<int> values)
    {
        _data ??= new List<IrData>();
        IrDataExpression result = new IrDataExpression(new IrDataId(_data.Count, IrType.ArrayOf(IrType.I32)));
        _data.Add(new IrData(name, values));
        return result;
    }

    /// <summary>Completes the hash. Fitness counts are taken directly from the IR, independent of how it was constructed.</summary>
    internal HashProgram Finish(List<IrStatement> statements, IrExpression result, bool unrollSerialLoop = false)
    {
        List<IrStatement> bodyStatements = new List<IrStatement>(statements.Count + 1);
        bodyStatements.AddRange(statements);
        bodyStatements.Add(new IrReturnStatement(result));
        IrBlock body = new IrBlock(bodyStatements);
        IrFunction function = new IrFunction("Hash", IrType.U64, _parameters, _locals.ToArray(), body);
        IrOptimizerOptions options = unrollSerialLoop ? _serialOptimizerOptions : _optimizerOptions;
        function = IrOptimizer.Optimize(function, options);
        (int nodes, int operations) = Count(function.Body);
        nodes += 1 + function.Parameters.Count + function.Locals.Count;
        return new HashProgram(function, _data?.ToArray() ?? [], nodes, operations);
    }

    // Nodes are every statement, block and expression, plus the function and its variable declarations.
    // Operations are the nodes that execute work: assignments, branches, loops, binary operations, conversions, calls and indexing.
    // Loop bodies are counted once.
    private static (int Nodes, int Operations) Count(object node)
    {
        switch (node)
        {
            case IrBlock block:
                int nodes = 1;
                int operations = 0;

                foreach (IrStatement statement in block.Statements)
                {
                    (int n, int o) = Count(statement);
                    nodes += n;
                    operations += o;
                }

                return (nodes, operations);
            case IrAssignmentStatement assignment:
                (int an, int ao) = Count(assignment.Value);
                return (an + 1, ao + 1);
            case IrReturnStatement result:
                (int rn, int ro) = Count(result.Value);
                return (rn + 1, ro);
            case IrLoopStatement loop:
                (int cn, int co) = Count(loop.Condition);
                (int bn, int bo) = Count(loop.Body);
                return (1 + cn + bn, 1 + co + bo);
            case IrIfStatement branch:
                (int tn, int to) = Count(branch.Condition);
                (int yn, int yo) = Count(branch.IfTrue);
                (int nn, int no) = branch.IfFalse == null ? (0, 0) : Count(branch.IfFalse);
                return (1 + tn + yn + nn, 1 + to + yo + no);
            case IrBinaryExpression binary:
                (int ln, int lo) = Count(binary.Left);
                (int rn2, int ro2) = Count(binary.Right);
                return (1 + ln + rn2, 1 + lo + ro2);
            case IrLogicalExpression logical:
                (int ll, int lo2) = Count(logical.Left);
                (int lr, int ro3) = Count(logical.Right);
                return (1 + ll + lr, 1 + lo2 + ro3);
            case IrBreakStatement or IrContinueStatement:
                return (1, 0);
            case IrConversionExpression conversion:
                (int vn, int vo) = Count(conversion.Operand);
                return (1 + vn, 1 + vo);
            case IrFunctionCallExpression call:
                int callNodes = 1;
                int callOps = 1;

                foreach (IrExpression argument in call.Arguments)
                {
                    (int n, int o) = Count(argument);
                    callNodes += n;
                    callOps += o;
                }

                return (callNodes, callOps);
            case IrIndexExpression index:
                (int en, int eo) = Count(index.Collection);
                (int ixn, int ixo) = Count(index.Index);
                return (1 + en + ixn, 1 + eo + ixo);
            case IrLiteral or IrVariableExpression or IrDataExpression:
                return (1, 0);
            default:
                throw new NotSupportedException(node.GetType().Name);
        }
    }
}