using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generators;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.Lowering;

internal sealed class LookupFunctions(GeneratorConfigBase config, FastDataProgramBuilder builder, List<IrStatement> body)
{
    private IrVariableId? _hashVariable;
    public IrFunctionId? StringHashFunctionId { get; private set; }

    public IrVariableId GetOrComputeHash()
    {
        if (_hashVariable is {} hash)
            return hash;

        hash = builder.FindLocal("hash", IrType.U64);
        body.Add(Assign(hash, CreateHashCall()));
        _hashVariable = hash;
        return hash;
    }

    // The hash must equal the frontend's: numeric keys use the shared numeric hash, strings the selected hash program.
    private IrFunctionCallExpression CreateHashCall()
    {
        if (builder.KeyParameterId.Type != IrType.String)
        {
            IrFunctionCallExpression bits = Call(builder.Keys.AddNumericHashHelper(), Read(builder.KeyParameterId));
            if (config is not NumericGeneratorConfig { HashInfo: {} numericHash })
                return bits;

            IrFunctionId numericFunction = new HashProgramImporter(builder).Import(numericHash.Program, config.TypeReductionEnabled);
            return Call(numericFunction, bits);
        }

        if (config is not StringGeneratorConfig { HashInfo: {} info })
            throw new InvalidOperationException("String hash tables require a hash program.");

        IrFunctionId function = new HashProgramImporter(builder).Import(info.Program, config.TypeReductionEnabled);
        StringHashFunctionId = function;

        // Frontend hashes consume bytes, while text lengths count the selected code units.
        IrExpression byteLength = builder.Text.Length(Read(builder.KeyParameterId));
        if (builder.Program.Text.Encoding == IrTextEncoding.Utf16)
            byteLength = Multiply(byteLength, I32(2));

        return Call(function, Read(builder.KeyParameterId), byteLength);
    }
}