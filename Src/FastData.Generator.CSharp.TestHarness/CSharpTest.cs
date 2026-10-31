using Genbox.FastData.Library.Testing.Harness;
using Genbox.FastData.Library.Testing.Harness.Enums;
using Genbox.FastData.Library.Testing.Helpers;
using static Genbox.FastData.Generator.Helpers.FormatHelper;

namespace Genbox.FastData.Generator.CSharp.TestHarness;

internal sealed class CSharpTest(DockerManager manager) : TestBase<CSharpBootstrap>(new CSharpBootstrap(HarnessType.Test), manager)
{
    protected override string RenderContains<TKey>(string source, TKey[] present, TKey[] notPresent) =>
        $"""
         {source}

         {Bootstrap.Wrap($"""
                                  {FormatList(present, x => $"""
                                                                 if (!FastData.Contains({Bootstrap.Map.GetValueLiteral(x)}))
                                                                     return 0;
                                                             """, "\n")}

                                  {FormatList(notPresent, x => $"""
                                                                    if (FastData.Contains({Bootstrap.Map.GetValueLiteral(x)}))
                                                                        return 0;
                                                                """, "\n")}

                                  return 1;
                          """)}
         """;

    protected override string RenderTryLookup<TKey, TValue>(string source, TKey[] present, TValue[] presentValues, TKey[] notPresent) =>
        $"""
         {source}

         {Bootstrap.Wrap($"""
                                  {FormatList(present, x => $"""
                                                                 if (!FastData.TryLookup({Bootstrap.Map.GetValueLiteral(x)}, out _))
                                                                     return 0;
                                                             """, "\n")}

                                  {FormatList(notPresent, x => $"""
                                                                    if (FastData.TryLookup({Bootstrap.Map.GetValueLiteral(x)}, out _))
                                                                        return 0;
                                                                """, "\n")}

                                  return 1;
                          """)}
         """;

    protected override string RenderKeysEnumeration(string source) =>
        $"""
         {source}

         {Bootstrap.Wrap("""
                                 int count = 0;
                                 foreach (var key in FastData.Keys)
                                     count++;
                                 if (count != FastData.ItemCount)
                                     return 0;
                                 return 1;
                         """)}
         """;

    protected override string RenderValuesEnumeration(string source) =>
        $"""
         {source}

         {Bootstrap.Wrap("""
                                 int count = 0;
                                 foreach (var v in FastData.Values)
                                     count++;
                                 if (count != FastData.ItemCount)
                                     return 0;
                                 return 1;
                         """)}
         """;

    protected override string RenderDirectAccess(string source) =>
        $"""
         {source}

         {Bootstrap.Wrap("""
                                 if (FastData.KeySpan.Length != FastData.ItemCount)
                                     return 0;
                                 return 1;
                         """)}
         """;
}