# Analysis architecture

`FastData.Library.Analysis` turns typed arrays into statistical reports for static key sets. Its pipeline sorts and deduplicates the values, analyzes the unique keys, and groups compatible integer segments into regions. Each unique key has equal weight; source order and occurrence frequencies are discarded.

The supported types are the eight primitive integers, `Single`, `Double`, and `String`, identified by their `TypeCode`. Analysis works only on in-memory data and does not depend on [Import](Import.md), which owns file decoding, scanning, line loading, and value parsing. Callers that analyze files combine the two.

## Loading and preparation

`AnalyzerAnalysisService` coordinates the pipeline. It accepts optional analysis, segmentation, and merge configurations, using defaults when omitted.

To analyze a file, scan it with Import's `FileImportService.ScanAsync`, which returns the path, encoding, detected type, physical-line count, value count, and byte length in a `FileScanResult`. Then call `AnalyzerAnalysisService.EnsureFitsMemoryBudget` with the type, value count, and byte length, load the values with `FileImportService.ReadValuesAsync(scanResult, storageType)`, and pass the array to `AnalyzeValues`. The requested type can differ from the detected type, provided every value parses as the requested type. Import detects changes to the file length or value count between scanning and loading.

`EnsureFitsMemoryBudget` compares a conservative peak-memory estimate with `AnalyzerAnalysisConfig.PeakMemoryBudgetBytes`. The estimate includes typed arrays, sorting storage, and working allowances. The default budget is one quarter of GC-reported available memory, raised toward 128 MiB without exceeding that availability, or 512 MiB when availability is unknown. This is an admission check, not a runtime memory cap; callers with an existing array can skip it.

Analysis methods accept cancellation tokens; `AnalyzeValues` performs synchronous CPU work, so UI callers must schedule it off the UI thread.

### Prepared input

`AnalyzeValues` consumes the supplied array through `DatasetPreparer.Prepare`, which sorts and compacts it in place. The returned `PreparedDataset<T>` retains input, unique, and duplicate counts. Its unique array aliases the input when no duplicates exist; otherwise, the compacted prefix is copied to an exact-size array. Callers must treat the original array as consumed.

The service requires at least two unique values. The built-in analyzers expect strictly ascending, unique input, with finite `float` and `double` values and non-null strings ordered by `StringComparer.Ordinal`. Direct analyzer calls rely on these preconditions and do not repeat preparation or check every value.

## Analysis and model selection

Preparation feeds a domain-specific analyzer:

| Analyzer           | Report contents                                                                                                                      |
|--------------------|--------------------------------------------------------------------------------------------------------------------------------------|
| `IntAnalyzer<T>`   | Value statistics, gaps, consecutive ranges, distribution, bit counts, curve fits, rank prediction, and storage estimates             |
| `FloatAnalyzer<T>` | Value statistics, normalized gaps, distribution, curve fits, and rank prediction                                                     |
| `StringAnalyzer`   | Ordinal endpoints; UTF-16, UTF-8, and Unicode scalar lengths; sparse length frequencies; character classes; common prefix and suffix |

Numeric analyzers provide whole-set `Analyze` methods and implement `IDataAnalyzer<TValue, TSegmentReport>` for segment analysis. Strings are analyzed as one complete set; common affixes use UTF-16 lengths without splitting surrogate pairs.

Numeric reports include mean and median. Floating-point means sum binary significands exactly before a single ties-to-even rounding to `double`. Floating normalization handles overflowing endpoint ranges while preserving finite adjacent differences where possible.

Integer gap entropy retains exact frequencies through 256 distinct gaps, then switches to 4,096 deterministic hash buckets; reports identify the estimation mode. Floating gap entropy uses mean-relative buckets and a second pass over the source gaps. Shared equal-range buckets provide occupancy and entropy statistics.

`IntStructureClassifier` separately describes spatial spread, gap pattern, range structure, and bit properties. These properties can overlap and remain independent of the selected model.

### Heuristic recognition

Integer candidates are Linear, PiecewiseLinear, Exponential, PowerLaw, UniformRandom, BitPattern, DenseRanges, and PeriodicGaps. Floating-point candidates are Linear, Exponential, PowerLaw, and UniformRandom. Domain-specific scorers produce a `ModelFitSet` in canonical model order.

| Member              | Meaning                                                                                           |
|---------------------|---------------------------------------------------------------------------------------------------|
| `Score`             | Heuristic fit score clamped to [0, 1]                                                             |
| `RecognitionScore`  | `Score * n / (n + 2)`, where `n` is the supporting sample count                                   |
| `SelectedModel`     | Strongest candidate meeting the inclusive 0.65 recognition threshold, or `Other` with zero scores |
| `BestCandidate`     | Strongest candidate before applying that threshold                                                |
| `RecognitionMargin` | Nonnegative recognition-score gap between the best candidate and its strongest competitor         |

Near ties in recognition score use the undamped score; exact ties retain the earlier candidate. Scores and margins are heuristic evidence, not probabilities, calibrated confidence, or statistical significance. `Other` means no supported family qualified.

### Curve and distribution evidence

Linear, exponential, and power-law fits are checked against normalized value coordinates. Reports expose sample count, RMS error, maximum absolute error, and maximum absolute cumulative signed residual divided by the sample count. Zero samples means no residual measurement is available for that fit.

Residual quality is the minimum of `clamp(1 - RMS / 0.05)`, `clamp(1 - maxError / 0.10)`, and `clamp(1 - cumulativeError / 0.02)`, with each clamp restricted to [0, 1]. Scorers combine these approximation tolerances with model-specific shape evidence and sample damping.

Exponential fitting supports shifted and concave growth. Integer curve fitting considers raw, offset, and endpoint-normalized variants where applicable. Floating-point power-law fitting can refine an already selected candidate, accepting it only when full-data RMS error decreases and neither residual quality nor the power-law score decreases.

Uniform-random recognition also requires maximum normalized rank/value deviation at most `1.63 / sqrt(n)` and bucket occupancy dispersion at most 2. Gap entropy and progression evidence further constrain the score. These checks use observed endpoints and may describe discrete domains; they are heuristic shape checks rather than a formal statistical test.

### Rank and storage evidence

`RankPrediction` fits stored-key index from normalized value independently of model selection. `PredictIndex` rounds ties to even and clamps to valid indexes. Mean and maximum absolute errors are measured on every stored key in index positions. These measurements do not bound absent queries or future data; membership checks still require equality verification.

Integer reports also compare four payload layouts through `Storage`:

| Estimate                | Layout                                                                       |
|-------------------------|------------------------------------------------------------------------------|
| `RawKeysBytes`          | One source-width key per unique value                                        |
| `BitmapBytes`           | Base key plus one bit per integer in the inclusive endpoint domain           |
| `RangeTableBytes`       | Two source-width endpoints per maximal consecutive run, including singletons |
| `PackedOffsetKeysBytes` | Base key plus bit-packed offsets sized to the endpoint range                 |

Estimates exclude object headers, alignment, count/type metadata, associated values, and generated code. They compare layouts without predicting actual generated size or lookup speed.

## Segments and regions

Alongside whole-set numeric analysis, the service produces local reports through `DataAnalyzer.Analyze`. Each strategy receives the complete prepared input, segment index, start index, length, and cancellation token. This permits boundary inspection without copying segments. A strategy instance must support concurrent calls.

`SegmentPlanner` divides input into fixed-size segments. A remainder of at least 256 values becomes a separate segment; a shorter remainder joins the preceding segment. Report `EndIndex` values are exclusive. The service omits segmentation below 256 unique values and reuses a single full segment as the overall report. With multiple segments, overall analysis is calculated separately and may run alongside segment analysis.

`SegmentAnalysisConfig` defaults to 4,096 values per segment, parallel analysis from 65,536 values, and runtime-selected parallelism. The service receives the segment size explicitly. Parallel segment execution requires multiple segments, the configured minimum value count, and a degree of parallelism other than one; reports remain ordered by segment index. `SegmentPlanner.Recommend` chooses sizes between 256 and 1,048,576 without capping explicitly configured sizes.

### Integer merging

The service passes integer segments to `SegmentMerger`; floating-point segments remain separate. The merger accepts a non-empty contiguous sequence and removes boundaries between segments with the same selected model when weighted similarity meets `SegmentMergeConfig.MergeThreshold` (default 0.75). Similarity combines recognition strength, fit quality, gap scales, density, entropy, and boundary continuity.

Merging is single-link: boundaries are judged from their original neighboring segments, so a region's endpoints need not be mutually similar. `AbsorbIsolatedSegments`, enabled by default, also allows a one-segment region between compatible neighbors to be absorbed. Overlapping candidates are processed left to right.

Merged regions are not re-fitted. Their average and minimum recognition scores use each member segment's candidate for the region's model, weighted equally per segment. `Other` regions have zero scores. `SegmentSummaryAnalyzer` then summarizes integer regions or floating-point segments: recognition averages weight the supplied reports equally, while the dominant model is weighted by represented value count.

## Returned results

Every `AnalyzerAnalysisResult` exposes the actual storage type, capabilities, and prepared dataset, together with domain-specific reports:

| Result                                   | Additional data                                                              |
|------------------------------------------|------------------------------------------------------------------------------|
| `IntegerAnalyzerAnalysisResult<T>`       | Overall analysis, segment reports, merged regions, and merged-region summary |
| `FloatingPointAnalyzerAnalysisResult<T>` | Overall analysis, segment reports, and segment summary                       |
| `StringAnalyzerAnalysisResult`           | Whole-set string analysis                                                    |

`AnalyzerTypeMetadata` maps concrete storage types to categories, primitive widths, and segment/bit capabilities. Integer results support both segmentation and bits; floating-point results support segmentation; strings support neither. `None` and `Char` are not concrete Analyzer types.

## Project layout and verification

`Orchestration/` connects the pipeline, `Data/` prepares arrays, `Analysis/` contains analyzers and reports, `Segments/` plans and merges segments, and `Metadata/` defines type capabilities.

`FastData.Library.Analysis.Tests` covers preparation, statistics, model selection, segmentation, and merging. `FastData.Library.Analysis.Benchmarks` measures preparation, integer and floating-point analysis, histograms, and orchestration. File loading and parsing benchmarks belong to `FastData.Library.Import.Benchmarks`.