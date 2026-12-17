using System.Text;

namespace Droll.Server.Models;

public class GgufFile
{
    private const uint Magic = 0x46554747;
    private const int MaxStringLength = 64 * 1024 * 1024;

    private enum ValueType : uint { U8, I8, U16, I16, U32, I32, F32, Bool, String, Array, U64, I64, F64 }

    public Dictionary<string, object> Metadata { get; } = [];
    public Dictionary<string, long> TensorBytes { get; } = [];

    public static GgufFile Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream, Encoding.UTF8);
        try
        {
            return Read(reader, stream.Length);
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("The GGUF header is damaged.", e);
        }
    }

    private static GgufFile Read(BinaryReader reader, long fileLength)
    {
        if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Not a GGUF file.");
        var version = reader.ReadUInt32();
        if (version is not (2 or 3)) throw new InvalidDataException($"GGUF version {version} is not supported.");

        var file = new GgufFile();
        var tensorCount = reader.ReadUInt64();
        var metadataCount = reader.ReadUInt64();
        for (ulong i = 0; i < metadataCount; i++)
        {
            var key = ReadString(reader);
            var value = ReadValue(reader, (ValueType)reader.ReadUInt32());
            if (value != null) file.Metadata[key] = value;
        }

        var tensors = new List<(string Name, long Offset)>();
        for (ulong i = 0; i < tensorCount; i++)
        {
            var name = ReadString(reader);
            var dimensions = reader.ReadUInt32();
            for (var d = 0; d < dimensions; d++) reader.ReadUInt64();
            reader.ReadUInt32();
            tensors.Add((name, checked((long)reader.ReadUInt64())));
        }

        var alignment = file.Get("general.alignment", 32L);
        var dataStart = (reader.BaseStream.Position + alignment - 1) / alignment * alignment;
        tensors.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        for (var i = 0; i < tensors.Count; i++)
        {
            var end = i + 1 < tensors.Count ? tensors[i + 1].Offset : fileLength - dataStart;
            file.TensorBytes[tensors[i].Name] = Math.Max(0, end - tensors[i].Offset);
        }
        return file;
    }

    public string Get(string key, string defaultValue) => Metadata.TryGetValue(key, out var value) && value is string s ? s : defaultValue;
    public long Get(string key, long defaultValue) => Metadata.TryGetValue(key, out var value) && value is long l ? l : defaultValue;

    private static string ReadString(BinaryReader reader)
    {
        var length = reader.ReadUInt64();
        if (length > MaxStringLength) throw new InvalidDataException("The GGUF header is damaged.");
        var bytes = reader.ReadBytes((int)length);
        if (bytes.Length != (int)length) throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes);
    }

    private static object? ReadValue(BinaryReader reader, ValueType type)
    {
        switch (type)
        {
            case ValueType.U8: return (long)reader.ReadByte();
            case ValueType.I8: return (long)reader.ReadSByte();
            case ValueType.U16: return (long)reader.ReadUInt16();
            case ValueType.I16: return (long)reader.ReadInt16();
            case ValueType.U32: return (long)reader.ReadUInt32();
            case ValueType.I32: return (long)reader.ReadInt32();
            case ValueType.F32: return (double)reader.ReadSingle();
            case ValueType.Bool: return reader.ReadByte() != 0;
            case ValueType.String: return ReadString(reader);
            case ValueType.U64: return unchecked((long)reader.ReadUInt64());
            case ValueType.I64: return reader.ReadInt64();
            case ValueType.F64: return reader.ReadDouble();
            case ValueType.Array:
                var itemType = (ValueType)reader.ReadUInt32();
                var count = reader.ReadUInt64();
                var size = FixedSize(itemType);
                if (size != null) reader.BaseStream.Seek(checked((long)count * size.Value), SeekOrigin.Current);
                else for (ulong i = 0; i < count; i++)
                {
                    if (itemType == ValueType.String) reader.BaseStream.Seek(checked((long)reader.ReadUInt64()), SeekOrigin.Current);
                    else ReadValue(reader, itemType);
                    if (reader.BaseStream.Position > reader.BaseStream.Length) throw new EndOfStreamException();
                }
                return null;
            default: throw new InvalidDataException("The GGUF header is damaged.");
        }
    }

    private static int? FixedSize(ValueType type) => type switch
    {
        ValueType.U8 or ValueType.I8 or ValueType.Bool => 1,
        ValueType.U16 or ValueType.I16 => 2,
        ValueType.U32 or ValueType.I32 or ValueType.F32 => 4,
        ValueType.U64 or ValueType.I64 or ValueType.F64 => 8,
        _ => null
    };
}
