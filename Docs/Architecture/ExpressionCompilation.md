# Expression Compilation

Early exits are constructed directly in FastData IR through `IEarlyExit.GetCondition`, `EarlyExitPlan`, and `EarlyExitLowerer`. Custom exits use the same IR contract. Hash functions are constructed directly in FastData IR and compiled to IL for build-time evaluation; `HashProgramImporter` rebinds that IR into the lookup program. Language backends render the resulting portable operations. See [Hashing](Hashing.md).

Backend preparation resolves builtins and helpers. Renderers then implement language-specific arithmetic and memory operations while preserving the IR contract. There is no template compiler or raw source escape in the frontend lowering pipeline.

Functional lowering tests live in `FastData.Generator.Tests`; portable semantics are covered in `FastData.Library.Ir.Tests`. The native IR harness compiles and runs real generated hash functions and early exits in all three languages.

## Generic IR optimization

`IrOptimizer` in `FastData.Library.Ir.Optimization` optimizes an `IrProgram` or standalone `IrFunction`. `Simplify` reduces a standalone expression without introducing locals. Optimization preserves signatures, declaration IDs, data, records, and the input's immutable ownership contract. Unchanged nodes are retained; temporary locals are appended.

Hash generators build raw IR through `HashBuildContext`. Its completion stage runs the generic optimizer before counting nodes/operations, fitness evaluation, compilation, and benchmarking. The same optimized hash is imported into lookup IR. `CodeGenerator` optimizes complete lookup programs before backend preparation, covering generated structures and directly supplied lookup programs as well.

The reduction families from the expression-tree optimizer are supported in their IR forms: literal and conversion folding; arithmetic, bitwise, and shift identities; unsigned constant reassociation; constant/self/extreme-value comparisons; duplicate/opposing conditions and comparison ranges; Boolean identities, annihilation, idempotence, complements, absorption, association, gathering, factoring, distribution, De Morgan, double negation, and tree balancing. A bounded reduced ordered decision diagram handles Boolean algebra. Constant branches and Boolean-returning conditionals are simplified as statements. CLR member/initializer/conditional expression nodes have no direct IR counterpart: immutable literal fields and array elements are folded, while value selection remains statement based.

Signed arithmetic is not reassociated, floating-point ordering retains NaN semantics, and string constant comparisons use the program's encoding. Boolean transformations that remove or reorder evaluation require pure, total operands. Identity rewrites that drop an operation, such as `0 << n` or `x < x`, also require the operation itself to be total, so variable shift counts are folded only when masked below the operand width, and ordered string self-comparisons are kept because they trap on null. Short-circuit chains deeper than 16 levels are flattened iteratively and rebuilt balanced before reduction, which keeps long chains near-linear and avoids deep recursion; terms after a constant annihilator are dropped. `BooleanAtomLimit` and `BooleanNodeLimit` bound algebraic minimization; expressions exceeding these limits still receive local reductions and balancing.

CSE uses structural expression identity within each eager evaluation region, introducing temporary assignments for repeated computations of at least two operations (conversions are free and calls always qualify), so a repeated cast or single addition is recomputed rather than stored. It never reuses a temporary across statements or iterations. Short-circuit operands retain their guards; condition temporaries for loops are recomputed at every test, including after `continue`. Unknown extension expressions remain opaque. Operands of commutative operations are canonical in two ways. The reducer moves a literal to the right of integral `Add`, `Multiply`, `And`, `Or` and `Xor` and of any `Equal` or `NotEqual`, and swaps a literal-left ordered comparison with its operator reversed (`3 < x` becomes `x > 3`); ordered floating-point comparisons are left alone. Interning treats `op(a, b)` and `op(b, a)` as one node when both operands are discardable and neither is a literal, so `x * 3 + y` and `y + x * 3` share a temporary. Operands that may trap or have effects keep their order and identity.

External calls are conservative by default. `IrOptimizerOptions.FunctionEffects` supplies `IrFunctionEffects.Pure` for deterministic, effect-free functions whose reads remain stable during expression evaluation. `Pure | Total` additionally promises termination without exceptions for every argument, allowing evaluation to be removed or reordered. Defined functions are analyzed from their bodies; recursion is conservative. Unknown effects prevent sharing and hoisting within the affected eager region. Hash read helpers and lookup builtins declare purity without totality, preserving their access preconditions.

```csharp
IrOptimizerOptions options = new IrOptimizerOptions
{
    FunctionEffects = id => IsKnownRead(id) ? IrFunctionEffects.Pure : IrFunctionEffects.None
};
IrProgram optimized = IrOptimizer.Optimize(rawProgram, options);
```

Optimizer tests retain their structural and semantic assertions and also verify readable before/after IR snapshots in `Src/FastData.Library.Ir.Tests/Verify/IrOptimizer`. Each named case has its own `.verified.txt` file; parameterized cases include the case name in the filename. Function and program snapshots include declarations, temporary assignments, branches, and loops so CSE placement can be reviewed. The randomized Boolean suite checks all 20,000 expressions and snapshots the first eight seeded examples in one file.