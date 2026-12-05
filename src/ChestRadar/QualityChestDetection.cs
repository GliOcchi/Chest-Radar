namespace ChestRadar;

// Optional integration: no ItemQualities assembly reference, dependency or name guessing.
internal static class QualityChestDetection
{
    internal static bool IsQualityDropTable(object table)
    {
        for (var type = table?.GetType(); type != null; type = type.BaseType)
            if (type.FullName == "ItemQualities.QualityPickupDropTable") return true;
        return false;
    }
}
