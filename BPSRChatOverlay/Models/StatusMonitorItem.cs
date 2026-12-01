using System.Globalization;
using Zproto;

namespace BPSRChatOverlay.Models;

internal sealed record StatusMonitorItem(EAttrType Attribute, string Label, bool IsPercentage)
{
    internal static IReadOnlyList<StatusMonitorItem> Items { get; } = Array.AsReadOnly<StatusMonitorItem>(
    [
        new(EAttrType.AttrStrength, "筋力", false),
        new(EAttrType.AttrIntelligence, "知力", false),
        new(EAttrType.AttrDexterity, "敏捷", false),
        new(EAttrType.AttrAttack, "物理攻撃力", false),
        new(EAttrType.AttrMattack, "魔法攻撃力", false),
        new(EAttrType.AttrCrit, "会心", true),
        new(EAttrType.AttrHastePct, "ファスト", true),
        new(EAttrType.AttrLuckyStrikeProb, "幸運", true),
        new(EAttrType.AttrMasteryPct, "器用さ", true),
        new(EAttrType.AttrVersatilityPct, "万能", true),
        new(EAttrType.AttrAttackSpeedPct, "攻撃速度", true),
        new(EAttrType.AttrCastSpeedPct, "詠唱速度", true)
    ]);

    internal string FormatValue(long? value)
    {
        if (value is null)
        {
            return IsPercentage ? "--%" : "--";
        }

        return IsPercentage
            ? (value.Value / 100m).ToString("F2", CultureInfo.InvariantCulture) + "%"
            : value.Value.ToString("N0", CultureInfo.InvariantCulture);
    }
}
