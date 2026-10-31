using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Execution;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generator.Harness.Features;

/// <summary>A hand-written IR program that exercises one group of IR features in every backend.</summary>
/// <remarks>
/// The program is self-checking: each registered call is evaluated by the interpreter first, and Find(i) returns i only when
/// every call to the i-th function produces the interpreter's result. Native harnesses therefore verify every call by testing
/// membership of 0..n-1. Calls the interpreter rejects, such as signed overflow, are dropped, so definitions may register
/// generic argument samples.
/// </remarks>
internal sealed class FeatureProgram(string name, FeatureDefinition define)
{
    public string Name { get; } = name;

    public FastDataProgram Build(IrTextEncoding encoding, IrBuiltinOperation builtins)
    {
        (int Call, IrLiteral Result)[][] checks = Evaluate(encoding, builtins);

        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32, encoding, supportedBuiltins: builtins);
        FeatureCalls calls = new FeatureCalls();
        define(builder, calls);

        IrExpression key = Read(builder.KeyParameterId);
        List<IrStatement> body = new List<IrStatement>(checks.Length + 1);

        for (int i = 0; i < checks.Length; i++)
        {
            IrExpression condition = Check(calls, checks[i][0]);

            for (int j = 1; j < checks[i].Length; j++)
                condition = AndAlso(condition, Check(calls, checks[i][j]));

            body.Add(If(Equal(key, I32(i)), If(condition, Return(I32(i))), Return(I32(-1))));
        }

        body.Add(Return(I32(-1)));
        return builder.Build(new IrBlock(body));
    }

    /// <summary>Gets the number of functions Find checks, which is also the number of keys that must hit.</summary>
    public int CheckCount(IrTextEncoding encoding, IrBuiltinOperation builtins) => Evaluate(encoding, builtins).Length;

    // Groups the interpreter's results by function, in declaration order.
    private (int Call, IrLiteral Result)[][] Evaluate(IrTextEncoding encoding, IrBuiltinOperation builtins)
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32, encoding, supportedBuiltins: builtins);
        FeatureCalls calls = new FeatureCalls();
        define(builder, calls);
        IrProgram program = builder.Build(Block(Return(I32(-1)))).Program;
        IrInterpreter interpreter = new IrInterpreter(program, IrBuiltinEvaluator.CreateHandler(program));
        Dictionary<IrFunctionId, List<(int, IrLiteral)>> results = new Dictionary<IrFunctionId, List<(int, IrLiteral)>>();

        for (int i = 0; i < calls.Count; i++)
        {
            (IrFunctionId function, IrLiteral[] arguments) = calls[i];

            try
            {
                IrLiteral result = interpreter.Invoke(function, arguments);

                if (!results.TryGetValue(function, out List<(int, IrLiteral)>? list))
                {
                    list = new List<(int, IrLiteral)>();
                    results.Add(function, list);
                }

                list.Add((i, result));
            }
            catch (IrExecutionException)
            {
                // The arguments are outside the operation's defined domain.
            }
        }

        return calls.Functions.Select(function => results.TryGetValue(function, out List<(int, IrLiteral)>? list)
            ? list.ToArray()
            : throw new InvalidOperationException($"Feature program '{Name}' has no call to '{((IrFunction)program.ResolveCallable(function)).Name}' that the interpreter accepts.")).ToArray();
    }

    private static IrBinaryExpression Check(FeatureCalls calls, (int Call, IrLiteral Result) check)
    {
        (IrFunctionId function, IrLiteral[] arguments) = calls[check.Call];
        return Same(Call(function, arguments), check.Result);
    }

    // Floating-point results compare by bits so NaN payloads and signed zeros must survive the backend.
    private static IrBinaryExpression Same(IrExpression actual, IrLiteral expected) => expected switch
    {
        IrF32Literal single => Equal(new IrConversionExpression(IrType.U32, ConversionKind.BitCast, actual), U32(single.Bits)),
        IrF64Literal number => Equal(new IrConversionExpression(IrType.U64, ConversionKind.BitCast, actual), U64(number.Bits)),
        _ => Equal(actual, expected)
    };
}