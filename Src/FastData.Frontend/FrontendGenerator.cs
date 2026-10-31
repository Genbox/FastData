using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Abstracts;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Frontend;

/// <summary>Generates lookups from arrays whose element types are only known at runtime, such as keys read from a file or from attribute metadata.</summary>
/// <remarks>Keys can be any integer type, <see cref="char" />, <see cref="float" />, <see cref="double" />, or <see cref="string" />. Values can be any of those or <see cref="bool" />. Enums are not supported.</remarks>
public static class FrontendGenerator
{
    /// <summary>Generates the source of a lookup over <paramref name="keys" />, keyed to <paramref name="values" /> when they are given.</summary>
    /// <param name="keys">The keys. String keys require a <see cref="StringDataConfig" />; numeric keys require a <see cref="NumericDataConfig" />.</param>
    /// <param name="values">The values associated with <paramref name="keys" />, or <see langword="null" /> for a membership lookup.</param>
    /// <param name="config">The data configuration.</param>
    /// <param name="generator">The target-language code generator.</param>
    /// <param name="factory">Optional logger factory used to report generation decisions.</param>
    /// <returns>The generated source code.</returns>
    /// <exception cref="NotSupportedException">The key or value element type is not supported.</exception>
    public static string Generate(Array keys, Array? values, DataConfig config, ICodeGenerator generator, ILoggerFactory? factory = null)
    {
        if (keys == null)
            throw new ArgumentNullException(nameof(keys));
        if (config == null)
            throw new ArgumentNullException(nameof(config));
        if (generator == null)
            throw new ArgumentNullException(nameof(generator));

        TypeCode keyType = GetTypeCode(keys, nameof(keys));

        if (keyType == TypeCode.String)
        {
            StringDataConfig stringConfig = config as StringDataConfig ?? throw new ArgumentException($"String keys require a {nameof(StringDataConfig)}.", nameof(config));

            if (values == null)
                return FastDataGenerator.Generate((string[])keys, stringConfig, generator, factory).Source;

            return GenerateKeyed(values, new StringKeyed((string[])keys, stringConfig, generator, factory));
        }

        NumericDataConfig numericConfig = config as NumericDataConfig ?? throw new ArgumentException($"Numeric keys require a {nameof(NumericDataConfig)}.", nameof(config));

        // Dispatch on the exact element type: the runtime treats byte[] as sbyte[] (and likewise for other same-size integers) in type tests.
        return keyType switch
        {
            TypeCode.SByte => GenerateNumeric((sbyte[])keys, values, numericConfig, generator, factory),
            TypeCode.Byte => GenerateNumeric((byte[])keys, values, numericConfig, generator, factory),
            TypeCode.Int16 => GenerateNumeric((short[])keys, values, numericConfig, generator, factory),
            TypeCode.UInt16 => GenerateNumeric((ushort[])keys, values, numericConfig, generator, factory),
            TypeCode.Int32 => GenerateNumeric((int[])keys, values, numericConfig, generator, factory),
            TypeCode.UInt32 => GenerateNumeric((uint[])keys, values, numericConfig, generator, factory),
            TypeCode.Int64 => GenerateNumeric((long[])keys, values, numericConfig, generator, factory),
            TypeCode.UInt64 => GenerateNumeric((ulong[])keys, values, numericConfig, generator, factory),
            TypeCode.Char => GenerateNumeric((char[])keys, values, numericConfig, generator, factory),
            TypeCode.Single => GenerateNumeric((float[])keys, values, numericConfig, generator, factory),
            TypeCode.Double => GenerateNumeric((double[])keys, values, numericConfig, generator, factory),
            _ => throw new NotSupportedException($"{keys.GetType().Name} is not a supported key array type.")
        };
    }

    private static string GenerateNumeric<TKey>(TKey[] keys, Array? values, NumericDataConfig config, ICodeGenerator generator, ILoggerFactory? factory) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        if (values == null)
            return FastDataGenerator.Generate(keys, config, generator, factory).Source;

        return GenerateKeyed(values, new NumericKeyed<TKey>(keys, config, generator, factory));
    }

    private static string GenerateKeyed<TKeyed>(Array values, TKeyed keyed) where TKeyed : IKeyed => GetTypeCode(values, nameof(values)) switch
    {
        TypeCode.Boolean => keyed.Build((bool[])values),
        TypeCode.SByte => keyed.Build((sbyte[])values),
        TypeCode.Byte => keyed.Build((byte[])values),
        TypeCode.Int16 => keyed.Build((short[])values),
        TypeCode.UInt16 => keyed.Build((ushort[])values),
        TypeCode.Int32 => keyed.Build((int[])values),
        TypeCode.UInt32 => keyed.Build((uint[])values),
        TypeCode.Int64 => keyed.Build((long[])values),
        TypeCode.UInt64 => keyed.Build((ulong[])values),
        TypeCode.Char => keyed.Build((char[])values),
        TypeCode.Single => keyed.Build((float[])values),
        TypeCode.Double => keyed.Build((double[])values),
        TypeCode.String => keyed.Build((string[])values),
        _ => throw new NotSupportedException($"{values.GetType().Name} is not a supported value array type.")
    };

    private static TypeCode GetTypeCode(Array array, string paramName)
    {
        if (array.Rank != 1)
            throw new ArgumentException("The array must be single-dimensional.", paramName);

        Type elementType = array.GetType().GetElementType()!;

        // An enum reports its underlying type code, so it would otherwise be generated as a plain integer.
        if (elementType.IsEnum)
            throw new NotSupportedException($"{elementType.Name} is an enum, which is not supported.");

        return Type.GetTypeCode(elementType);
    }

    /// <summary>Generates a keyed lookup once the value type is known, so the value dispatch is written once for both key kinds.</summary>
    private interface IKeyed
    {
        string Build<TValue>(TValue[] values);
    }

    private readonly struct NumericKeyed<TKey>(TKey[] keys, NumericDataConfig config, ICodeGenerator generator, ILoggerFactory? factory) : IKeyed where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        public string Build<TValue>(TValue[] values) => FastDataGenerator.GenerateKeyed(keys, values, config, generator, factory).Source;
    }

    private readonly struct StringKeyed(string[] keys, StringDataConfig config, ICodeGenerator generator, ILoggerFactory? factory) : IKeyed
    {
        public string Build<TValue>(TValue[] values) => FastDataGenerator.GenerateKeyed(keys, values, config, generator, factory).Source;
    }
}