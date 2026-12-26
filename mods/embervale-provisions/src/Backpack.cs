using Kiln;

namespace EmbervaleProvisions;

public sealed partial class EmbervaleProvisionsMod
{
    // Both bar pages are Generic. The page ids change with each player and session.
    private static BarPages ReadBars(EntityId actor)
    {
        try
        {
            var selection = Reflected.Component(actor, "SlotSelection");
            if (selection is null) return default;
            return new(PageId(selection["actionbarEntityIds[0]"]), PageId(selection["actionbarEntityIds[1]"]));
        }
        catch (Exception ex) when (ex is KilnUnavailableException or ArgumentException)
        {
            return default;
        }
    }

    private static uint PageId(object? value) => value switch
    {
        uint page => page,
        long page => (uint)page,
        ulong page => (uint)page,
        EntityId entity => entity.Value,
        ReflectedValue field when field.Bytes.Length >= 4 => BitConverter.ToUInt32(field.Bytes, 0),
        _ => 0
    };
}
