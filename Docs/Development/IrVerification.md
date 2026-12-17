# Verifying IR optimizations

The IR test project uses Z3 to compare original and optimized programs. Expression tests compare values and traps. Function tests also model execution order and observable external calls.

Run the IR suite from the repository root.

```powershell
dotnet test --project Src/FastData.Library.Ir.Tests/FastData.Library.Ir.Tests.csproj -c Debug
```

The optimizer and verifier fuzz tests (`IrOptimizerFuzzTests` and `IrSmtVerifierFuzzTests`) run for a long time, so they live in `FastData.Library.Ir.FuzzTests`, which only the `fuzz` test group runs.

```powershell
dotnet Build.cs -- test --group fuzz
dotnet test --project Src/FastData.Library.Ir.FuzzTests/FastData.Library.Ir.FuzzTests.csproj -c Debug
```

Bounded verification compares executions up to a specified loop or recursion bound. A bound-exceeded result leaves longer executions undecided. Compositional checks use invariants and progress obligations to establish equivalence beyond an unrolling bound. An unknown or timed-out query supplies no proof.

The test-only solver package includes native libraries for Windows, Linux, and macOS on x64. Set `FASTDATA_IR_SMT_TIMEOUT_MS` to a positive integer to change the per-query timeout from its 10,000 ms default. Set `FASTDATA_IR_SMT_TRACE=1` to print progress during verifier fuzz tests.