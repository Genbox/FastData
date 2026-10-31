using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;
using static Genbox.FastData.Library.Import.Internal.ImportConstants;
using static Genbox.FastData.Library.Import.Internal.RangeClassifier;

namespace Genbox.FastData.Library.Import.Internal;

internal struct ParserState(ParserConfig config, byte[] prefix)
{
    private const int ExponentClampMargin = 1024;

    // A float round-trips every decimal value with at most 6 significant digits.
    private const int SingleDecimalDigits = 6;

    private readonly ParserConfig _config = config;
    private readonly byte[] _prefix = prefix;

    private ParserStatus _status = ParserStatus.Success;
    private long _physicalLineCount;
    private long _valueCount;
    private long _errorLine;
    private long _firstUnrepresentableIntegerLine;
    private int _currentLogicalLineLength;
    private bool _pendingCarriageReturn;
    private bool _isComment;

    // Per-line numeric state survives input-buffer boundaries and resets after each delimiter.
    private NumericLineState _numericLine;

    // File-wide candidates only widen, while floating-point eligibility only narrows.
    private bool _sawFloatingPointSyntax;
    private bool _requiresSignedIntegerStorage;
    private IntegerWidth _requiredSignedWidth = IntegerWidth.Bits8;
    private IntegerWidth _requiredUnsignedWidth = IntegerWidth.Bits8;
    private bool _allFitSingleRange = true;
    private bool _allSingleExact = true;
    private bool _isString;

    internal readonly bool HasHardError => _status != ParserStatus.Success;

    internal bool Consume(ReadOnlySpan<byte> input)
    {
        if (_isString)
            return ConsumeStringBytes(input);

        int offset = 0;
        ParserOutcome outcome = ParserOutcome.ContinueNumeric;

        while (offset < input.Length)
        {
            if (_isComment || (_currentLogicalLineLength == 0 && !_pendingCarriageReturn && input[offset] == (byte)'#'))
            {
                _isComment = true;
                ReadOnlySpan<byte> comment = input[offset..];
                int lineFeedIndex = comment.IndexOf(LineFeed);
                if (lineFeedIndex < 0)
                    return AppendStringBytes(comment);

                if (!AppendStringBytes(comment[..lineFeedIndex]))
                    return false;

                CompleteStringLine();
                offset += lineFeedIndex + 1;
                continue;
            }

            // IndexOfAnyExceptInRange is vectorized, so digit runs are skipped in bulk.
            ReadOnlySpan<byte> remaining = input[offset..];
            int digitCount = remaining.IndexOfAnyExceptInRange((byte)'0', (byte)'9');

            if (digitCount < 0)
                digitCount = remaining.Length;

            if (digitCount != 0)
            {
                outcome = ConsumeDigitRun(remaining[..digitCount]);
                if (outcome != ParserOutcome.ContinueNumeric)
                    break;

                offset += digitCount;
                if (offset == input.Length)
                    break;
            }

            outcome = ConsumeNonDigit(input[offset]);
            if (outcome != ParserOutcome.ContinueNumeric)
                break;

            offset++;
        }

        // A switch leaves the deciding bytes unconsumed, so the string path accounts for them and any pending CR.
        return outcome switch
        {
            ParserOutcome.HardError => false,
            ParserOutcome.SwitchToString => ConsumeStringBytes(input[offset..]),
            _ => true
        };
    }

    private ParserOutcome ConsumeDigitRun(ReadOnlySpan<byte> digits)
    {
        // Digits after a CR make it internal, which numeric grammar does not allow.
        if (_pendingCarriageReturn)
            return SwitchToString();

        if (!TryAddLogicalLength(digits.Length))
            return ParserOutcome.HardError;

        switch (_numericLine.State)
        {
            case ParseState.Start:
            case ParseState.Sign:
            case ParseState.IntegerDigits:
                ConsumeMantissaDigits(digits);
                _numericLine.State = ParseState.IntegerDigits;
                break;
            case ParseState.DecimalAfterInteger:
            case ParseState.FractionDigits:
                _numericLine.FractionDigitCount += digits.Length;
                ConsumeMantissaDigits(digits);
                _numericLine.State = ParseState.FractionDigits;
                break;
            case ParseState.ExponentMarker:
            case ParseState.ExponentSign:
            case ParseState.ExponentDigits:
                ConsumeExponentDigits(digits);
                _numericLine.State = ParseState.ExponentDigits;
                break;
        }

        return ParserOutcome.ContinueNumeric;
    }

    private ParserOutcome ConsumeNonDigit(byte value)
    {
        if (value == LineFeed)
            return CompleteNumericLine();

        // The previous CR is internal rather than the one trailing CR excluded from the logical line.
        if (_pendingCarriageReturn)
            return SwitchToString();

        if (value == CarriageReturn)
        {
            // Delay accounting until LF, EOF, or another byte determines whether this CR is trailing.
            _pendingCarriageReturn = true;
            return ParserOutcome.ContinueNumeric;
        }

        // Numeric grammar recognizes its ASCII structural bytes directly. Everything else is text.
        ParserOutcome outcome = value switch
        {
            (byte)'.' => ConsumeDecimalPoint(),
            (byte)'e' or (byte)'E' => ConsumeExponentMarker(),
            (byte)'+' or (byte)'-' => ConsumeSign(value == (byte)'-'),
            _ => SwitchToString()
        };

        return outcome == ParserOutcome.ContinueNumeric && !TryAddLogicalLength(1) ? ParserOutcome.HardError : outcome;
    }

    private bool ConsumeStringBytes(ReadOnlySpan<byte> input)
    {
        while (!input.IsEmpty)
        {
            int lineFeedIndex = input.IndexOf(LineFeed);

            if (lineFeedIndex < 0)
                return AppendStringBytes(input);

            if (!AppendStringBytes(input[..lineFeedIndex]))
                return false;

            CompleteStringLine();
            input = input[(lineFeedIndex + 1)..];
        }

        return true;
    }

    internal void CompleteInput()
    {
        if (HasHardError || (_currentLogicalLineLength == 0 && !_pendingCarriageReturn))
            return;

        if (_isString || _isComment || CompleteNumericLine() == ParserOutcome.SwitchToString)
            CompleteStringLine();
    }

    internal readonly ParserResult CreateResult()
    {
        if (HasHardError)
            return new ParserResult(_status, StorageType.None, _physicalLineCount, _valueCount, _errorLine);

        if (_valueCount == 0)
            return new ParserResult(ParserStatus.EmptyInput, StorageType.None, _physicalLineCount, 0, 0);

        if (_isString)
            return new ParserResult(ParserStatus.Success, StorageType.String, _physicalLineCount, _valueCount, 0);

        // An integer without any common integer type is only valid when the file turns out to be floating-point.
        if (!_sawFloatingPointSyntax && _firstUnrepresentableIntegerLine != 0)
            return new ParserResult(ParserStatus.IntegerOutOfRange, StorageType.None, _physicalLineCount, _valueCount, _firstUnrepresentableIntegerLine);

        // Floating-point storage selects Single only when every value fits its range and has at most 6 meaningful digits.
        StorageType selected;
        if (_sawFloatingPointSyntax)
            selected = _allFitSingleRange && _allSingleExact ? StorageType.Single : StorageType.Double;
        else
            selected = SelectIntegerType(_requiredSignedWidth, _requiredUnsignedWidth, _requiresSignedIntegerStorage);

        return new ParserResult(ParserStatus.Success, selected, _physicalLineCount, _valueCount, 0);
    }

    private bool AppendStringBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return true;

        if (_currentLogicalLineLength == 0 && !_pendingCarriageReturn && bytes[0] == (byte)'#')
            _isComment = true;

        if (_pendingCarriageReturn)
        {
            if (!TryAddLogicalLength(1))
                return false;

            _pendingCarriageReturn = false;
        }

        bool endsWithCarriageReturn = bytes[^1] == CarriageReturn;
        int logicalLength = bytes.Length - (endsWithCarriageReturn ? 1 : 0);

        if (!TryAddLogicalLength(logicalLength))
            return false;

        _pendingCarriageReturn = endsWithCarriageReturn;
        return true;
    }

    private bool TryAddLogicalLength(int amount)
    {
        if (amount > _config.MaximumLineLength - _currentLogicalLineLength)
        {
            Fail(ParserStatus.LineTooLong, checked(_physicalLineCount + 1));
            return false;
        }

        _currentLogicalLineLength += amount;
        return true;
    }

    private ParserOutcome ConsumeDecimalPoint()
    {
        if (_numericLine.State != ParseState.IntegerDigits)
            return SwitchToString();

        _numericLine.State = ParseState.DecimalAfterInteger;
        return ParserOutcome.ContinueNumeric;
    }

    private ParserOutcome ConsumeExponentMarker()
    {
        if (_numericLine.State is not (ParseState.IntegerDigits or ParseState.FractionDigits))
            return SwitchToString();

        _numericLine.State = ParseState.ExponentMarker;
        return ParserOutcome.ContinueNumeric;
    }

    private ParserOutcome ConsumeSign(bool negative)
    {
        switch (_numericLine.State)
        {
            case ParseState.Start:
                _numericLine.Negative = negative;
                _numericLine.State = ParseState.Sign;
                return ParserOutcome.ContinueNumeric;
            case ParseState.ExponentMarker:
                _numericLine.ExponentNegative = negative;
                _numericLine.State = ParseState.ExponentSign;
                return ParserOutcome.ContinueNumeric;
            default:
                return SwitchToString();
        }
    }

    private void ConsumeMantissaDigits(ReadOnlySpan<byte> digits)
    {
        int significantStart = 0;

        // Leading zeroes do not affect magnitude width or the meaningful precision budget.
        if (_numericLine.SignificantDigitCount == 0)
        {
            significantStart = digits.IndexOfAnyExcept((byte)'0');

            if (significantStart < 0)
                return;
        }

        ReadOnlySpan<byte> significant = digits[significantStart..];
        int previousCount = _numericLine.SignificantDigitCount;
        _numericLine.SignificantDigitCount += significant.Length;
        int lastNonZero = significant.LastIndexOfAnyExcept((byte)'0');

        if (lastNonZero >= 0)
            _numericLine.MeaningfulDigitCount = previousCount + lastNonZero + 1;

        // Exact boundary tests need only the prefix of the longest floating-point boundary.
        int copyLength = Math.Min(significant.Length,
            FloatingBoundaryPrefixCapacity - _numericLine.StoredPrefixLength);

        if (copyLength > 0)
        {
            significant[..copyLength].CopyTo(_prefix.AsSpan(_numericLine.StoredPrefixLength));
            _numericLine.StoredPrefixLength += copyLength;
        }
    }

    private void ConsumeExponentDigits(ReadOnlySpan<byte> digits)
    {
        if (_numericLine.ExponentMagnitude == 0)
        {
            int firstNonZero = digits.IndexOfAnyExcept((byte)'0');

            if (firstNonZero < 0)
                return;

            digits = digits[firstNonZero..];
        }

        long magnitude = _numericLine.ExponentMagnitude;
        long exponentClamp = (long)_config.MaximumLineLength + ExponentClampMargin;

        // The clamp is at most int.MaxValue + 1024, so magnitude * 10 + digit stays below 22 billion.
        for (int i = 0; i < digits.Length && magnitude < exponentClamp; i++)
        {
            int digit = digits[i] - (byte)'0';
            magnitude = Math.Min((magnitude * 10) + digit, exponentClamp);
        }

        _numericLine.ExponentMagnitude = magnitude;
    }

    private ParserOutcome CompleteNumericLine()
    {
        bool isEmpty = _currentLogicalLineLength == 0;

        // An incomplete token is text; the string path completes and counts this line.
        if (!isEmpty && _numericLine.State is not (ParseState.IntegerDigits or ParseState.FractionDigits or ParseState.ExponentDigits))
            return SwitchToString();

        _physicalLineCount++;

        if (!isEmpty)
        {
            _valueCount++;
            ClassifyLine();

            if (HasHardError)
                return ParserOutcome.HardError;
        }

        ResetLine();
        return ParserOutcome.ContinueNumeric;
    }

    private void CompleteStringLine()
    {
        _pendingCarriageReturn = false;
        _physicalLineCount++;

        if (_currentLogicalLineLength != 0 && !_isComment)
            _valueCount++;

        ResetLine();
    }

    private void ClassifyLine()
    {
        bool isZero = _numericLine.SignificantDigitCount == 0;
        bool isFloatingPoint = _numericLine.State != ParseState.IntegerDigits;

        if (_numericLine.MeaningfulDigitCount > SingleDecimalDigits)
            _allSingleExact = false;

        if (isFloatingPoint)
        {
            UpdateFloatingPointRange(isZero);
            _sawFloatingPointSyntax = true;
            return;
        }

        ClassifyIntegerLine(isZero);
    }

    private void ClassifyIntegerLine(bool isZero)
    {
        if (_numericLine.Negative)
            _requiresSignedIntegerStorage = true;

        if (!isZero)
        {
            ReadOnlySpan<byte> digits = _prefix.AsSpan(0, _numericLine.StoredPrefixLength);
            int digitCount = _numericLine.SignificantDigitCount;
            IntegerWidth signedWidth = GetRequiredSignedWidth(digits, digitCount, _numericLine.Negative);

            if (signedWidth > _requiredSignedWidth)
                _requiredSignedWidth = signedWidth;

            if (!_requiresSignedIntegerStorage)
            {
                IntegerWidth unsignedWidth = GetRequiredUnsignedWidth(digits, digitCount);

                if (unsignedWidth > _requiredUnsignedWidth)
                    _requiredUnsignedWidth = unsignedWidth;
            }
        }

        if (HasCommonIntegerType(_requiredSignedWidth, _requiredUnsignedWidth, _requiresSignedIntegerStorage))
            return;

        // Whether such an integer is accepted depends on the whole file, so only the first one is remembered until the end.
        if (!_sawFloatingPointSyntax && _firstUnrepresentableIntegerLine == 0)
            _firstUnrepresentableIntegerLine = _physicalLineCount;

        UpdateFloatingPointRange(isZero);
    }

    private void UpdateFloatingPointRange(bool isZero)
    {
        if (isZero)
            return;

        ReadOnlySpan<byte> significandPrefix = _prefix.AsSpan(0, _numericLine.StoredPrefixLength);
        long scientificExponent = GetScientificExponent(_numericLine.SignificantDigitCount, _numericLine.FractionDigitCount, _numericLine.ExponentNegative, _numericLine.ExponentMagnitude);

        if (_allFitSingleRange)
            _allFitSingleRange = FitsSingleRange(significandPrefix, _numericLine.MeaningfulDigitCount, scientificExponent);

        if (!_allFitSingleRange && !FitsDoubleRange(significandPrefix, _numericLine.MeaningfulDigitCount, scientificExponent))
            Fail(ParserStatus.FloatingPointOutOfRange, _physicalLineCount);
    }

    private ParserOutcome SwitchToString()
    {
        _isString = true;
        return ParserOutcome.SwitchToString;
    }

    private void ResetLine()
    {
        _currentLogicalLineLength = 0;
        _pendingCarriageReturn = false;
        _numericLine = default;
        _isComment = false;
    }

    private void Fail(ParserStatus status, long errorLine)
    {
        _status = status;
        _errorLine = errorLine;
    }

    private enum ParserOutcome : byte
    {
        ContinueNumeric,
        SwitchToString,
        HardError
    }

    private enum ParseState : byte
    {
        Start,
        Sign,
        IntegerDigits,
        DecimalAfterInteger,
        FractionDigits,
        ExponentMarker,
        ExponentSign,
        ExponentDigits
    }

    private struct NumericLineState
    {
        internal ParseState State;
        internal bool Negative;
        internal int SignificantDigitCount;
        internal int MeaningfulDigitCount;
        internal int StoredPrefixLength;
        internal int FractionDigitCount;
        internal bool ExponentNegative;
        internal long ExponentMagnitude;
    }
}