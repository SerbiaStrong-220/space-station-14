// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Forensics;
using Robust.Shared.IoC;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Server.SS220.Forensics.Serialization;

/// <summary>
/// Keeps the microFibers sequence format on disk while indexing each source by code in memory.
/// </summary>
public sealed class StorageMicroFiberDictionarySerializer
    : ITypeSerializer<Dictionary<string, StorageMicroFiberTrace>, SequenceDataNode>
{
    public Dictionary<string, StorageMicroFiberTrace> Read(
        ISerializationManager serializationManager,
        SequenceDataNode node,
        IDependencyCollection dependencies,
        SerializationHookContext hookCtx,
        ISerializationContext? context,
        ISerializationManager.InstantiationDelegate<Dictionary<string, StorageMicroFiberTrace>>? instanceProvider)
    {
        var traces = instanceProvider?.Invoke()
            ?? new Dictionary<string, StorageMicroFiberTrace>(StringComparer.Ordinal);
        foreach (var traceNode in node.Sequence)
        {
            // Legacy descriptions have no source code and cannot identify an item.
            if (traceNode is ValueDataNode)
                continue;

            var trace = serializationManager.Read<StorageMicroFiberTrace>(traceNode, hookCtx, context);
            traces[trace.Code] = trace;
        }

        return traces;
    }

    public DataNode Write(
        ISerializationManager serializationManager,
        Dictionary<string, StorageMicroFiberTrace> value,
        IDependencyCollection dependencies,
        bool alwaysWrite = false,
        ISerializationContext? context = null)
    {
        var sequence = new SequenceDataNode(value.Count);
        foreach (var trace in value.Values)
        {
            sequence.Add(serializationManager.WriteValue(trace, alwaysWrite, context));
        }

        return sequence;
    }

    public ValidationNode Validate(
        ISerializationManager serializationManager,
        SequenceDataNode node,
        IDependencyCollection dependencies,
        ISerializationContext? context = null)
    {
        List<ValidationNode> validatedTraces = [];
        foreach (var traceNode in node.Sequence)
        {
            if (traceNode is ValueDataNode)
            {
                validatedTraces.Add(new ValidatedValueNode(traceNode));
                continue;
            }

            validatedTraces.Add(serializationManager.ValidateNode<StorageMicroFiberTrace>(traceNode, context));
        }

        return new ValidatedSequenceNode(validatedTraces);
    }
}
