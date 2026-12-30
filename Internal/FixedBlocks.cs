// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di FixedMeta.java e FixedData.java (MPXJ) tramite mpxrust
// (src/blocks/fixed_meta.rs, src/blocks/fixed_data.rs).

namespace DeskitoFlow.Formats.Mpp.Internal;

/// <summary>
/// Metadati dei blocchi a dimensione fissa: header di 16 byte, poi item di dimensione nota.
/// Come MPXJ, il numero di item si ricalcola dalla lunghezza dello stream.
/// L'offset del blocco dati corrispondente sta nei byte [4..8] di ogni item.
/// </summary>
internal sealed class FixedMeta
{
    private const int HeaderSize = 16;
    private readonly byte[][] _items;

    private FixedMeta(byte[][] items) => _items = items;

    public int ItemCount => _items.Length;

    public static FixedMeta Parse(byte[] data, int itemSize, string context)
    {
        var magic = Bytes.U32(data, 0)
            ?? throw MppReadException.Corrupt(context, "FixedMeta più corto dell'header");
        if (magic != VarMeta.BlockMagic)
            throw MppReadException.Corrupt(context, $"magic FixedMeta non valido: 0x{magic:X8}");
        if (itemSize <= 0 || data.Length < HeaderSize)
            throw MppReadException.Corrupt(context, "FixedMeta vuoto o itemSize 0");

        var adjusted = (data.Length - HeaderSize) / itemSize;
        var items = new byte[adjusted][];
        for (var i = 0; i < adjusted; i++)
        {
            var start = HeaderSize + i * itemSize;
            items[i] = data[start..(start + itemSize)];
        }
        return new FixedMeta(items);
    }

    /// <summary>
    /// Sceglie la dimensione dell'item tra più candidati (MPXJ: Fixed2Meta delle attività,
    /// 92–96 byte a seconda della versione). <paramref name="otherBlockCount"/> è il numero
    /// di item di un blocco fratello già letto e fa da spareggio.
    /// </summary>
    public static FixedMeta ParseWithCandidateSizes(byte[] data, int otherBlockCount, int[] candidates, string context)
    {
        var itemCount = (long)(Bytes.U32(data, 8) ?? 0);
        var available = Math.Max(0, data.Length - HeaderSize);

        var itemSize = candidates[0];
        var distance = long.MinValue;
        foreach (var test in candidates)
        {
            if (test == 0 || available % test != 0) continue;
            if (available / test == otherBlockCount)
            {
                itemSize = test;
                break;
            }
            // regola empirica di MPXJ: il più vicino per difetto
            var testDistance = itemCount * test - available;
            if (testDistance <= 0 && testDistance > distance)
            {
                itemSize = test;
                distance = testDistance;
            }
        }
        return Parse(data, itemSize, context);
    }

    public byte[]? Item(int index) => index >= 0 && index < _items.Length ? _items[index] : null;

    /// <summary>Offset, dentro il FixedData, del blocco dati dell'item <paramref name="index"/>.</summary>
    public int? DataOffset(int index) => Item(index) is { } m ? Bytes.I32(m, 4) : null;
}

/// <summary>Blocchi di dati a dimensione limitata, indirizzati da un <see cref="FixedMeta"/>.</summary>
internal sealed class FixedData
{
    private readonly byte[]?[] _items;

    private FixedData(byte[]?[] items) => _items = items;

    public int ItemCount => _items.Length;

    public byte[]? Item(int index) => index >= 0 && index < _items.Length ? _items[index] : null;

    /// <summary>
    /// La dimensione di ogni item è la distanza dall'offset dell'item successivo (l'ultimo arriva
    /// a fine stream), con le stesse correzioni di MPXJ. <paramref name="maxExpectedSize"/> = 0
    /// significa "senza limite".
    /// </summary>
    public static FixedData Parse(FixedMeta meta, byte[] data, int maxExpectedSize)
    {
        var count = meta.ItemCount;
        var items = new byte[]?[count];
        for (var index = 0; index < count; index++)
        {
            if (meta.DataOffset(index) is not { } itemOffset || itemOffset < 0 || itemOffset > data.Length)
                continue;

            long itemSize;
            if (index + 1 == count)
                itemSize = data.Length - itemOffset;
            else if (meta.DataOffset(index + 1) is { } next)
                itemSize = (long)next - itemOffset;
            else
                continue;

            var available = data.Length - itemOffset;
            if (itemSize < 0 || itemSize > available)
                itemSize = maxExpectedSize == 0 ? available : Math.Min(maxExpectedSize, available);
            if (maxExpectedSize != 0 && itemSize > maxExpectedSize)
                itemSize = maxExpectedSize;

            if (itemSize > 0)
                items[index] = data[itemOffset..(itemOffset + (int)itemSize)];
        }
        return new FixedData(items);
    }

    /// <summary>Dimensione item forzata, agli offset del meta (MPXJ: ConstraintFactory, item da 20 byte).</summary>
    public static FixedData ParseWithItemSize(FixedMeta meta, byte[] data, int itemSize)
    {
        var items = new byte[]?[meta.ItemCount];
        for (var index = 0; index < items.Length; index++)
        {
            if (meta.DataOffset(index) is not { } offset || offset < 0 || offset > data.Length) continue;
            var size = Math.Min(itemSize, data.Length - offset);
            if (size > 0) items[index] = data[offset..(offset + size)];
        }
        return new FixedData(items);
    }

    /// <summary>Item consecutivi di dimensione fissa, senza meta (MPXJ: assegnazioni, 110 byte).</summary>
    public static FixedData ParseSequential(byte[] data, int itemSize)
    {
        var count = itemSize > 0 ? data.Length / itemSize : 0;
        var items = new byte[]?[count];
        for (var i = 0; i < count; i++)
            items[i] = data[(i * itemSize)..((i + 1) * itemSize)];
        return new FixedData(items);
    }
}
