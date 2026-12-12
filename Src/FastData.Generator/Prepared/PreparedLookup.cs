using System.Collections.Generic;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Preparation;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Generator.Prepared;

/// <summary>A validated lookup and its emission plan, shared by IR backends.</summary>
public sealed class PreparedLookup
{
    internal PreparedLookup(FastDataProgram lookup, FastDataProgram emissionLookup, IReadOnlyList<PreparedFunction> functions, IReadOnlyList<PreparedCall> calls, IrBuiltinOperation requiredBuiltins, string structureName, GeneratorEncoding encoding, Func<IrArrayLiteral, IReadOnlyList<PreparedRecord>, bool> inlineArrayElements, IrDataId? keyStorage = null, IrDataId? valueStorage = null, IReadOnlyList<IrRecordId>? inlineRecords = null, IReadOnlyDictionary<Type, IrRecordId>? clrRecords = null, bool valuesMayBeNull = true, bool frontendLookup = false, CancellationToken cancellationToken = default)
    {
        CancellationToken = cancellationToken;
        StructureName = structureName;
        Encoding = encoding;
        Lookup = lookup;
        RequiredBuiltins = requiredBuiltins;
        Calls = calls;
        KeyStorage = keyStorage;
        ValueStorage = valueStorage;
        ValuesMayBeNull = valuesMayBeNull;
        KeysMayBeNull = !frontendLookup;
        ClrRecords = clrRecords ?? new Dictionary<Type, IrRecordId>();
        Records = lookup.Program.Records.Select((record, i) =>
        {
            bool model = ClrRecords.Values.Any(id => id.Value == i);
            return new PreparedRecord(model ? record.Name : PreparedNames.Name("fdRecord", i), record, inlineRecords?.Any(id => id.Value == i) == true, model);
        }).ToArray();

        Data = PrepareData(emissionLookup);
        IReadOnlyList<PreparedData> declarations = Data;
        if (frontendLookup)
        {
            HashSet<int> references = IrOptimizer.ReferencedData(functions.Select(static function => function.Function));
            // Public wrappers can access storage directly, outside any prepared IR function.
            int? values = lookup.Contract.Values?.DataId.Value;
            declarations = Data.Where((data, i) => data.Exported || i == keyStorage?.Value || i == valueStorage?.Value || i == values || references.Contains(i)).ToArray();
        }

        EmissionPlan = DataPreparation.Build(declarations, functions, array => inlineArrayElements(array, Records), cancellationToken);
    }

    internal CancellationToken CancellationToken { get; }

    /// <summary>The configured encoding that determines generated text APIs and storage.</summary>
    public GeneratorEncoding Encoding { get; }

    /// <summary>Whether a custom lookup can define membership and enumeration for a null key.</summary>
    public bool KeysMayBeNull { get; }

    /// <summary>Whether frontend values include a null reference.</summary>
    public bool ValuesMayBeNull { get; }

    /// <summary>CLR model identities used to capture matching companion values.</summary>
    public IReadOnlyDictionary<Type, IrRecordId> ClrRecords { get; }

    public IReadOnlyList<PreparedCall> Calls { get; }
    public IrDataId? KeyStorage { get; }
    public IrDataId? ValueStorage { get; }

    /// <summary>Records in original declaration order, indexed by record ID.</summary>
    public IReadOnlyList<PreparedRecord> Records { get; }

    /// <summary>Data in original declaration order, indexed by data ID.</summary>
    public IReadOnlyList<PreparedData> Data { get; }

    /// <summary>Prepared lookup functions, including any builtin implementations lowered into IR.</summary>
    public IReadOnlyList<PreparedFunction> Functions => EmissionPlan.Functions;

    /// <summary>Complete storage and function plan, ready for rendering without further preparation.</summary>
    public PreparedEmissionPlan EmissionPlan { get; }

    /// <summary>The selected lookup structure, for generated source descriptions.</summary>
    public string StructureName { get; }

    /// <summary>The original validated lookup, suitable for interpretation.</summary>
    public FastDataProgram Lookup { get; }

    /// <summary>Builtin operations implemented by the backend and required by the prepared functions.</summary>
    public IrBuiltinOperation RequiredBuiltins { get; }

    /// <summary>Returns the emitted function name, including any builtin fallback alias.</summary>
    public string FunctionName(IrFunctionId function) => Calls[function.Value].Name;

    /// <summary>Returns the stable data name. See <see cref="EmissionPlan" /> for emitted declarations.</summary>
    public string DataName(IrDataId data) => Data[data.Value].Name;

    /// <summary>Returns the emitted name of a record field.</summary>
    public string FieldName(IrFieldId field) => Records[field.RecordId.Value].FieldNames[field.Value];

    private static PreparedData[] PrepareData(FastDataProgram lookup)
    {
        HashSet<int> exports = new HashSet<int>(lookup.Contract.Constants.Count);
        foreach (IrDataId constant in lookup.Contract.Constants)
            exports.Add(constant.Value);

        return lookup.Program.Data.Select((data, i) =>
        {
            bool exported = exports.Contains(i);
            string name = exported ? data.Name : PreparedNames.Name("fdData", i);
            return new PreparedData(name, data.Value, exported);
        }).ToArray();
    }
}