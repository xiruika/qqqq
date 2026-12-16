using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Text;
using global::PLC;

namespace Plugins.PLC;

internal sealed class ModbusAsciiClient : IPlcClient
{
    private const int TimeoutMilliseconds = 1000;
    private const int MaxHexCharacters = 510;
    private const int BroadcastDelayMilliseconds = 100;
    private readonly int _frameTimeout;
    private readonly SerialPort _serial;
    private string _request = "";
    private string _response = "";
    private long _duration;

    public ModbusAsciiClient(ConnectionConfiguration connection)
    {
        // Allow a full frame at the configured line speed, in addition to the receive gap.
        _frameTimeout = TimeoutMilliseconds + (MaxHexCharacters + 3) * 12000 / connection.BaudRate;
        _serial = new SerialPort(connection.PortName, connection.BaudRate, connection.Parity,
            connection.DataBits, connection.StopBits)
        {
            Encoding = Encoding.ASCII,
            ReadTimeout = TimeoutMilliseconds,
            WriteTimeout = _frameTimeout
        };
    }

    public bool Connected => _serial.IsOpen;
    public string Diagnostics => $"耗时 {_duration} ms\n请求 {_request}\n响应 {_response}";

    public bool Connect()
    {
        if (!Connected)
            _serial.Open();
        return Connected;
    }

    public bool Reconnect()
    {
        _serial.Close();
        return Connect();
    }

    public void Dispose() => _serial.Dispose();

    public bool Read(AddrInfo address, out object[] values)
    {
        var point = (AddrInfo_MODBUS_RTU)address;
        var addresses = Addresses(point, writing: false, out var quantity);
        var isBit = point.DataType == EDataType.BOOL;
        var readOnly = point.AccessMode == EAccessMode.RO;
        var function = isBit ? (readOnly ? (byte)2 : (byte)1) : (readOnly ? (byte)4 : (byte)3);
        var result = new List<object>();
        foreach (var start in addresses)
        {
            var request = Request(point.DevID, function, start, quantity);
            var response = Exchange(request);
            var expectedBytes = isBit ? (quantity + 7) / 8 : quantity * 2;
            if (response.Length != 3 + expectedBytes || response[2] != expectedBytes)
                throw new IOException("Modbus ASCII 响应数据长度不匹配。");

            var buffer = response[3..];
            if (isBit)
            {
                for (var index = 0; index < quantity; index++)
                    result.Add((byte)((buffer[index / 8] >> (index % 8)) & 1));
            }
            else if (point.DataType == EDataType.STRING)
            {
                ApplyStringOrder(buffer, point.DataFormat);
                result.Add(Encoding.ASCII.GetString(buffer).TrimEnd('\0'));
            }
            else
            {
                result.AddRange(ComFunc.ParseByte(buffer, point.DataType, point.DataFormat));
            }
        }
        values = result.ToArray();
        return true;
    }

    public bool Write(AddrInfo address, string value)
    {
        var point = (AddrInfo_MODBUS_RTU)address;
        var addresses = Addresses(point, writing: true, out var quantity);
        var isBit = point.DataType == EDataType.BOOL;
        var isString = point.DataType == EDataType.STRING;
        var function = isBit ? (byte)15 : (byte)16;
        var values = isString && addresses.Length == 1 ? [value] : value.Split(point.SplitChar);
        var blockLength = isString ? 1 : point.AddrLength;
        if (values.Length != blockLength * addresses.Length)
            throw new InvalidDataException("Modbus ASCII 写入值数量与点位长度不符。");

        // Validate and encode every block before sending any write.
        var blocks = new byte[addresses.Length][];
        for (var index = 0; index < blocks.Length; index++)
        {
            var block = values.AsSpan(index * blockLength, blockLength);
            blocks[index] = isBit ? PackBits(block) : isString
                ? PackString(block[0], quantity, point.DataFormat)
                : ComFunc.PackByte(block.ToArray().Select(item => ParseNumber(item, point.DataType)).ToArray(),
                    point.DataType, point.DataFormat);
        }

        for (var index = 0; index < addresses.Length; index++)
        {
            var data = blocks[index];
            var request = Request(point.DevID, function, addresses[index], quantity, data);
            var response = Exchange(request);
            if (point.DevID != 0 && !response.AsSpan().SequenceEqual(request.AsSpan(0, 6)))
                throw new IOException("Modbus ASCII 写入响应的地址或数量不匹配。");
        }
        return true;
    }

    private byte[] Exchange(byte[] request)
    {
        _serial.DiscardInBuffer();
        var frame = EncodeFrame(request);
        _request = frame.TrimEnd();
        _response = "";
        var watch = Stopwatch.StartNew();
        try
        {
            _serial.Write(frame);
            if (request[0] == 0)
            {
                Thread.Sleep(BroadcastDelayMilliseconds);
                return [];
            }

            var digits = new StringBuilder();
            var started = false;
            while (watch.ElapsedMilliseconds < _frameTimeout)
            {
                _serial.ReadTimeout = Math.Clamp(_frameTimeout - (int)watch.ElapsedMilliseconds, 1, TimeoutMilliseconds);
                var next = (char)_serial.ReadByte();
                if (next == ':')
                {
                    digits.Clear();
                    started = true;
                }
                else if (started && next == '\n')
                {
                    if (digits.Length == 0 || digits[^1] != '\r')
                        throw new IOException("Modbus ASCII 响应缺少 CRLF。");
                    _response = ":" + digits.ToString(0, digits.Length - 1);
                    return DecodeFrame(_response, request[0], request[1]);
                }
                else if (started)
                {
                    digits.Append(next);
                    if (digits.Length > MaxHexCharacters + 1)
                        throw new IOException("Modbus ASCII 响应超过最大帧长。");
                }
            }

            throw new TimeoutException("Modbus ASCII 等待响应超时。");
        }
        finally
        {
            _duration = watch.ElapsedMilliseconds;
        }
    }

    internal static string EncodeFrame(byte[] body) => ":" + Convert.ToHexString(body) + Lrc(body).ToString("X2") + "\r\n";

    internal static byte[] DecodeFrame(string frame, byte station, byte function)
    {
        if (frame.Length < 7 || frame[0] != ':' || frame.Length > MaxHexCharacters + 1)
            throw new IOException("Modbus ASCII 响应帧格式无效。");

        var bytes = Convert.FromHexString(frame.AsSpan(1));
        if (Lrc(bytes) != 0 || bytes[0] != station)
            throw new IOException("Modbus ASCII 响应的 LRC 或站号不匹配。");
        if (bytes[1] == (function | 0x80) && bytes.Length == 4)
            throw new IOException($"Modbus ASCII 从站异常 0x{bytes[2]:X2}。");
        if (bytes[1] != function)
            throw new IOException("Modbus ASCII 响应功能码不匹配。");
        return bytes[..^1];
    }

    private static byte Lrc(ReadOnlySpan<byte> bytes)
    {
        var sum = 0;
        foreach (var value in bytes)
            sum += value;
        return unchecked((byte)-sum);
    }

    private static ushort[] Addresses(AddrInfo_MODBUS_RTU point, bool writing, out ushort quantity)
    {
        var isBit = point.DataType == EDataType.BOOL;
        var span = point.AddrLength * ComFunc.StorageAlloc(point.DataType);
        var maximum = isBit ? (writing ? 1968 : 2000) : (writing ? 123 : 125);
        if (point.DevID > 247 || (!writing && point.DevID == 0) || (writing && point.AccessMode == EAccessMode.RO))
            throw new InvalidDataException("Modbus ASCII 站号或读写权限无效。");
        if (span < 1 || span > maximum)
            throw new InvalidDataException($"Modbus ASCII 当前操作的点位数量须为 1–{maximum}。");

        quantity = (ushort)span;
        return point.AddrLabel.Split(';').Select(label =>
        {
            if (!int.TryParse(label, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ||
                number < 1 || number > 65537 - span)
                throw new InvalidDataException("Modbus ASCII 起点和长度必须位于 1–65536。");
            return (ushort)(number - 1);
        }).ToArray();
    }

    private static byte[] Request(byte station, byte function, ushort address, ushort count, byte[]? data = null)
    {
        var request = new byte[data == null ? 6 : 7 + data.Length];
        request[0] = station;
        request[1] = function;
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(2), address);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(4), count);
        if (data != null)
        {
            request[6] = (byte)data.Length;
            data.CopyTo(request, 7);
        }
        return request;
    }

    private static byte[] PackBits(ReadOnlySpan<string> values)
    {
        var packed = new byte[(values.Length + 7) / 8];
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index].Trim();
            if (value == "1" || bool.TryParse(value, out var flag) && flag)
                packed[index / 8] |= (byte)(1 << (index % 8));
            else if (value != "0" && !bool.TryParse(value, out _))
                throw new FormatException("Modbus ASCII 线圈值须为 0、1、True 或 False。");
        }
        return packed;
    }

    private static object ParseNumber(string value, EDataType type)
    {
        var culture = CultureInfo.InvariantCulture;
        return type switch
        {
            EDataType.SHORT => short.Parse(value, culture),
            EDataType.USHORT => ushort.Parse(value, culture),
            EDataType.INT => int.Parse(value, culture),
            EDataType.UINT => uint.Parse(value, culture),
            EDataType.LONG => long.Parse(value, culture),
            EDataType.ULONG => ulong.Parse(value, culture),
            EDataType.FLOAT => float.Parse(value, culture),
            EDataType.DOUBLE => double.Parse(value, culture),
            _ => throw new InvalidDataException($"Modbus ASCII 不支持数据类型 {type}。")
        };
    }

    private static byte[] PackString(string value, int words, EDataFormat order)
    {
        var buffer = new byte[words * 2];
        if (value.Length > buffer.Length || value.Any(character => character > 127))
            throw new InvalidDataException("Modbus ASCII 字符串须为 ASCII，且每个寄存器最多存两个字符。");
        Encoding.ASCII.GetBytes(value.AsSpan(), buffer);
        ApplyStringOrder(buffer, order);
        return buffer;
    }

    private static void ApplyStringOrder(byte[] bytes, EDataFormat order)
    {
        if (order != EDataFormat.BA)
            return;
        for (var index = 0; index < bytes.Length; index += 2)
            (bytes[index], bytes[index + 1]) = (bytes[index + 1], bytes[index]);
    }
}
