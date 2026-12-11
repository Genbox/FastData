namespace Genbox.FastData.Generator.Python;

/// <summary>Selects how the generated Python source is meant to run.</summary>
public enum PythonVariant
{
    /// <summary>Standalone source for the Python interpreter.</summary>
    Python,
    /// <summary>The same source with Cython compiler directives, ready for <c>cythonize</c>. It keeps Python integer semantics.</summary>
    Cython
}