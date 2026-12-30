// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di VarMeta12.java e Var2Data.java (MPXJ) tramite mpxrust
// (src/blocks/var_meta.rs, src/blocks/var2_data.rs).

namespace DeskitoFlow.Formats.Mpp.Internal;

/// <summary>
/// Metadati dei dati a lunghezza variabile: header di 24 byte, poi voci da 12 byte
/// <c>uid:i32, offset:i32, tipo:u16, ?:u16</c>.
/// </summary>
internal sealed class VarMeta
{
    public const uint BlockMagic = 0xFADFADBA;
    private const int HeaderSize = 24;
    private const int EntrySize = 12;

    private readonly SortedDictionary<int, Dictionary<int, int>> _table = new();
    internal readonly List<int> SortedOffsets = new();

    public static VarMeta Parse(byte[] data, string context)
    {
        var magic = Bytes.U32(data, 0)
            ?? throw MppReadException.Corrupt(context, "VarMeta più corto dell'header");
        // MPXJ: un VarMeta valido può avere magic zero e Project lo legge comunque.
        if (magic != BlockMagic && magic != 0)
            throw MppReadException.Corrupt(context, $"magic VarMeta non valido: 0x{magic:X8}");

        var meta = new VarMeta();
        var itemCount = (long)(Bytes.U32(data, 8) ?? 0);
        var pos = HeaderSize;
        for (long i = 0; i < itemCount; i++)
        {
            if (pos + EntrySize > data.Length) break; // MPXJ si ferma senza errore
            var uid = Bytes.I32(data, pos)!.Value;
            var offset = Bytes.I32(data, pos + 4)!.Value;
            var type = (int)Bytes.U16(data, pos + 8)!.Value;
            if (!meta._table.TryGetValue(uid, out var byType))
                meta._table[uid] = byType = new Dictionary<int, int>();
            byType[type] = offset;
            meta.SortedOffsets.Add(offset);
            pos += EntrySize;
        }
        meta.SortedOffsets.Sort();
        return meta;
    }

    public IEnumerable<int> UniqueIds => _table.Keys;

    public int? Offset(int uid, int type) =>
        _table.TryGetValue(uid, out var byType) && byType.TryGetValue(type, out var o) ? o : null;

    public bool HasEntries(int uid) => _table.TryGetValue(uid, out var byType) && byType.Count > 0;
}

/// <summary>Dati a lunghezza variabile: a ogni offset del VarMeta c'è <c>size:i32</c> + size byte.</summary>
internal sealed class Var2Data
{
    private readonly Dictionary<int, byte[]> _map = new();
    private readonly VarMeta _meta;

    private Var2Data(VarMeta meta) => _meta = meta;

    public static Var2Data Parse(VarMeta meta, byte[] data)
    {
        var v = new Var2Data(meta);
        foreach (var offset in meta.SortedOffsets)
        {
            if (offset < 0 || offset >= data.Length || v._map.ContainsKey(offset)) continue;
            var size = Bytes.I32(data, offset);
            // MPXJ: "Try our best to handle corrupt files gracefully"
            if (size is null || size < 0 || (long)offset + 4 + size.Value > data.Length) continue;
            v._map[offset] = data[(offset + 4)..(offset + 4 + size.Value)];
        }
        return v;
    }

    public byte[]? ByteArray(int uid, int type) =>
        _meta.Offset(uid, type) is { } o ? _map.GetValueOrDefault(o) : null;

    public string? UnicodeString(int uid, int type) =>
        ByteArray(uid, type) is { } b ? Bytes.UnicodeString(b, 0) : null;
}
