using System.Buffers.Binary;
using Zproto;

namespace BPSRChatOverlay.Managers;

internal static class CultivateDirtyDataReader
{
    private const int BlockStart = -2;
    private const int BlockEnd = -3;
    // Observed on preset switches; not in the bundled CultivateLineData schema.
    private const int ObservedSeasonTrailingField = 2;

    public static bool TryReadActiveArea(
        ReadOnlyMemory<byte> buffer, int seasonId, int subTypeId,
        IReadOnlyDictionary<int, string> knownAreas, out int areaId)
    {
        areaId = 0;
        var bytes = buffer;
        if (!TryReadBlock(ref bytes, out var root) || !bytes.IsEmpty)
        {
            return false;
        }

        ReadOnlyMemory<byte> cultivate = default;
        bool found = false;
        while (!root.IsEmpty)
        {
            // Only traverse root fields whose values have validated block boundaries.
            if (!TryReadInt32(ref root, out int field) || field <= 0 ||
                !TryReadBlock(ref root, out var value))
            {
                return false;
            }

            if (field == CharSerialize.SeasonCultivateLineDataFieldNumber)
            {
                if (found)
                {
                    return false;
                }
                found = true;
                cultivate = value;
            }
        }

        if (!found ||
            !TryReadInt32(ref cultivate, out int seasonField) ||
            seasonField != SeasonCultivateLineData.SeasonCultivateLineMapFieldNumber ||
            !TryReadMapCount(ref cultivate, out int seasonCount))
        {
            return false;
        }

        // A delta can supply a display candidate, but never establishes the current season.
        int selectedArea = 0;
        bool matchedSeason = false;
        HashSet<int>? seenSeasons = seasonId <= 0 && seasonCount > 1 ? new() : null;
        for (int i = 0; i < seasonCount; i++)
        {
            if (!TryReadInt32(ref cultivate, out int key) || key <= 0 ||
                !TryReadBlock(ref cultivate, out var season) ||
                (seenSeasons is not null && !seenSeasons.Add(key)))
            {
                return false;
            }

            if (seasonId > 0 && key != seasonId)
            {
                continue;
            }

            if ((seasonId > 0 && matchedSeason) ||
                !TryReadSeasonArea(season, subTypeId, out int candidate))
            {
                return false;
            }
            matchedSeason = true;

            if (candidate > 0 && knownAreas.ContainsKey(candidate))
            {
                if (selectedArea != 0)
                {
                    return false;
                }
                selectedArea = candidate;
            }
        }

        if (!cultivate.IsEmpty || selectedArea == 0)
        {
            return false;
        }

        areaId = selectedArea;
        return true;
    }

    private static bool TryReadSeasonArea(
        ReadOnlyMemory<byte> season, int subTypeId, out int areaId)
    {
        areaId = 0;
        if (!TryReadInt32(ref season, out int subTypeField) ||
            subTypeField != CultivateLineData.CultivateLineMapFieldNumber ||
            !TryReadMap(ref season, subTypeId, out var subType) ||
            !HasSupportedSeasonTail(season))
        {
            return false;
        }

        if (!subType.HasValue)
        {
            return true;
        }

        return TryReadSubTypeArea(subType.Value, out areaId);
    }

    private static bool TryReadSubTypeArea(ReadOnlyMemory<byte> subType, out int areaId)
    {
        areaId = 0;
        if (!TryReadInt32(ref subType, out int fieldId))
        {
            return false;
        }

        if (fieldId == CultivateLineSubTypeData.CultivateLineDataMapFieldNumber)
        {
            // Node/IsActive changes are not used for selection; validate their framing.
            if (!TryReadMap(ref subType, null, out _))
            {
                return false;
            }
            if (subType.IsEmpty)
            {
                return true;
            }
            if (!TryReadInt32(ref subType, out fieldId))
            {
                return false;
            }
        }

        if (fieldId != CultivateLineSubTypeData.CultivateLineAreaListFieldNumber ||
            !TryReadInt32(ref subType, out int count))
        {
            return false;
        }

        return count == 0 ? subType.IsEmpty :
            count == 1 && TryReadInt32(ref subType, out areaId) && areaId > 0 && subType.IsEmpty;
    }

    private static bool HasSupportedSeasonTail(ReadOnlyMemory<byte> tail) =>
        tail.IsEmpty ||
        (TryReadInt32(ref tail, out int field) && field == ObservedSeasonTrailingField &&
         TryReadInt32(ref tail, out _) && tail.IsEmpty);

    private static bool TryReadMap(
        ref ReadOnlyMemory<byte> input, int? targetKey, out ReadOnlyMemory<byte>? target)
    {
        target = default;
        if (!TryReadMapCount(ref input, out int count))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            if (!TryReadInt32(ref input, out int key) || !TryReadBlock(ref input, out var value))
            {
                return false;
            }

            if (key == targetKey)
            {
                if (target.HasValue)
                {
                    return false;
                }
                target = value;
            }
        }

        return true;
    }

    // Only the observed map form (two empty sections, then keyed blocks).
    private static bool TryReadMapCount(ref ReadOnlyMemory<byte> input, out int count)
    {
        count = 0;
        return TryReadInt32(ref input, out int firstCount) && firstCount == 0 &&
            TryReadInt32(ref input, out int secondCount) && secondCount == 0 &&
            TryReadInt32(ref input, out count) && count >= 0 && count <= input.Length / 16;
    }

    private static bool TryReadBlock(ref ReadOnlyMemory<byte> input, out ReadOnlyMemory<byte> body)
    {
        body = default;
        if (!TryReadInt32(ref input, out int marker) || marker != BlockStart ||
            !TryReadInt32(ref input, out int length) ||
            length < 0 || length > input.Length - sizeof(int) ||
            BinaryPrimitives.ReadInt32LittleEndian(input.Span.Slice(length)) != BlockEnd)
        {
            return false;
        }

        body = input.Slice(0, length);
        input = input.Slice(length + sizeof(int));
        return true;
    }

    private static bool TryReadInt32(ref ReadOnlyMemory<byte> input, out int value)
    {
        if (!BinaryPrimitives.TryReadInt32LittleEndian(input.Span, out value))
        {
            return false;
        }

        input = input.Slice(sizeof(int));
        return true;
    }
}
