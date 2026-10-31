using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Generator.Prepared;

/// <summary>A record declaration with generated field names shared by declarations and accesses.</summary>
public sealed class PreparedRecord
{
    internal PreparedRecord(string name, IrRecord record, bool inline = false, bool publicNames = false)
    {
        Name = name;
        Record = record;
        IsInline = inline;
        FieldNames = publicNames ? record.Fields.Select(static field => field.Name).ToArray() : PreparedNames.Create("fdField", record.Fields.Count);
    }

    /// <summary>Whether this is a producer-owned, non-null inline storage record.</summary>
    public bool IsInline { get; }

    public string Name { get; }

    public IrRecord Record { get; }

    /// <summary>Generated names in original field order, indexed by field ID.</summary>
    public IReadOnlyList<string> FieldNames { get; }
}