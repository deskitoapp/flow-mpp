// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di Props.java + Props14.java (MPXJ) tramite mpxrust (src/blocks/props.rs).
// Header di 16 byte con il numero di voci nell'u16 all'offset 12; ogni voce è
// size:i32, key:i32, ?:i32 + size byte di dati, allineata a 2 byte.

namespace DeskitoFlow.Formats.Mpp.Internal;

internal sealed class Props
{
    private const int HeaderSize = 16;
    private readonly Dictionary<int, byte[]> _map = new();

    public int Count => _map.Count;

    public static Props Parse(byte[] data, string context)
    {
        if (data.Length < HeaderSize)
            throw MppReadException.Corrupt(context, "Props più corto dell'header");

        var props = new Props();
        var headerCount = Bytes.U16(data, 12) ?? 0;
        var pos = HeaderSize;
        var found = 0;
        while (found < headerCount)
        {
            // MPXJ: "if we don't have at least 12 bytes left to read, then bail out"
            if (data.Length - pos < 12) break;
            var size = Bytes.I32(data, pos)!.Value;
            var key = Bytes.I32(data, pos + 4)!.Value;
            pos += 12; // size + key + attributo ignorato

            if (size < 1 || data.Length - pos < size) break;
            props._map[key] = data[pos..(pos + size)];
            pos += size;
            found++;
            if (size % 2 != 0) pos++; // allineamento a 2 byte
        }
        return props;
    }

    public byte[]? ByteArray(int key) => _map.GetValueOrDefault(key);

    public int? I32(int key) => ByteArray(key) is { } b ? Bytes.I32(b, 0) : null;

    public ushort? U16(int key) => ByteArray(key) is { } b ? Bytes.U16(b, 0) : null;

    public string? UnicodeString(int key) => ByteArray(key) is { } b ? Bytes.UnicodeString(b, 0) : null;
}
