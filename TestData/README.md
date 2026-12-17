# Analyzer datasets

Input files for testing the Analyzer pipeline, by hand and in `Src/FastData.Analyzer.UI.Tests/Shell/TestDataEndToEndTests.cs`. Each file holds one value per line. The files are stored in Git LFS and their bytes are exact (see `.gitattributes`): do not let an editor change line endings, byte-order marks, or encodings.

Files that combine several slopes or kinds of value separate them with full-line `#` comment headers, which the importer skips. A blank line follows each header and precedes every header except one at the start of the file:

```text
#
# <first section>
#

<values>

#
# <next section>
#

<values>
```

Generated files come from `Scripts/GenerateAnalyzerTestData.ps1`, which uses fixed seeds.

## Integers

| File                    | Scans as | Exercises                                                                   |
|-------------------------|----------|-----------------------------------------------------------------------------|
| `dense.txt`             | `Byte`   | One consecutive run                                                         |
| `sparse.txt`            | `Int32`  | Powers of two and ten with negatives                                        |
| `skewed.txt`            | `Int16`  | Heavy duplication and outliers                                              |
| `segmented-regimes.txt` | `UInt32` | Seven one-segment regimes; the last two share a model and merge             |
| `large-random.txt`      | `Int32`  | 3,000,000 values: the UI's sampling threshold and parallel segment analysis |

`Models/` holds one 4,096-value segment per integer model, each selected as the model it names: `linear`, `piecewise-linear`, `exponential`, `power-law`, `periodic-gaps`, `dense-ranges`, `bit-pattern`, and `uniform-random`. They scan as `UInt16` or `UInt32`.

## FloatingPoint

| File             | Scans as | Exercises                                                                        |
|------------------|----------|----------------------------------------------------------------------------------|
| `mixed.txt`      | `Double` | Signs, zeros, duplicates, and wide magnitudes; more than 6 digits force `Double` |
| `random-10k.txt` | `Double` | Floating-point radix sorting and segmentation; 16-digit values force `Double`    |

## Strings

| File             | Scans as | Exercises                                       |
|------------------|----------|-------------------------------------------------|
| `structured.txt` | `String` | Shared prefixes, duplicates, and varied lengths |
| `unicode.txt`    | `String` | Many scripts and supplementary-plane emoji      |
| `ids-5k.txt`     | `String` | The ordinal prefix sorter                       |

## EdgeCases

| File                                     | Scans as | Exercises                                                                                 |
|------------------------------------------|----------|-------------------------------------------------------------------------------------------|
| `Integers/int64.txt`                     | `Int64`  | 32-bit, 2^53, and `long` boundaries                                                       |
| `Integers/uint64-high.txt`               | `UInt64` | Values above `long.MaxValue`                                                              |
| `Integers/two-values.txt`                | `Byte`   | The minimum analyzable set                                                                |
| `Integers/single-value.txt`              | `Byte`   | One unique value; analysis must reject it                                                 |
| `FloatingPoint/single.txt`               | `Single` | `float` range limits, a `float` subnormal, and exponent forms                             |
| `FloatingPoint/extremes.txt`             | `Double` | ±`double.MaxValue` (range overflow during normalization), subnormals, `-0.0` beside `0.0` |
| `Strings/normalization.txt`              | `String` | NFC and NFD forms of the same text, which stay distinct under ordinal comparison          |
| `Strings/surrogate-affixes.txt`          | `String` | Common prefix and suffix that end inside a surrogate pair and must be trimmed             |
| `Strings/whitespace-control.txt`         | `String` | Whitespace-only and control values, embedded U+FEFF, and a 10,000-character line          |
| `Import/crlf-blank-lines.txt`            | `Byte`   | CRLF and mixed line endings with blank lines                                              |
| `Import/utf8-bom.txt`                    | `Byte`   | A UTF-8 byte-order mark                                                                   |
| `Import/utf16le-bom.txt`                 | `SByte`  | UTF-16 little-endian transcoding                                                          |
| `Import/utf16be-bom.txt`                 | `SByte`  | UTF-16 big-endian transcoding                                                             |
| `Import/signs-leading-zeros.txt`         | `SByte`  | `+` signs, leading zeroes, and `-0` forcing signed storage                                |
| `Import/whitespace-becomes-string.txt`   | `String` | Untrimmed whitespace turning numeric input into strings                                   |
| `Import/bare-decimal-becomes-string.txt` | `String` | `.5` and `5.` failing the numeric grammar                                                 |