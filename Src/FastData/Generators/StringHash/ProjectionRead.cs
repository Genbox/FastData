using System.Runtime.InteropServices;
using Genbox.FastData.Internal.Enums;

namespace Genbox.FastData.Generators.StringHash;

/// <summary>A fixed-size little-endian read. A right-aligned read ends <see cref="Offset" /> bytes before the end of the input.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ProjectionRead(Alignment Alignment, int Offset, int Size)
{
    internal int RequiredBytes => Offset + Size;

    public override string ToString() => $"{(Alignment == Alignment.Left ? "L" : "R")}{Offset}:{Size}";
}