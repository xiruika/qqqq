using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Plugins.SocketGateway.Protocol;

internal enum NrbfDecodeResult
{
    Complete,
    Incomplete,
    Invalid
}

/// <summary>
/// 兼容旧 MYSocket.dll 使用的 BinaryFormatter(NRBF) 线格式。
/// 只编码/解析白名单中的 4 个 MYSocket 类型及其 List 容器，不加载任何类型。
/// </summary>
internal static class NrbfCodec
{
    // 旧客户端 Service 端按 2048 字节单次接收，这里允许更大的累计缓冲以容忍 TCP 分片。
    public const int MaxMessageBytes = 64 * 1024;

    private const string MYSocketLibrary = "MYSocket, Version=1.0.24.1016, Culture=neutral, PublicKeyToken=null";
    private const string OrderInfoType = "MYSocket.OrderInfoDataKit";
    private const string EquipAlarmType = "MYSocket.EquipAlarmDataKit";
    private const string AlarmDetailType = "MYSocket.AlarmDetailDataKit";
    private const string BaseTransferType = "MYSocket.SocketTransferDataKit";
    private const string ListTypePrefix = "System.Collections.Generic.List`1";
    private const int MaxStringBytes = 16 * 1024;
    private const int MaxObjects = 4096;
    private const int MaxArrayLength = 2048;
    private const int MaxMembers = 64;
    private const int MaxDepth = 32;

    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static byte[] EncodeOrderInfo(OrderInfoMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var stream = new MemoryStream(256);

        // SerializedStreamHeader
        stream.WriteByte(0);
        WriteInt32(stream, 1);
        WriteInt32(stream, -1);
        WriteInt32(stream, 1);
        WriteInt32(stream, 0);

        // BinaryLibrary
        stream.WriteByte(12);
        WriteInt32(stream, 2);
        WriteLengthPrefixedString(stream, MYSocketLibrary);

        // ClassWithMembersAndTypes: MYSocket.OrderInfoDataKit
        stream.WriteByte(5);
        WriteInt32(stream, 1);
        WriteLengthPrefixedString(stream, OrderInfoType);
        WriteInt32(stream, 6);
        foreach (var member in new[] { "OrderID", "TriggerID", "Result", "Reason", "Data", "DeviceID" })
            WriteLengthPrefixedString(stream, member);

        // BinaryTypeEnum: Primitive, Primitive, Primitive, String, String, Primitive
        stream.Write([0, 0, 0, 1, 1, 0]);
        // AdditionalInfo: Int32, Int32, Boolean, Int32 (String 无附加信息)
        stream.Write([8, 8, 1, 8]);
        WriteInt32(stream, 2); // LibraryId

        WriteInt32(stream, message.OrderID);
        WriteInt32(stream, message.TriggerID);
        stream.WriteByte(message.Result ? (byte)1 : (byte)0);

        var nextObjectId = 3;
        WriteStringValue(stream, message.Reason, ref nextObjectId);
        WriteStringValue(stream, message.Data, ref nextObjectId);
        WriteInt32(stream, message.DeviceID);

        stream.WriteByte(11); // MessageEnd
        return stream.ToArray();
    }

    public static NrbfDecodeResult TryDecode(
        byte[] buffer,
        int count,
        out int consumed,
        out LegacyMessage? message,
        out string? error)
    {
        consumed = 0;
        message = null;
        error = null;

        if (count <= 0)
            return NrbfDecodeResult.Incomplete;
        if (count > MaxMessageBytes)
        {
            error = "报文长度超过上限。";
            return NrbfDecodeResult.Invalid;
        }

        var parser = new Parser(buffer, count);
        try
        {
            var rawRoot = parser.ParseStream(out var position);
            var root = parser.Resolve(rawRoot);
            consumed = position;

            switch (root)
            {
                case null:
                    return NrbfDecodeResult.Complete;
                case NrbfClass cls:
                    if (cls.TypeName == OrderInfoType)
                    {
                        message = MapOrderInfo(cls, parser);
                        return NrbfDecodeResult.Complete;
                    }
                    if (cls.TypeName == EquipAlarmType)
                    {
                        message = MapEquipAlarm(cls, parser);
                        return NrbfDecodeResult.Complete;
                    }
                    if (cls.TypeName == BaseTransferType)
                        return NrbfDecodeResult.Complete;
                    error = $"不支持的 Socket 消息类型：{cls.TypeName}";
                    return NrbfDecodeResult.Invalid;
                default:
                    error = "不支持的 Socket 消息内容。";
                    return NrbfDecodeResult.Invalid;
            }
        }
        catch (IncompleteException)
        {
            return NrbfDecodeResult.Incomplete;
        }
        catch (InvalidDataException ex)
        {
            error = ex.Message;
            return NrbfDecodeResult.Invalid;
        }
    }

    private static OrderInfoMessage MapOrderInfo(NrbfClass root, Parser parser) => new()
    {
        DeviceID = parser.GetField<int>(root, "DeviceID"),
        OrderID = parser.GetField<int>(root, "OrderID"),
        TriggerID = parser.GetField<int>(root, "TriggerID"),
        Result = parser.GetField<bool>(root, "Result"),
        Reason = parser.GetOptionalString(root, "Reason"),
        Data = parser.GetOptionalString(root, "Data")
    };

    private static EquipAlarmMessage MapEquipAlarm(NrbfClass root, Parser parser)
    {
        var message = new EquipAlarmMessage
        {
            DeviceID = parser.GetField<int>(root, "DeviceID")
        };

        if (!root.Fields.TryGetValue("AlarmDetailDataList", out var rawList))
            throw Invalid("报警消息缺少 AlarmDetailDataList 字段。");

        var listObject = parser.Resolve(rawList);
        if (listObject is null)
        {
            message.AlarmDetailDataList = null;
            return message;
        }

        if (listObject is not NrbfClass listClass ||
            !listClass.TypeName.StartsWith(ListTypePrefix, StringComparison.Ordinal))
            throw Invalid("报警明细列表类型无效。");

        var size = parser.GetField<int>(listClass, "_size");
        if (size is < 0 or > MaxArrayLength)
            throw Invalid("报警明细数量无效。");

        var details = new List<AlarmDetail>();
        if (size > 0)
        {
            if (!listClass.Fields.TryGetValue("_items", out var rawItems))
                throw Invalid("报警明细列表缺少 _items 字段。");

            if (parser.Resolve(rawItems) is not NrbfArray items || items.Items.Count < size)
                throw Invalid("报警明细数组无效。");

            for (var index = 0; index < size; index++)
            {
                var element = parser.Resolve(items.Items[index]);
                if (element is null)
                    continue;

                if (element is not NrbfClass detailClass || detailClass.TypeName != AlarmDetailType)
                    throw Invalid("报警明细类型无效。");

                details.Add(new AlarmDetail
                {
                    Address = parser.GetOptionalString(detailClass, "Address"),
                    Station = parser.GetOptionalString(detailClass, "Station"),
                    AlarmType = parser.GetOptionalString(detailClass, "AlarmType"),
                    Describe = parser.GetOptionalString(detailClass, "Describe"),
                    IsRiseEdge = parser.GetField<bool>(detailClass, "IsRiseEdge"),
                    StartTime = parser.GetField<DateTime>(detailClass, "StartTime"),
                    EndTime = parser.GetField<DateTime>(detailClass, "EndTime")
                });
            }
        }

        message.AlarmDetailDataList = details;
        return message;
    }

    private static InvalidDataException Invalid(string message) => new(message);

    private static void WriteInt32(Stream stream, int value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void WriteLengthPrefixedString(Stream stream, string value)
    {
        var bytes = Utf8.GetBytes(value);
        Write7BitEncodedInt(stream, bytes.Length);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static void Write7BitEncodedInt(Stream stream, int value)
    {
        uint remaining = (uint)value;
        while (remaining >= 0x80)
        {
            stream.WriteByte((byte)(remaining | 0x80));
            remaining >>= 7;
        }
        stream.WriteByte((byte)remaining);
    }

    private static void WriteStringValue(Stream stream, string? value, ref int nextObjectId)
    {
        if (value is null)
        {
            stream.WriteByte(10); // ObjectNull
            return;
        }

        stream.WriteByte(6); // BinaryObjectString
        WriteInt32(stream, nextObjectId++);
        WriteLengthPrefixedString(stream, value);
    }

    private sealed class IncompleteException : Exception;

    private sealed class ObjectRef(int id)
    {
        public int Id { get; } = id;
    }

    private sealed record NullRun(int Count);

    private sealed class NrbfClass(string typeName, Dictionary<string, object?> fields)
    {
        public string TypeName { get; } = typeName;
        public Dictionary<string, object?> Fields { get; } = fields;
    }

    private sealed class NrbfArray(List<object?> items)
    {
        public List<object?> Items { get; } = items;
    }

    private struct MemberType
    {
        public byte BinaryType;
        public byte PrimitiveType;
        public string? ClassName;
    }

    private sealed class ClassMeta(string typeName, string[] memberNames, MemberType[] memberTypes)
    {
        public string TypeName { get; } = typeName;
        public string[] MemberNames { get; } = memberNames;
        public MemberType[] MemberTypes { get; } = memberTypes;
    }

    private sealed class Parser
    {
        private readonly byte[] _data;
        private readonly int _length;
        private readonly Dictionary<int, object?> _objects = [];
        private readonly Dictionary<int, ClassMeta> _metadata = [];
        private readonly Dictionary<int, string> _libraries = [];
        private int _position;
        private int _depth;
        private int _rootId;

        public Parser(byte[] data, int length)
        {
            _data = data;
            _length = length;
        }

        public int Position => _position;

        public object? ParseStream(out int consumed)
        {
            if (ReadByte() != 0)
                throw Invalid("报文缺少 NRBF 序列化头。");

            _rootId = ReadInt32();
            _ = ReadInt32(); // HeaderId
            var major = ReadInt32();
            var minor = ReadInt32();
            if (major != 1 || minor != 0)
                throw Invalid($"不支持的 NRBF 版本 {major}.{minor}。");
            if (_rootId <= 0)
                throw Invalid("NRBF 根对象编号无效。");

            while (true)
            {
                var recordType = ReadByte();
                switch (recordType)
                {
                    case 11: // MessageEnd
                        consumed = _position;
                        if (!_objects.TryGetValue(_rootId, out var root))
                            throw Invalid("NRBF 根对象不存在。");
                        return root;
                    case 12:
                        ParseBinaryLibrary();
                        break;
                    case 0:
                        throw Invalid("重复的 NRBF 序列化头。");
                    default:
                        _ = ParseRecord(recordType);
                        break;
                }
            }
        }

        public object? Resolve(object? value)
        {
            var guard = 0;
            while (value is ObjectRef reference)
            {
                if (!_objects.TryGetValue(reference.Id, out value))
                    throw Invalid($"NRBF 对象引用 {reference.Id} 不存在。");
                if (++guard > MaxObjects)
                    throw Invalid("NRBF 对象引用存在循环。");
            }

            return value switch
            {
                NullRun => null,
                _ => value
            };
        }

        public T GetField<T>(NrbfClass obj, string name)
        {
            if (!obj.Fields.TryGetValue(name, out var raw))
                throw Invalid($"NRBF 对象 {obj.TypeName} 缺少字段 {name}。");

            var value = Resolve(raw);
            if (value is T typed)
                return typed;

            throw Invalid($"NRBF 对象 {obj.TypeName} 的字段 {name} 类型无效。");
        }

        public string? GetOptionalString(NrbfClass obj, string name)
        {
            if (!obj.Fields.TryGetValue(name, out var raw))
                throw Invalid($"NRBF 对象 {obj.TypeName} 缺少字段 {name}。");

            return Resolve(raw) switch
            {
                null => null,
                string text => text,
                _ => throw Invalid($"NRBF 对象 {obj.TypeName} 的字段 {name} 类型无效。")
            };
        }

        private void ParseBinaryLibrary()
        {
            var id = ReadObjectId();
            var name = ReadString(1024);
            _libraries[id] = name;
        }

        private object? ParseRecord(byte recordType)
        {
            switch (recordType)
            {
                case 1:
                    return ParseClassWithId();
                case 4:
                    return ParseClassRecord(systemClass: true);
                case 5:
                    return ParseClassRecord(systemClass: false);
                case 6:
                    return ParseStringRecord();
                case 7:
                    return ParseBinaryArray();
                case 8:
                    return ReadPrimitive(ReadByte());
                case 9:
                    return new ObjectRef(ReadInt32());
                case 10:
                    return null;
                case 13:
                    return new NullRun(ReadByte());
                case 14:
                    return new NullRun(ReadInt32());
                case 15:
                    return ParseArraySinglePrimitive();
                case 16:
                    return ParseArraySingleObject();
                case 17:
                    return ParseArraySingleString();
                default:
                    throw Invalid($"不支持的 NRBF 记录类型 {recordType}。");
            }
        }

        private object? ReadValueRecord()
        {
            var recordType = ReadByte();
            var value = ParseRecord(recordType);
            if (value is NullRun run)
            {
                if (run.Count != 1)
                    throw Invalid("NRBF 空值数量无效。");
                return null;
            }

            return value;
        }

        private ObjectRef ParseClassRecord(bool systemClass)
        {
            EnterDepth();
            try
            {
                var objectId = ReadObjectId();
                var typeName = ReadString(512);
                var memberCount = ReadInt32();
                if (memberCount is < 0 or > MaxMembers)
                    throw Invalid("NRBF 成员数量无效。");

                var memberNames = new string[memberCount];
                for (var index = 0; index < memberCount; index++)
                    memberNames[index] = ReadString(256);

                var memberTypes = ReadMemberTypeInfo(memberCount);
                if (!systemClass)
                    _ = ReadInt32(); // LibraryId

                var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (var index = 0; index < memberCount; index++)
                {
                    if (fields.ContainsKey(memberNames[index]))
                        throw Invalid("NRBF 成员名称重复。");
                    fields[memberNames[index]] = ReadMemberValue(memberTypes[index]);
                }

                if (_objects.ContainsKey(objectId))
                    throw Invalid("NRBF 对象编号重复。");
                AddObject(objectId, new NrbfClass(typeName, fields));
                _metadata[objectId] = new ClassMeta(typeName, memberNames, memberTypes);
                return new ObjectRef(objectId);
            }
            finally
            {
                LeaveDepth();
            }
        }

        private ObjectRef ParseClassWithId()
        {
            EnterDepth();
            try
            {
                var objectId = ReadObjectId();
                var metadataId = ReadInt32();
                if (!_metadata.TryGetValue(metadataId, out var meta))
                    throw Invalid("ClassWithId 引用了未知类型。");

                var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (var index = 0; index < meta.MemberNames.Length; index++)
                    fields[meta.MemberNames[index]] = ReadMemberValue(meta.MemberTypes[index]);

                if (_objects.ContainsKey(objectId))
                    throw Invalid("NRBF 对象编号重复。");
                AddObject(objectId, new NrbfClass(meta.TypeName, fields));
                _metadata[objectId] = meta;
                return new ObjectRef(objectId);
            }
            finally
            {
                LeaveDepth();
            }
        }

        private MemberType[] ReadMemberTypeInfo(int count)
        {
            var types = new MemberType[count];
            for (var index = 0; index < count; index++)
                types[index].BinaryType = ReadByte();

            for (var index = 0; index < count; index++)
            {
                switch (types[index].BinaryType)
                {
                    case 0:
                        types[index].PrimitiveType = ReadByte();
                        break;
                    case 3:
                        types[index].ClassName = ReadString(512);
                        break;
                    case 4:
                        types[index].ClassName = ReadString(512);
                        _ = ReadInt32(); // Class 类型信息中的 LibraryId
                        break;
                    case 7:
                        types[index].PrimitiveType = ReadByte();
                        break;
                    case 1:
                    case 2:
                    case 5:
                    case 6:
                        break;
                    default:
                        throw Invalid($"不支持的 NRBF 成员类型 {types[index].BinaryType}。");
                }
            }

            return types;
        }

        private object? ReadMemberValue(MemberType type)
        {
            if (type.BinaryType == 0)
                return ReadPrimitive(type.PrimitiveType);
            return ReadValueRecord();
        }

        private ObjectRef ParseStringRecord()
        {
            var objectId = ReadObjectId();
            var text = ReadString(MaxStringBytes);
            if (_objects.ContainsKey(objectId))
                throw Invalid("NRBF 对象编号重复。");
            AddObject(objectId, text);
            return new ObjectRef(objectId);
        }

        private ObjectRef ParseBinaryArray()
        {
            EnterDepth();
            try
            {
                var objectId = ReadObjectId();
                var arrayType = ReadByte();
                if (arrayType != 0)
                    throw Invalid("不支持的 NRBF 数组类型。");
                var rank = ReadInt32();
                if (rank != 1)
                    throw Invalid("不支持多维 NRBF 数组。");
                var length = ReadInt32();
                if (length is < 0 or > MaxArrayLength)
                    throw Invalid("NRBF 数组长度无效。");

                var elementType = ReadElementTypeInfo();
                List<object?> items;
                if (elementType.BinaryType == 0)
                {
                    items = new List<object?>(length);
                    for (var index = 0; index < length; index++)
                        items.Add(ReadPrimitive(elementType.PrimitiveType));
                }
                else
                {
                    items = ReadObjectSequence(length);
                }

                if (_objects.ContainsKey(objectId))
                    throw Invalid("NRBF 对象编号重复。");
                AddObject(objectId, new NrbfArray(items));
                return new ObjectRef(objectId);
            }
            finally
            {
                LeaveDepth();
            }
        }

        private ObjectRef ParseArraySinglePrimitive()
        {
            var objectId = ReadObjectId();
            var length = ReadInt32();
            if (length is < 0 or > MaxArrayLength)
                throw Invalid("NRBF 数组长度无效。");
            var primitiveType = ReadByte();
            var items = new List<object?>(length);
            for (var index = 0; index < length; index++)
                items.Add(ReadPrimitive(primitiveType));
            if (_objects.ContainsKey(objectId))
                throw Invalid("NRBF 对象编号重复。");
            AddObject(objectId, new NrbfArray(items));
            return new ObjectRef(objectId);
        }

        private ObjectRef ParseArraySingleObject()
        {
            var objectId = ReadObjectId();
            var length = ReadInt32();
            if (length is < 0 or > MaxArrayLength)
                throw Invalid("NRBF 数组长度无效。");
            var items = ReadObjectSequence(length);
            if (_objects.ContainsKey(objectId))
                throw Invalid("NRBF 对象编号重复。");
            AddObject(objectId, new NrbfArray(items));
            return new ObjectRef(objectId);
        }

        private ObjectRef ParseArraySingleString()
        {
            var objectId = ReadObjectId();
            var length = ReadInt32();
            if (length is < 0 or > MaxArrayLength)
                throw Invalid("NRBF 数组长度无效。");
            var items = ReadObjectSequence(length);
            if (_objects.ContainsKey(objectId))
                throw Invalid("NRBF 对象编号重复。");
            AddObject(objectId, new NrbfArray(items));
            return new ObjectRef(objectId);
        }

        private MemberType ReadElementTypeInfo()
        {
            var binaryType = ReadByte();
            var info = new MemberType { BinaryType = binaryType };
            switch (binaryType)
            {
                case 0:
                case 7:
                    info.PrimitiveType = ReadByte();
                    break;
                case 3:
                    info.ClassName = ReadString(512);
                    break;
                case 4:
                    info.ClassName = ReadString(512);
                    _ = ReadInt32();
                    break;
                case 1:
                case 2:
                case 5:
                case 6:
                    break;
                default:
                    throw Invalid($"不支持的 NRBF 数组元素类型 {binaryType}。");
            }

            return info;
        }

        private List<object?> ReadObjectSequence(int count)
        {
            var items = new List<object?>(Math.Min(count, 64));
            while (items.Count < count)
            {
                var recordType = ReadByte();
                object? value;
                if (recordType == 13)
                {
                    AddNulls(items, ReadByte(), count);
                    continue;
                }
                if (recordType == 14)
                {
                    AddNulls(items, ReadInt32(), count);
                    continue;
                }

                value = ParseRecord(recordType);
                if (value is NullRun run)
                    AddNulls(items, run.Count, count);
                else
                    items.Add(value);
            }

            return items;
        }

        private static void AddNulls(List<object?> items, int count, int total)
        {
            if (count < 0 || count > total - items.Count)
                throw Invalid("NRBF 空值数量无效。");
            for (var index = 0; index < count; index++)
                items.Add(null);
        }

        private void AddObject(int objectId, object value)
        {
            if (_objects.Count >= MaxObjects)
                throw Invalid("NRBF 对象数量超过上限。");
            _objects[objectId] = value;
        }

        private object ReadPrimitive(byte primitiveType)
        {
            switch (primitiveType)
            {
                case 1:
                    return ReadByte() != 0;
                case 2:
                    return ReadByte();
                case 3:
                    return (char)ReadUInt16();
                case 5:
                    ReadSlice(16); // Decimal 不参与外设协议字段
                    return 0m;
                case 6:
                    return BitConverter.Int64BitsToDouble(ReadInt64());
                case 7:
                    return (short)ReadUInt16();
                case 8:
                    return ReadInt32();
                case 9:
                    return ReadInt64();
                case 10:
                    return (sbyte)ReadByte();
                case 11:
                    return BitConverter.Int32BitsToSingle(ReadInt32());
                case 12:
                    return TimeSpan.FromTicks(ReadInt64());
                case 13:
                    try
                    {
                        return DateTime.FromBinary(ReadInt64());
                    }
                    catch (ArgumentException ex)
                    {
                        throw new InvalidDataException("NRBF 日期时间无效。", ex);
                    }
                case 14:
                    return ReadUInt16();
                case 15:
                    return ReadUInt32();
                case 16:
                    return ReadUInt64();
                default:
                    throw Invalid($"不支持的 NRBF 基元类型 {primitiveType}。");
            }
        }

        private int ReadObjectId()
        {
            var id = ReadInt32();
            if (id <= 0)
                throw Invalid("NRBF 对象编号无效。");
            return id;
        }

        private byte ReadByte()
        {
            if (_position >= _length)
                throw new IncompleteException();
            return _data[_position++];
        }

        private ReadOnlySpan<byte> ReadSlice(int length)
        {
            if (length < 0)
                throw Invalid("NRBF 读取长度无效。");
            if (_position + length > _length)
                throw new IncompleteException();
            var slice = _data.AsSpan(_position, length);
            _position += length;
            return slice;
        }

        private int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(ReadSlice(4));
        private long ReadInt64() => BinaryPrimitives.ReadInt64LittleEndian(ReadSlice(8));
        private ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(ReadSlice(2));
        private uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(ReadSlice(4));
        private ulong ReadUInt64() => BinaryPrimitives.ReadUInt64LittleEndian(ReadSlice(8));

        private int Read7BitEncodedInt32()
        {
            var result = 0;
            var shift = 0;
            for (var index = 0; index < 5; index++)
            {
                var current = ReadByte();
                result |= (current & 0x7f) << shift;
                if ((current & 0x80) == 0)
                    return result;
                shift += 7;
            }

            throw Invalid("NRBF 字符串长度前缀无效。");
        }

        private string ReadString(int maxBytes)
        {
            var length = Read7BitEncodedInt32();
            if (length < 0 || length > maxBytes)
                throw Invalid("NRBF 字符串长度无效。");
            var bytes = ReadSlice(length);
            try
            {
                return Utf8.GetString(bytes);
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("NRBF 字符串编码无效。", ex);
            }
        }

        private void EnterDepth()
        {
            if (++_depth > MaxDepth)
                throw Invalid("NRBF 嵌套层次过深。");
        }

        private void LeaveDepth() => _depth--;
    }
}
