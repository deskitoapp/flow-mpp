// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di MPPUtility.java (MPXJ) tramite mpxrust (src/util.rs).
// Tutte le letture restituiscono null quando i dati non bastano: i .mpp reali
// contengono blocchi troncati e MPXJ li tollera.

using System.Buffers.Binary;
using System.Text;

namespace DeskitoFlow.Formats.Mpp.Internal;

internal static class Bytes
{
    public static ushort? U16(ReadOnlySpan<byte> data, int offset) =>
        offset >= 0 && offset + 2 <= data.Length ? BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]) : null;

    public static int? I32(ReadOnlySpan<byte> data, int offset) =>
        offset >= 0 && offset + 4 <= data.Length ? BinaryPrimitives.ReadInt32LittleEndian(data[offset..]) : null;

    public static uint? U32(ReadOnlySpan<byte> data, int offset) =>
        offset >= 0 && offset + 4 <= data.Length ? BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]) : null;

    public static double? F64(ReadOnlySpan<byte> data, int offset) =>
        offset >= 0 && offset + 8 <= data.Length ? BinaryPrimitives.ReadDoubleLittleEndian(data[offset..]) : null;

    public static byte? U8(ReadOnlySpan<byte> data, int offset) =>
        offset >= 0 && offset < data.Length ? data[offset] : null;

    /// <summary>Stringa UTF-16LE terminata da 0x0000 (o dalla fine dei dati).</summary>
    public static string? UnicodeString(ReadOnlySpan<byte> data, int offset)
    {
        if (offset < 0 || offset > data.Length) return null;
        var slice = data[offset..];
        var end = 0;
        while (end + 1 < slice.Length && !(slice[end] == 0 && slice[end + 1] == 0))
            end += 2;
        if (end + 1 >= slice.Length) end = slice.Length & ~1;
        return Encoding.Unicode.GetString(slice[..end]);
    }

    /// <summary>Stringa a 8 bit (Windows-1252) terminata da 0x00, come MPPUtility.getString.</summary>
    public static string AnsiString(ReadOnlySpan<byte> data, int offset)
    {
        if (offset < 0 || offset >= data.Length) return string.Empty;
        var slice = data[offset..];
        var end = slice.IndexOf((byte)0);
        if (end < 0) end = slice.Length;
        var chars = new char[end];
        for (var i = 0; i < end; i++) chars[i] = RtfText.Cp1252(slice[i]);
        return new string(chars);
    }
}
