using System.Buffers.Binary;
using System.Numerics;
using Kiln;

namespace EmbervaleCultivation;

// Kiln's Crosshair is the raw trace. The client cursor contains the transform after the game's own snapping.
internal sealed class GamePlantingCursor
{
    private const double PositionUnitsPerMetre = 4294967296.0;
    private Block? _clientItem;
    private Block? _serverItem;
    private Block? _serverSpark;
    private Block? _transform;

    internal readonly record struct Transform(WorldPosition Position, Quaternion Rotation, byte Material);

    internal readonly record struct ClientSample(uint Session, EntityId Player, long Timestamp, ItemId Item, Transform? Cursor,
        PlantingAim Aim = PlantingAim.Unknown)
    {
        internal bool IsCurrent(uint session, EntityId player, long now) =>
            Session == session && Player == player && now >= Timestamp && now - Timestamp <= 150;
    }

    internal ClientSample Capture(uint session, EntityId player, ItemId held)
    {
        var now = Environment.TickCount64;
        if (WorldConcurrent.Open(player, WorldKind.Client) is not { IsOk: true } opened)
            return new ClientSample(session, player, now, PlantableItem.IsSeedling(held) ? held : default, null);

        var item = ClientItem(opened.Value);
        if (item.IsNone)
            item = held;
        if (!PlantableItem.IsSeedling(item))
            return new ClientSample(session, player, now, default, null);
        var cursor = ClientTransform(opened.Value, out var aim);
        return new ClientSample(session, player, now, item, cursor, aim);
    }

    private ItemId ClientItem(ConcurrentEntity entity)
    {
        _clientItem ??= Block.Resolve("NetworkCursor", ("currentBuildingItemId", sizeof(uint)));
        return new ItemId(ReadId(_clientItem, entity));
    }

    internal ItemId ServerItem(EntityId player)
    {
        if (WorldConcurrent.Open(player, WorldKind.Server) is not { IsOk: true } entity)
            return default;

        _serverItem ??= Block.Resolve("ServerCursor", ("currentBuildingItemInstance.itemId", sizeof(uint)));
        return new ItemId(ReadId(_serverItem, entity.Value));
    }

    internal EntityId ServerSpark(EntityId player)
    {
        if (WorldConcurrent.Open(player, WorldKind.Server) is not { IsOk: true } entity)
            return default;

        _serverSpark ??= Block.Resolve("PlayerState", ("buildingSparkEntityId", sizeof(uint)));
        return new EntityId(ReadId(_serverSpark, entity.Value));
    }

    private Transform? ClientTransform(ConcurrentEntity entity, out PlantingAim aim)
    {
        aim = PlantingAim.Unknown;
        _transform ??= Block.Resolve("ClientCursor",
            ("primaryTransform.position", 3 * sizeof(long)),
            ("primaryTransform.orientation", 4 * sizeof(float)),
            ("primaryFlags", sizeof(uint)),
            ("hoveredVoxelMaterialId", sizeof(byte)));
        if (_transform is not { } layout)
            return null;

        Span<byte> bytes = stackalloc byte[layout.Size];
        if (WorldConcurrent.ReadBytes(entity, layout.Name, bytes).Status != ReadStatus.Ok)
            return null;
        uint flags = ReadUInt(bytes, layout.Offsets[2]);
        var cursor = DecodeTransform(bytes, layout.Offsets, layout.InvalidTransform);
        if ((flags & layout.Unsuitable) != 0)
            aim = PlantingAim.UnsuitableMaterial;
        else if ((flags & layout.Occupied) != 0)
            aim = PlantingAim.Occupied;
        else if (cursor is { Material: > 0 })
            aim = PlantingAim.Surface;
        return cursor;
    }

    internal static Transform? DecodeTransform(ReadOnlySpan<byte> bytes, int[] offsets, uint invalid)
    {
        if ((ReadUInt(bytes, offsets[2]) & invalid) != 0)
            return null;

        int position = offsets[0];
        var point = new WorldPosition(
            ReadPosition(bytes, position), ReadPosition(bytes, position + 8), ReadPosition(bytes, position + 16));
        int orientation = offsets[1];
        var rotation = new Quaternion(
            ReadFloat(bytes, orientation), ReadFloat(bytes, orientation + 4),
            ReadFloat(bytes, orientation + 8), ReadFloat(bytes, orientation + 12));
        if (!float.IsFinite(rotation.LengthSquared()) || rotation.LengthSquared() < 0.001f ||
            Math.Abs(point.X) >= 1_000_000 || Math.Abs(point.Y) >= 1_000_000 || Math.Abs(point.Z) >= 1_000_000)
            return null;

        return new Transform(point, Quaternion.Normalize(rotation), bytes[offsets[3]]);
    }

    private static uint ReadId(Block? layout, ConcurrentEntity entity)
    {
        if (layout is null)
            return default;

        Span<byte> bytes = stackalloc byte[layout.Size];
        return WorldConcurrent.ReadBytes(entity, layout.Name, bytes).Status == ReadStatus.Ok
            ? ReadUInt(bytes, layout.Offsets[0])
            : 0;
    }

    private static double ReadPosition(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]) / PositionUnitsPerMetre;

    private static uint ReadUInt(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);

    private static float ReadFloat(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(bytes[offset..]);

    // Read the current build's reflected fields through Kiln's component-copy API.
    private sealed record Block(string Name, int Size, int[] Offsets, uint InvalidTransform, uint Unsuitable, uint Occupied)
    {
        internal static Block? Resolve(string name, params (string Path, int Size)[] fields)
        {
            if (GameTypes.Find($"keen::ecs::{name}") is not { Size: > 0 and <= 8192 } root)
                return null;

            int[] offsets = new int[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                var type = root;
                int offset = 0;
                foreach (var part in fields[i].Path.Split('.'))
                {
                    if (type.Field(part) is not { Offset: >= 0 } field)
                        return null;
                    type = field.Type;
                    offset += field.Offset;
                }

                if (type.Size != fields[i].Size || offset > root.Size - type.Size)
                    return null;
                offsets[i] = offset;
            }

            uint invalid = 0;
            uint unsuitable = 0;
            uint occupied = 0;
            if (name == "ClientCursor")
            {
                var flags = GameTypes.Find("keen::ecs::CursorFlag")?.EnumValues;
                if (flags is null)
                    return null;
                foreach (var (flag, bit) in flags)
                {
                    if (bit is < 0 or >= 32)
                        continue;
                    if (flag is "InvalidCursorTransform" or "InvalidSurfaceNormal" or "DisableCursor")
                        invalid |= 1u << (int)bit;
                    else if (flag == "InvalidCursorVoxelMaterial")
                        unsuitable |= 1u << (int)bit;
                    else if (flag == "AreaOccupied")
                        occupied |= 1u << (int)bit;
                }
                if (invalid == 0)
                    return null;
            }

            return new Block(name, root.Size, offsets, invalid, unsuitable, occupied);
        }
    }
}
