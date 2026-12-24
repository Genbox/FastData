using Genbox.FastData.Config;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Generator.Rust.TestHarness;

public class BackendApiTests
{
    [Fact]
    public void Generate_ConditionalWithLongKey_WritesKeyInMatchArm()
    {
        string longKey = new string('x', 5000);
        RustCodeGenerator generator = new RustCodeGenerator(new CodeGeneratorConfig("Lookup"));
        StringDataConfig config = new StringDataConfig { StructureTypeOverride = StructureType.Conditional };
        string source = FastDataGenerator.Generate(["alpha", "beta", longKey], config, generator).Source;

        Assert.Contains($"Some(\"{longKey}\") => return", source, StringComparison.Ordinal);
    }
}