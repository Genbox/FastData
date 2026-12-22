using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Interop;

/// <summary>Captures CLR object graphs as nominal records in one IR program.</summary>
public sealed class IrObjectConverter(IrProgramBuilder? program, IReadOnlyDictionary<Type, IrRecordId>? existing = null)
{
    // Deeper graphs are cyclic in practice: a reference cycle, or a property that returns its own type such as DateTime.Date.
    private const int MaxDepth = 64;

    private readonly Dictionary<Type, IrRecordId> _records = existing == null ? new Dictionary<Type, IrRecordId>() : new Dictionary<Type, IrRecordId>(existing);

    /// <summary>Gets the CLR record identities declared by this converter.</summary>
    public IReadOnlyDictionary<Type, IrRecordId> Records => _records;

    /// <summary>Gets or declares the IR representation of a CLR type.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "User models are captured by reflecting their public properties during generation.")]
    public IrType TypeOf(Type type)
    {
        if (type.IsEnum)
            return IrClrConverter.FromClrType(Enum.GetUnderlyingType(type));

        if (type.IsArray)
        {
            if (!type.IsSZArray)
                throw new NotSupportedException("Only one-dimensional, zero-based CLR arrays can be captured.");

            return IrType.ArrayOf(TypeOf(type.GetElementType()!));
        }

        if (type.IsPrimitive || type == typeof(string))
            return IrClrConverter.FromClrType(type);

        if (_records.TryGetValue(type, out IrRecordId id))
            return IrType.Record(id);

        IrProgramBuilder owner = program ?? throw new InvalidOperationException("The CLR record was not declared in the lookup program.");

        // The CLR name becomes the generated record name, so it must be a plain identifier. Generic types such as Nullable<T> are not.
        if (type.IsGenericType || !IsIdentifier(type.Name))
            throw new NotSupportedException($"CLR type '{type}' cannot be captured as a record. Use primitives, strings, enums, arrays, or non-generic types with public properties.");

        id = owner.DeclareRecord(type.Name);
        _records.Add(type, id);
        foreach (PropertyInfo property in Properties(type))
            owner.AddField(id, property.Name, TypeOf(property.PropertyType));

        return IrType.Record(id);
    }

    /// <summary>Captures an immutable value, preserving nested records and null fields.</summary>
    /// <exception cref="NotSupportedException">A type in the graph cannot be captured, or the graph is cyclic.</exception>
    public IrLiteral Capture(object? value, Type type, IrTextEncoding encoding) => Capture(value, type, encoding, 0);

    private IrLiteral Capture(object? value, Type type, IrTextEncoding encoding, int depth)
    {
        if (depth > MaxDepth)
            throw new NotSupportedException($"CLR type '{type}' cannot be captured: its property graph is nested deeper than {MaxDepth} levels, which indicates a cycle.");

        IrType ir = TypeOf(type);
        if (value == null)
            return new IrNullLiteral(ir);

        if (type.IsEnum)
            return IrClrConverter.FromValue(Convert.ChangeType(value, Enum.GetUnderlyingType(type), CultureInfo.InvariantCulture), ir, encoding);

        if (ir.Kind == IrTypeKind.Array)
        {
            Array array = (Array)value;
            if (array.Rank != 1 || array.GetLowerBound(0) != 0)
                throw new NotSupportedException("Only one-dimensional, zero-based CLR arrays can be captured.");

            Type elementType = type.GetElementType()!;

            if (elementType.IsEnum)
            {
                Type underlying = Enum.GetUnderlyingType(elementType);
                Array converted = Array.CreateInstance(underlying, array.Length);
                for (int i = 0; i < array.Length; i++)
                    converted.SetValue(Convert.ChangeType(array.GetValue(i), underlying, CultureInfo.InvariantCulture), i);

                return IrClrConverter.FromValue(converted, ir, encoding);
            }

            if (ir.ElementType!.Kind != IrTypeKind.Record && ir.ElementType.Kind != IrTypeKind.Array)
                return IrClrConverter.FromValue(array, ir, encoding);

            return new IrArrayLiteral(ir.ElementType, array.Cast<object?>().Select(item => Capture(item, elementType, encoding, depth + 1)).ToArray());
        }

        if (ir.Kind != IrTypeKind.Record)
            return IrClrConverter.FromValue(value, ir, encoding);

        return new IrRecordLiteral(ir.RecordId!.Value, Properties(type).Select(property => Capture(property.GetValue(value), property.PropertyType, encoding, depth + 1)).ToArray());
    }

    private static bool IsIdentifier(string name)
    {
        if (name.Length == 0 || char.IsDigit(name[0]))
            return false;

        foreach (char c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
                return false;
        }

        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "User models are captured by reflecting their public properties during generation.")]
    private static IEnumerable<PropertyInfo> Properties(Type type) => type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.GetMethod != null && property.GetIndexParameters().Length == 0);
}