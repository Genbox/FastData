# Expression Compilation

Early exits are constructed directly in FastData IR through `IEarlyExit.GetCondition`, `EarlyExitPlan`, and `EarlyExitLowerer`. Custom exits use the same IR contract. Hash functions are constructed directly in FastData IR and compiled to IL for build-time evaluation; `HashProgramImporter` rebinds that IR into the lookup program. Language backends render the resulting portable operations. See [Hashing](Hashing.md).

Backend preparation resolves builtins and helpers. Renderers then implement language-specific arithmetic and memory operations while preserving the IR contract. There is no template compiler or raw source escape in the frontend lowering pipeline.

Functional lowering tests live in `FastData.Generator.Tests`; portable semantics are covered in `FastData.Library.Ir.Tests`. The native IR harness compiles and runs real generated hash functions and early exits in all three languages.