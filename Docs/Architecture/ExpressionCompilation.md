# Expression Compilation

Early exits are constructed directly in FastData IR through `IEarlyExit.GetCondition`, `EarlyExitPlan`, and `EarlyExitLowerer`. Custom exits use the same IR contract. Hash functions are constructed directly in FastData IR and compiled to IL for build-time evaluation; `HashProgramImporter` rebinds that IR into the lookup program. Language backends render the resulting portable operations. See [Hashing](Hashing.md).

Backend preparation resolves builtins and helpers. Renderers then implement language-specific arithmetic and memory operations while preserving the IR contract. There is no template compiler or raw source escape in the frontend lowering pipeline.

Functional lowering tests live in `FastData.Generator.Tests`; portable semantics are covered in `FastData.Library.Ir.Tests`. The native IR harness compiles and runs real generated hash functions and early exits in all three languages.

Shared preparation keeps referenced data, exports, and public lookup storage. Data IDs and names stay stable. Directly supplied IR keeps all declarations.

## Generic IR optimization

`IrOptimizer` in `FastData.Library.Ir.Optimization` optimizes an `IrProgram` or standalone `IrFunction`. `Simplify` reduces a standalone expression without introducing locals. Optimization preserves signatures, data, records, and the input's immutable ownership contract. Parameters and the function's own locals keep their variable IDs. Optimizer-created temporaries are appended after them, and the temporaries that survive are renumbered densely, so a temporary's ID is not stable across optimizer versions and unused ones disappear. Unchanged nodes are retained.

Hash generators build raw IR through `HashBuildContext`. Its completion stage runs the generic optimizer before counting nodes/operations, fitness evaluation, compilation, and benchmarking. The same optimized hash is imported into lookup IR. `CodeGenerator` optimizes complete lookup programs before backend preparation, covering generated structures and directly supplied lookup programs as well.

The reduction families from the expression-tree optimizer are supported in their IR forms: literal and conversion folding; arithmetic, bitwise, and shift identities; unsigned constant reassociation; constant/self/extreme-value comparisons; duplicate/opposing conditions and comparison ranges; Boolean identities, annihilation, idempotence, complements, absorption, association, gathering, factoring, distribution, De Morgan, double negation, and tree balancing. A bounded reduced ordered decision diagram handles Boolean algebra. Constant branches and Boolean-returning conditionals are simplified as statements. CLR member/initializer/conditional expression nodes have no direct IR counterpart: immutable literal fields and array elements are folded, while value selection remains statement based.

The reducer avoids reassociating signed arithmetic and preserves NaN behavior and text encoding. Rewrites that drop or reorder evaluation require pure, total work. `IrValueRange` caches conservative bounds for shift counts, divisors, and signed results. It also tracks integral conversions and constant unsigned offsets that fit one interval. Proven bounds can fold comparisons. The reducer balances short-circuit chains, keeps required evaluations of shared nodes, groups comparable bounds, and drops unreachable terms. `BooleanAtomLimit` and `BooleanNodeLimit` bound algebraic minimization.

CSE uses structural expression identity within each eager evaluation region, introducing temporary assignments for repeated computations of at least two operations (conversions are free and calls always qualify), so a repeated cast or single addition is recomputed rather than stored. This statement-local CSE never reuses a temporary across statements or iterations; the cross-statement pass below reuses stored values. Short-circuit operands retain their guards; condition temporaries for loops are recomputed at every test, including after `continue`. Unknown extension expressions remain opaque. Operands of commutative operations are canonical in two ways. The reducer moves a literal to the right of integral `Add`, `Multiply`, `And`, `Or` and `Xor` and of any `Equal` or `NotEqual`, and swaps a literal-left ordered comparison with its operator reversed (`3 < x` becomes `x > 3`); ordered floating-point comparisons are left alone. Interning treats `op(a, b)` and `op(b, a)` as one node when both operands are discardable and neither is a literal, so `x * 3 + y` and `y + x * 3` share a temporary. Operands that may trap or have effects keep their order and identity.

The shared optimizer can replace a bounded bitmap with equality or masked equality. It can remove gap checks when the bitmap already rejects the gap. Range propagation uses a successful masked equality to recover bounds.

The optimizer runs statement reduction, forward propagation and reuse, range propagation, loop-invariant hoisting, and dead-store elimination for up to four rounds or until the body stabilizes. Passes share block summaries. Unused temporaries are then removed and the rest renumbered.

- Forward propagation and reuse. The pass tracks scalar copies and reusable computations together. Writes invalidate facts that depend on the assigned variable. Nested blocks inherit those facts and discard local changes on exit.
- Range propagation. Comparisons and bitmap tests refine bounds along each path. Assignments replace facts, and loop writes invalidate them at the header and exit. Proven bounds can fold comparisons and values.
- Loop-invariant code motion. The pass hoists sufficiently costly, pure and total expressions whose inputs stay unchanged in the loop. Unknown effects in the loop prevent call hoisting. Inner loops run through the pass first.
- Dead-store elimination. Reads follow reaching definitions through branches and loops. The pass removes unread local stores of pure and total expressions, while preserving parameter stores.

Statement-local CSE materializes a partial expression into a temporary only when no partial work remains inline ahead of it. The passes never reorder evaluation, and expressions that are not pure are never copied, merged or moved, and only pure and total expressions are ever hoisted out of a loop. A differential fuzzer (`IrOptimizerFuzzTests`) compares results, traps and the order of unknown calls before and after optimization on random programs that reassign variables across statements, branches and loops.

External calls are conservative by default. `IrOptimizerOptions.FunctionEffects` supplies `IrFunctionEffects.Pure` for deterministic, effect-free functions whose reads remain stable during expression evaluation. `Pure | Total` additionally promises termination without exceptions for every argument, allowing evaluation to be removed or reordered. Defined functions are analyzed from their bodies; recursion is conservative. Unknown effects prevent sharing and hoisting within the affected eager region. Hash read helpers and lookup builtins declare purity without totality, preserving their access preconditions.

```csharp
IrOptimizerOptions options = new IrOptimizerOptions
{
    FunctionEffects = id => IsKnownRead(id) ? IrFunctionEffects.Pure : IrFunctionEffects.None
};
IrProgram optimized = IrOptimizer.Optimize(rawProgram, options);
```

Optimizer tests check IR shape and equivalence. The Boolean suite checks 20,000 expressions and snapshots the first eight in `Src/FastData.Library.Ir.Tests/Verify/IrOptimizer`.