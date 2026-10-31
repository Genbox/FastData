using Genbox.FastData.Generator.CPlusPlus.TestHarness;
using Genbox.FastData.Generator.CSharp.TestHarness;
using Genbox.FastData.Generator.Rust.TestHarness;
using Genbox.FastData.Ir.Harness.Runner;

return await HarnessApplication.RunAsync(args, false, new CSharpHarnessBackend(), new RustHarnessBackend(), new CPlusPlusHarnessBackend());