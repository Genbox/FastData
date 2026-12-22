namespace Genbox.FastData.Library.Ir.Tests;

internal enum IrSmtPreprocessing
{
    None,
    Ssa,
    Aig
}

internal enum IrSmtProducts
{
    Automatic,
    Exact,
    Congruent
}

internal enum IrSmtRefinement
{
    Coarse,
    Exact
}