using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.StringHash;

using static HashIr;
using static IrFactory;

/// <summary>Hashes encoding units with DJB2-XOR and a 64-bit avalanche finalizer.</summary>
internal sealed record Djb2StringHash(GeneratorEncoding Encoding, bool IgnoreCase) : IStringHash
{
    public string Name => "DJB2-XOR with avalanche";
    public IEnumerable<IEarlyExit> GetMandatoryExits() => [];

    public HashProgram GetProgram() => IrHashBuilder.BuildOneByOneWithFinalizer(5381UL, Mixer, Encoding, IgnoreCase);

    private static IrBinaryExpression Mixer(IrExpression hash, IrExpression read) => Xor(Multiply(hash, Constant(33UL)), read);
}