# Import

`FastData.Library.Import` provides encoding detection, line loading, value conversion, and storage-type classification. `FileImportService` combines these operations for file consumers.

## File Operations

| Method                                  | Result                                                                                                                                                                                                                                  |
|-----------------------------------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `ScanAsync`                             | `FileScanResult` containing the absolute path, encoding, selected type, physical-line count, value count, and file length. Empty input and classification failures throw `InvalidDataException`.                                        |
| `ReadValuesAsync<T>(filePath)`          | A typed array collected in one pass without classification; pooled growth buffers are returned on completion or failure.                                                                                                                |
| `ReadValuesAsync<T>(scanResult)`        | An array of converted values. File length is checked before allocation; value count must match the scan.                                                                                                                                |
| `ReadValuesAsync<T>(filePath, handler)` | Converts values in one pass without scanning or allocating a destination array. Returns `DataLoaderResult` with physical-line and value counts.                                                                                         |
| `ReadPreviewLinesAsync`                 | Physical lines, including blank lines, bounded by the requested count and a 1 MiB UTF-8 budget. The budget includes one byte per returned line. Read, decoding, and line-length failures return an empty list; cancellation propagates. |

The streaming overload uses the caller's type and invokes its callback synchronously with each non-empty, non-comment value and its 1-based physical line number. Previously delivered values remain delivered if reading, conversion, or the callback fails. File-length and value-count checks on array loading do not establish content identity.

Preview has a 1 MiB line limit. Normal scanning and loading default to 8 MiB per logical line. Limits exclude LF and one trailing CR.

## Encoding and Ownership

`FileHandler.OpenFileStream` opens an asynchronous, sequential-read file stream with file buffering disabled; downstream readers supply pooled buffers. File-service scans use a 64 KiB buffer, matching the UTF-8 validating stream.

`TranscodeToUTF8` requires a readable, seekable source. It consumes a UTF-8, UTF-16 LE/BE, or UTF-32 LE/BE byte-order mark at the current position. Unmarked input is treated as UTF-8. Invalid byte sequences throw instead of being replaced.

UTF-8 input is validated without transcoding. Other supported encodings are transcoded to UTF-8. The returned stream owns the source. `DataLoader` and `StreamParser` leave their input streams open.

## Lines and Values

LF separates physical lines; one trailing CR is removed. Internal CR bytes and embedded U+FEFF characters are preserved by loading and preview. A final unterminated line counts physically; a trailing LF does not create another line.

`DataLoader.ReadLinesAsync` skips empty logical lines and full-line comments beginning with `#` and invokes its synchronous handler with a `ReadOnlySequence<byte>` and a 1-based physical line number. The sequence is valid only during the callback. `DataLoaderResult` reports physical-line and value counts.

`ValueParser.Parse<T>` supports the eight primitive integer types, `float`, `double`, `char`, and `string`. Numeric conversion uses invariant culture: integers allow a leading sign; floating-point values also allow a decimal point and exponent and must be finite. Full-token `Utf8Parser` fast paths fall back to primitive parsing to preserve accepted formats. Conversion failures include the supplied line number. `char` requires exactly one UTF-16 code unit; supplementary characters require two and are rejected. Strings use strict UTF-8 decoding without whitespace trimming. Classification does not infer `Char`.

## Type Classification

`StreamParser.ParseAsync` scans once from the stream's current position. It expects UTF-8 bytes; encoding validation belongs to `FileHandler`. `ParserConfig` and `DataLoaderConfig` use DataAnnotations to require positive buffer sizes and line-length limits. `DataLoaderConfig` also implements `IValidatableObject` to require `MinimumReadSize` not to exceed `BufferSize`. Configurations are validated before parsing or line loading begins; invalid configurations throw `ValidationException`.

Each numeric line must match:

```text
[sign] digits [ "." digits ] [ ("e" | "E") [sign] digits ]
```

`sign` is `+` or `-`; each `digits` group contains at least one ASCII digit. This classification grammar is stricter than direct floating-point conversion: `.5` and `5.` classify as strings.

- Empty lines and `#` comment lines count physically but do not affect the selected type. Input with no values returns `EmptyInput`. Comments must start in the first column; embedded `#` characters and whitespace in values are preserved. Preview includes comments and empty lines.
- Numeric-grammar violations or non-ASCII bytes select `String` for the entire dataset. Scanning continues through EOF, enforcing the line limit.
- Integer-only input selects the narrowest common integer type. Nonnegative input selects unsigned storage; any negative sign requires signed storage, including negative zero. Leading zeroes do not affect width.
- Floating-point input selects `Single` only when every numeric line, including integer-syntax lines, fits the `Single` range (minimum subnormal through maximum finite value) and has at most 6 meaningful decimal digits (leading and trailing zeros ignored). Otherwise it selects `Double`. Zero is allowed.
- While still in numeric mode, an integer outside the supported 64-bit range is checked against the floating-point range instead. The file then needs floating-point syntax on some line, in any order; without it the scan ends with `IntegerOutOfRange` at the first such line.

`LineTooLong` and `FloatingPointOutOfRange` stop classification and further reads, while `IntegerOutOfRange` is reported after the whole file is read. Check `Status` before using counts: failure counts are partial, not file totals. Successful scans report complete physical-line and value counts.