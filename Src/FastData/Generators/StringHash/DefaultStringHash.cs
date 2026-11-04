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

/// <summary>Hashes the entire string using DJB2.</summary>
internal sealed record DefaultStringHash : IStringHash
{
    private readonly GeneratorEncoding _encoding;
    private readonly bool _ignoreCase;

    private DefaultStringHash(GeneratorEncoding encoding, bool ignoreCase = false)
    {
        _encoding = encoding;
        _ignoreCase = ignoreCase;
    }

    internal static DefaultStringHash ASCIIInstance { get; } = new DefaultStringHash(GeneratorEncoding.AsciiBytes);
    internal static DefaultStringHash UTF8Instance { get; } = new DefaultStringHash(GeneratorEncoding.Utf8Bytes);
    internal static DefaultStringHash UTF16Instance { get; } = new DefaultStringHash(GeneratorEncoding.Utf16CodeUnits);
    public string Name => "Default DJB2";
    public IEnumerable<IEarlyExit> GetMandatoryExits() => [];

    public HashProgram GetProgram() => IrHashBuilder.BuildOneByOne(352654597ul, Mixer, Avalanche, _encoding, _ignoreCase);

    internal static DefaultStringHash GetInstance(GeneratorEncoding enc, bool ignoreCase = false)
    {
        if (ignoreCase)
            return new DefaultStringHash(enc, true);

        return enc switch
        {
            GeneratorEncoding.AsciiBytes => ASCIIInstance,
            GeneratorEncoding.Utf8Bytes => UTF8Instance,
            GeneratorEncoding.Utf16CodeUnits => UTF16Instance,
            _ => throw new InvalidOperationException($"Unsupported length semantics: {enc}")
        };
    }

    // (((hash << 5) | (hash >> 27)) + hash) ^ Read(data, offset)
    private static IrBinaryExpression Mixer(IrExpression hash, IrExpression read) => Xor(Add(Or(ShiftLeft(hash, Constant(5)), ShiftRight(hash, Constant(27))), hash), read);

    // 352654597 + (hash * 1566083941)
    private static IrBinaryExpression Avalanche(IrExpression hash) => Add(Constant(352654597ul), Multiply(hash, Constant(1566083941ul)));
}