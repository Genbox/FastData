using System.Text;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// All sorts and AST wrappers belong to the caller's short-lived disposable context.
#pragma warning disable IDISP001, IDISP003, IDISP004, IDISP015

// Immutable values, not a mutable heap. Null has its own constructor, so it has no
// unconstrained payload that could spuriously distinguish two null results.
internal sealed class IrSmtAggregateModel
{
    private static readonly UTF8Encoding _utf8 = new UTF8Encoding(false, true);
    private readonly HashSet<IrType> _building = new HashSet<IrType>();
    private readonly Context _context;
    private readonly Dictionary<IrRecordId, IrType[]> _records = new Dictionary<IrRecordId, IrType[]>();
    private readonly Dictionary<IrType, DatatypeSort> _sorts = new Dictionary<IrType, DatatypeSort>();
    private int _nextIndex;
    private int _nextSort;
    private ReExpr? _textDomain;
    private readonly Dictionary<IrType, bool> _requiresWellFormed = new Dictionary<IrType, bool>();
    private int _wellFormedSteps;
    private readonly Dictionary<IrType, int> _layoutSizes = new Dictionary<IrType, int>();
    private readonly HashSet<IrType> _sizing = new HashSet<IrType>();
    private const int LayoutLimit = 4096;

    internal IrSmtAggregateModel(Context context, IrTextEncoding encoding = IrTextEncoding.Utf16, IrProgram? program = null)
    {
        _context = context;
        Encoding = program?.TextEncoding ?? encoding;

        if (program != null)
        {
            for (int i = 0; i < program.Records.Count; i++)
                _records.Add(new IrRecordId(i), program.Records[i].Fields.Select(field => field.Type).ToArray());
        }
    }

    internal IrTextEncoding Encoding { get; }

    internal Sort Sort(IrType type)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type == IrType.Bool)
            return _context.BoolSort;

        if (!type.AcceptsNull)
        {
            int width = type.CharacterKind switch
            {
                IrCharacterKind.Ascii => 8,
                IrCharacterKind.Utf16CodeUnit => 16,
                _ => type.BitWidth
            };

            return _context.MkBitVecSort((uint)width);
        }

        if (_sorts.TryGetValue(type, out DatatypeSort? sort))
            return sort;

        // Z3 may compute enormous cardinalities for tiny, shared datatype
        // schemas. Bound that structural expansion before entering native code.
        if (LayoutSize(type) > LayoutLimit)
            throw new IrSmtResourceLimitException("Aggregate datatype layout exceeded the native setup expansion limit.");

        if (!_building.Add(type))
            throw new NotSupportedException("SMT aggregate verification does not support recursive record layouts.");

        string name = "aggregate" + _nextSort++;
        Sort[] fields = type.Kind switch
        {
            IrTypeKind.String => [_context.StringSort],
            IrTypeKind.Array => [_context.MkSeqSort(Sort(type.ElementType!))],
            IrTypeKind.Record => _records[type.RecordId!.Value].Select(Sort).ToArray(),
            _ => throw new NotSupportedException($"Unsupported aggregate type {type}.")
        };

        string[] names = Enumerable.Range(0, fields.Length).Select(index => name + "_field" + index).ToArray();
        using Constructor empty = _context.MkConstructor(name + "_null", name + "_isNull", [], [], []);
        using Constructor value = _context.MkConstructor(name + "_value", name + "_isValue", names, fields, new uint[fields.Length]);
        sort = _context.MkDatatypeSort(name, [empty, value]);
        _sorts.Add(type, sort);
        _building.Remove(type);
        return sort;
    }

    private int LayoutSize(IrType type)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (_layoutSizes.TryGetValue(type, out int known))
            return known;

        if (!_sizing.Add(type))
            throw new NotSupportedException("SMT aggregate verification does not support recursive record layouts.");

        try
        {
            int size = 1;
            if (type.Kind == IrTypeKind.Array)
                size = Math.Min(LayoutLimit + 1, size + LayoutSize(type.ElementType!));
            else if (type.Kind == IrTypeKind.Record)
            {
                foreach (IrType field in _records[type.RecordId!.Value])
                    size = Math.Min(LayoutLimit + 1, size + LayoutSize(field));
            }
            _layoutSizes.Add(type, size);
            return size;
        }
        finally { _sizing.Remove(type); }
    }

    internal Expr Null(IrType type) => ((DatatypeSort)Sort(type)).Constructors[0].Apply();

    internal BoolExpr IsNull(IrType type, Expr value) => (BoolExpr)((DatatypeSort)Sort(type)).Recognizers[0].Apply(value);

    internal Expr Field(IrType type, Expr receiver, int index) => ((DatatypeSort)Sort(type)).Accessors[1][index].Apply(receiver);

    internal Expr Create(IrType type, params Expr[] fields) => ((DatatypeSort)Sort(type)).Constructors[1].Apply(fields);

    internal void RegisterLiteral(IrLiteral literal)
    {
        if (literal is IrRecordLiteral record)
        {
            IrType[] fields = record.Fields.Select(field => field.Type).ToArray();
            if (_records.TryGetValue(record.RecordId, out IrType[]? existing) && !existing.SequenceEqual(fields))
                throw new InvalidOperationException("SMT record literals require a consistent nominal layout.");

            _records[record.RecordId] = fields;

            foreach (IrLiteral field in record.Fields)
                RegisterLiteral(field);
        }
        else if (literal is IrArrayLiteralBase array)
        {
            for (int i = 0; i < array.Count; i++)
                RegisterLiteral(array.ElementAt(i));
        }
    }

    internal Expr Literal(IrLiteral literal, Func<IrExpression, IrSmtEncoder.Value> encode)
    {
        RegisterLiteral(literal);

        switch (literal)
        {
            case IrNullLiteral:
                return Null(literal.Type);
            case IrStringLiteral text:
                return Create(IrType.String, Text(text.Value));
            case IrRecordLiteral record:
                return Create(record.Type, record.Fields.Select(field => encode(field).Result).ToArray());
            case IrArrayLiteralBase array:
            {
                if (array is IrPackedStringArrayLiteral strings && strings.Encoding != Encoding)
                    throw new InvalidOperationException("SMT packed strings must match the program's text encoding.");

                SeqExpr[] items = new SeqExpr[array.Count];

                for (int i = 0; i < items.Length; i++)
                    items[i] = _context.MkUnit(encode(array.ElementAt(i)).Result);

                SeqExpr sequence = items.Length == 0 ? _context.MkEmptySeq(_context.MkSeqSort(Sort(array.ElementType))) : _context.MkConcat(items);
                return Create(array.Type, sequence);
            }
            default:
                throw new NotSupportedException($"Unsupported aggregate literal {literal.GetType().Name}.");
        }
    }

    internal BoolExpr WellFormed(IrType type, Expr value, IrLiteral? concrete = null)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (++_wellFormedSteps > IrSmtEncodingWork.ExpansionLimit)
            throw new IrSmtResourceLimitException("Aggregate well-formedness encoding exceeded the setup expansion limit.");

        if (!RequiresWellFormed(type))
            return _context.MkTrue();

        if (type.CharacterKind == IrCharacterKind.Ascii)
            return _context.MkBVULE((BitVecExpr)value, _context.MkBV(127, 8));

        if (!type.AcceptsNull)
            return _context.MkTrue();

        if (concrete is IrNullLiteral)
            return IsNull(type, value);

        BoolExpr contents;

        if (type.Kind == IrTypeKind.Record)
        {
            IrType[] fields = _records[type.RecordId!.Value];
            contents = _context.MkAnd(fields.Select((field, index) => WellFormed(field, Field(type, value, index), (concrete as IrRecordLiteral)?.Fields[index])).ToArray());
        }
        else
        {
            SeqExpr sequence = (SeqExpr)Field(type, value, 0);
            // Packed String arrays require one terminal offset beyond the last
            // element; the offset buffer itself has an Int32 length.
            int maximumLength = type.Kind == IrTypeKind.Array && type.ElementType == IrType.String ? int.MaxValue - 1 : int.MaxValue;
            BoolExpr length = _context.MkLe(_context.MkLength(sequence), _context.MkInt(maximumLength));

            if (type == IrType.String)
                contents = _context.MkAnd(length, _context.MkInRe(sequence, TextDomain()));
            else if (concrete is IrArrayLiteralBase array)
            {
                // Concrete replay can check every element of this exact length.
                // A quantified symbolic index into a literal sequence can yield UNKNOWN.
                contents = _context.MkAnd(length, _context.MkEq(_context.MkLength(sequence), _context.MkInt(array.Count)));
                if (RequiresWellFormed(array.ElementType))
                {
                    BoolExpr[] elements = new BoolExpr[array.Count];
                    for (int i = 0; i < elements.Length; i++)
                        elements[i] = WellFormed(array.ElementType, _context.MkNth(sequence, _context.MkInt(i)), array.ElementAt(i));

                    contents = _context.MkAnd(contents, _context.MkAnd(elements));
                }
            }
            else
            {
                IntExpr index = _context.MkIntConst("elementIndex" + _nextIndex++);
                BoolExpr element = (BoolExpr)WellFormed(type.ElementType!, _context.MkNth(sequence, index)).Simplify();
                contents = length;

                if (!element.IsTrue)
                {
                    BoolExpr inBounds = _context.MkAnd(_context.MkGe(index, _context.MkInt(0)), _context.MkLt(index, _context.MkLength(sequence)));
                    contents = _context.MkAnd(length, _context.MkForall([index], _context.MkImplies(inBounds, element)));
                }
            }
        }

        return _context.MkOr(IsNull(type, value), contents);
    }

    private bool RequiresWellFormed(IrType type)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (_requiresWellFormed.TryGetValue(type, out bool result))
            return result;

        // A nominal record made entirely of unrestricted scalar fields has no
        // extra domain predicate: its datatype constructors already enforce its
        // shape. Determine that once per subtype, without unfolding field paths.
        result = type.Kind is IrTypeKind.Array or IrTypeKind.String || type.CharacterKind == IrCharacterKind.Ascii
            || (type.Kind == IrTypeKind.Record && _records[type.RecordId!.Value].Any(RequiresWellFormed));
        _requiresWellFormed.Add(type, result);
        return result;
    }

    private SeqExpr Unit(uint value) => _context.MkUnit(_context.CharFromBV(_context.MkBV(value, 18)));

    private SeqExpr Text(string text)
    {
        // Build individual encoded units, preserving embedded NULs and unpaired UTF-16
        // surrogates. UTF-8 uses strict encoding and never passes bytes through a decoder.
        SeqExpr[] units;

        if (Encoding == IrTextEncoding.Utf8)
        {
            byte[] bytes = _utf8.GetBytes(text);
            units = bytes.Select(value => Unit(value)).ToArray();
        }
        else
            units = text.Select(value => Unit(value)).ToArray();

        return units.Length == 0 ? _context.MkString(string.Empty) : _context.MkConcat(units);
    }

    private ReExpr TextDomain()
    {
        if (_textDomain != null)
            return _textDomain;

        ReExpr Range(uint lower, uint upper) => _context.MkRange(Unit(lower), Unit(upper));

        ReExpr Byte(uint value) => _context.MkToRe(Unit(value));

        ReExpr continuation = Range(0x80, 0xBF);

        // The UTF-8 language excludes overlong forms, surrogate scalars and values above
        // U+10FFFF. UTF-16 permits every 16-bit code unit, including unpaired surrogates.
        _textDomain = Encoding == IrTextEncoding.Utf16
            ? _context.MkStar(Range(0, 0xFFFF))
            : _context.MkStar(_context.MkUnion(Range(0, 0x7F), _context.MkConcat(Range(0xC2, 0xDF), continuation),
                _context.MkConcat(Byte(0xE0), Range(0xA0, 0xBF), continuation),
                _context.MkConcat(Range(0xE1, 0xEC), continuation, continuation),
                _context.MkConcat(Byte(0xED), Range(0x80, 0x9F), continuation),
                _context.MkConcat(Range(0xEE, 0xEF), continuation, continuation),
                _context.MkConcat(Byte(0xF0), Range(0x90, 0xBF), continuation, continuation),
                _context.MkConcat(Range(0xF1, 0xF3), continuation, continuation, continuation),
                _context.MkConcat(Byte(0xF4), Range(0x80, 0x8F), continuation, continuation)));

        return _textDomain;
    }
}