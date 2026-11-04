# Expression Compilation

Early exits use `System.Linq.Expressions` as a construction format. The expression frontend converts them into typed portable operations. Hash functions are constructed directly in FastData IR and compiled to IL for build-time evaluation; `HashProgramImporter` rebinds that IR into the lookup program. Language backends render the resulting portable operations. See [Hashing](Hashing.md).

`ExpressionSymbolValidator` owns names, lexical scopes, declaration identity, captured-data collisions, and the closed-lambda invariant. `ExpressionProgramLowerer` preserves blocks, assignments, conditions, loops, break/continue, and explicit returns. Validated values retain their source expression and local-read identities. Definite-assignment analysis marks locals requiring defaults, including reads in nested scopes and loops.

A terminal value becomes an explicit return. A terminal assignment remains an assignment followed by a return of its target. Variable-free terminal blocks are flattened in order; blocks with locals retain their scopes. This keeps assignment and return behavior consistent across C#, C++, and Rust.

`ExpressionTranslator` maps that validated program into the portable IR. Captured arrays become IR data with nominal identifiers, and byte access to encoded text becomes a typed byte-read operation. Frontend encoding is explicit: C# uses UTF-16 code units, while C++ and Rust use UTF-8 bytes.

Backend preparation resolves builtins and helpers. Renderers then implement language-specific arithmetic and memory operations while preserving the IR contract. There is no template compiler or raw source escape in the frontend lowering pipeline.

Functional lowering tests live in `FastData.Generator.Tests`; portable semantics are covered in `FastData.Library.Ir.Tests`. Expression tests execute translated loops, continue/break, nested assignments, default locals, and early returns through both the interpreter and compiled C#. The native IR harness compiles and runs real generated hash functions and early exits in all three languages.