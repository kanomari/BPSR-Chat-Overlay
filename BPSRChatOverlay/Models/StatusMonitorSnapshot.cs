using Zproto;

namespace BPSRChatOverlay.Models;

internal sealed record StatusMonitorSnapshot(
    long Generation,
    IReadOnlyDictionary<EAttrType, long> Values)
{
    internal long? GetValue(EAttrType attribute) =>
        Values.TryGetValue(attribute, out long value) ? value : null;
}
