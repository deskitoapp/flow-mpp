// SPDX-License-Identifier: LGPL-2.1-or-later
// Port del percorso attività di MPP14Reader.java (MPXJ) tramite mpxrust
// (src/reader/tasks.rs): createTaskMap, lettura dei campi via FieldMap, flag
// booleani dai byte di FixedMeta per versione, regola "scheduled → actual".
// Campi aggiuntivi (date effettive, costi, baseline, attiva) da zaf-mpp
// (src/reader/mpp14.rs) e mppgo (mpp/task.go).

namespace DeskitoFlow.Formats.Mpp.Internal;

internal sealed class TaskBlocks
{
    public required VarMeta VarMeta { get; init; }
    public required Var2Data VarData { get; init; }
    public required FixedMeta FixedMeta { get; init; }
    public required FixedData FixedData { get; init; }
    public required FixedMeta Fixed2Meta { get; init; }
    public required FixedData Fixed2Data { get; init; }
}

internal static class TaskReader
{
    // Dimensioni dei FixedMeta (MPP14Reader): attività 47; Fixed2Meta varia 92–96.
    private const int TaskFixedMetaItemSize = 47;
    private static readonly int[] TaskFixed2MetaItemSizes = [92, 93, 94, 95, 96];
    private const int NullTaskBlockSize = 16;

    public static TaskBlocks ReadBlocks(MppContainer c)
    {
        const string dir = "TBkndTask";
        var varMeta = VarMeta.Parse(c.Stream($"{dir}/VarMeta"), dir);
        var varData = Var2Data.Parse(varMeta, c.Stream($"{dir}/Var2Data"));
        var fixedMeta = FixedMeta.Parse(c.Stream($"{dir}/FixedMeta"), TaskFixedMetaItemSize, dir);
        // maxExpectedSize = 0: MPXJ limita con maxFixedDataSize della FieldMap, che noi
        // sottostimiamo; senza limite il taglio per offset coincide con MPXJ sui file sani.
        var fixedData = FixedData.Parse(fixedMeta, c.Stream($"{dir}/FixedData"), 0);
        var fixed2Meta = FixedMeta.ParseWithCandidateSizes(
            c.Stream($"{dir}/Fixed2Meta"), fixedData.ItemCount, TaskFixed2MetaItemSizes, dir);
        var fixed2Data = FixedData.Parse(fixed2Meta, c.Stream($"{dir}/Fixed2Data"), 0);
        return new TaskBlocks
        {
            VarMeta = varMeta, VarData = varData,
            FixedMeta = fixedMeta, FixedData = fixedData,
            Fixed2Meta = fixed2Meta, Fixed2Data = fixed2Data,
        };
    }

    /// <summary>Port di MPP14Reader.createTaskMap: uid → indice del blocco (null = attività cancellata).</summary>
    internal static SortedDictionary<int, int?> CreateTaskMap(FieldMap fm, TaskBlocks b)
    {
        var map = new SortedDictionary<int, int?>();
        var uidOffset = fm.FixedOffset(TaskField.UniqueId)?.offset ?? 0;
        var maxSize = fm.MaxFixedDataSize(0);

        // MPXJ: i primi 3 item non sono attività; si scorre all'indietro perché, in caso
        // di duplicati, la versione giusta è l'ultima (mpxj#152).
        for (var index = b.FixedMeta.ItemCount - 1; index >= 3; index--)
        {
            if (b.FixedData.Item(index) is not { } data || b.Fixed2Data.Item(index) is null) continue;
            var flags = b.FixedMeta.Item(index) is { } m ? Bytes.I32(m, 0) ?? 0 : 0;

            if ((flags & 0x02) != 0)
            {
                // attività cancellata: Project conserva solo uno short con l'uid
                if (Bytes.U16(data, 0) is { } deletedUid) map.TryAdd(deletedUid, null);
                continue;
            }

            if (data.Length == NullTaskBlockSize)
            {
                if (Bytes.I32(data, 0) is { } nullUid) map.TryAdd(nullUid, index);
                continue;
            }

            // euristica MPXJ: con più del 75% della dimensione attesa il blocco è valido
            if (maxSize != 0 && data.Length * 100 / maxSize <= 75) continue;
            if (Bytes.I32(data, uidOffset) is not { } uid) continue;

            var already = map.ContainsKey(uid);
            // MPXJ: un uid ripetuto si sovrascrive solo se ha var data (non è un fantasma)
            // e il flag 0x04 è spento
            if (!already || (b.VarMeta.HasEntries(uid) && (flags & 0x04) == 0))
                map[uid] = index;
        }
        return map;
    }

    /// <summary>Bit booleani nei byte di FixedMeta/Fixed2Meta, per versione (tabelle PROJECT20xx_* di MPP14Reader).</summary>
    private readonly record struct MetaBits((int, byte) Milestone, (int, byte) Manual, (int, byte) Active);

    private static MetaBits BitsFor(int applicationVersion) => applicationVersion <= 14
        ? new MetaBits(Milestone: (8, 0x20), Manual: (8, 0x08), Active: (8, 0x04))   // versione 2010
        : new MetaBits(Milestone: (10, 0x02), Manual: (8, 0x80), Active: (8, 0x40)); // 2013 e 2016+

    private static bool? Bit(byte[]? data, (int offset, byte mask) bit) =>
        data is not null && bit.offset < data.Length ? (data[bit.offset] & bit.mask) != 0 : null;

    /// <summary>Legge un campo risolvendone la posizione tramite la FieldMap.</summary>
    private readonly struct FieldReader(FieldMap fm, int uid, byte[] data, byte[]? data2, Var2Data varData)
    {
        public byte[]? BytesOf(int field, bool varFallback = false)
        {
            var loc = fm.Location(field);
            switch (loc.Store)
            {
                case FieldStore.FixedData:
                    var d = loc.Block == 0 ? data : data2;
                    return d is not null && loc.Offset < d.Length ? d[loc.Offset..] : null;
                case FieldStore.VarData:
                    return varData.ByteArray(uid, loc.VarKey);
                default:
                    // zaf-mpp: alcuni campi var (baseline) si leggono con la chiave = indice del campo
                    return varFallback ? varData.ByteArray(uid, field) : null;
            }
        }

        public int? I32(int field) => BytesOf(field) is { } b ? Bytes.I32(b, 0) : null;
        public ushort? U16(int field) => BytesOf(field) is { } b ? Bytes.U16(b, 0) : null;

        public string? Text(int field)
        {
            // trim: Project conserva spazi accidentali che nessuno vuole
            var s = BytesOf(field) is { } b ? Bytes.UnicodeString(b, 0)?.Trim() : null;
            return string.IsNullOrEmpty(s) ? null : s;
        }

        /// <summary>
        /// Note: MPXJ le legge come stringa a 8 bit (di solito RTF). Se i byte sembrano UTF-16
        /// (secondo byte nullo) si legge come Unicode, per sicurezza.
        /// </summary>
        public string? Notes()
        {
            if (BytesOf(TaskField.Notes) is not { Length: > 0 } b) return null;
            var s = b.Length >= 2 && b[0] != 0 && b[1] == 0 ? Bytes.UnicodeString(b, 0) : Bytes.AnsiString(b, 0);
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }

        public DateTime? Timestamp(int field, bool varFallback = false) =>
            BytesOf(field, varFallback) is { } b ? Decode.Timestamp(b, 0) : null;

        public double? Work(int field) => BytesOf(field) is { } b ? Decode.WorkHours(b, 0) : null;

        public decimal? Currency(int field, bool varFallback = false) =>
            BytesOf(field, varFallback) is { } b ? Decode.Currency(b, 0) : null;
    }

    public static List<MppTask> ReadTasks(FieldMap fm, TaskBlocks blocks, int applicationVersion, double minutesPerDay)
    {
        var bits = BitsFor(applicationVersion);
        var taskMap = CreateTaskMap(fm, blocks);
        var tasks = new List<MppTask>();

        foreach (var (uid, slot) in taskMap)
        {
            if (slot is not { } index) continue; // cancellata
            if (blocks.FixedData.Item(index) is not { } data) continue;
            if (data.Length == NullTaskBlockSize) continue; // attività nulla: riga vuota, senza dati

            var meta = blocks.FixedMeta.Item(index);
            var meta2 = blocks.Fixed2Meta.Item(index);
            var r = new FieldReader(fm, uid, data, blocks.Fixed2Data.Item(index), blocks.VarData);

            var manual = Bit(meta2, bits.Manual) ?? false;

            // MPP14Reader: per le attività automatiche valgono le date "scheduled"
            var start = r.Timestamp(TaskField.Start);
            var finish = r.Timestamp(TaskField.Finish);
            var scheduledStart = r.Timestamp(TaskField.ScheduledStart);
            var scheduledFinish = r.Timestamp(TaskField.ScheduledFinish);
            if (start is null || (!manual && scheduledStart is not null)) start = scheduledStart;
            if (finish is null || (!manual && scheduledFinish is not null)) finish = scheduledFinish;

            double? durationDays = null;
            if (r.I32(TaskField.ScheduledDuration) is { } tenths)
                durationDays = Decode.DurationToDays(tenths, Decode.Units(r.U16(TaskField.DurationUnits) ?? 7), minutesPerDay);

            int? parentUid = r.I32(TaskField.ParentTaskUniqueId) is { } p && p >= 0 && p != uid ? p : null;
            var notes = r.Notes() is { } n ? RtfText.Strip(n).Trim() : null;

            tasks.Add(new MppTask
            {
                UniqueId = uid,
                Id = r.I32(TaskField.Id) is { } id && id >= 0 ? id : null,
                Name = r.Text(TaskField.Name),
                Wbs = r.Text(TaskField.Wbs),
                OutlineLevel = r.U16(TaskField.OutlineLevelAlt) ?? r.U16(TaskField.OutlineLevel),
                ParentUniqueId = parentUid,
                IsMilestone = Bit(meta, bits.Milestone) ?? false,
                IsManuallyScheduled = manual,
                // bit spento = attività disattivata esplicitamente (disponibile dalla versione 2010)
                IsActive = Bit(meta2, bits.Active) ?? true,
                Start = start,
                Finish = finish,
                ActualStart = r.Timestamp(TaskField.ActualStart),
                ActualFinish = r.Timestamp(TaskField.ActualFinish),
                DurationDays = durationDays,
                WorkHours = r.Work(TaskField.Work),
                PercentComplete = r.BytesOf(TaskField.PercentComplete) is { } pc ? Decode.Percentage(pc, 0) : null,
                Priority = r.U16(TaskField.Priority),
                ConstraintType = r.U16(TaskField.ConstraintType) is { } ct && ct <= 7 ? (MppConstraintType)ct : null,
                ConstraintDate = r.Timestamp(TaskField.ConstraintDate),
                Deadline = r.Timestamp(TaskField.Deadline),
                Cost = r.Currency(TaskField.Cost),
                ActualCost = r.Currency(TaskField.ActualCost),
                FixedCost = r.Currency(TaskField.FixedCost),
                // Project scrive le baseline "semplici" solo se fissate con date esplicite;
                // altrimenti registra le varianti "estimated" (MPPReader.copyEstimatedBaselineFields).
                BaselineStart = r.Timestamp(TaskField.BaselineStart, varFallback: true)
                                ?? r.Timestamp(TaskField.BaselineEstimatedStart, varFallback: true),
                BaselineFinish = r.Timestamp(TaskField.BaselineFinish, varFallback: true)
                                 ?? r.Timestamp(TaskField.BaselineEstimatedFinish, varFallback: true),
                BaselineCost = r.Currency(TaskField.BaselineCost, varFallback: true),
                Notes = string.IsNullOrEmpty(notes) ? null : notes,
            });
        }

        // riepilogo = qualche attività la ha come padre (MPXJ: hasChildTasks)
        var parents = tasks.Where(t => t.ParentUniqueId is not null).Select(t => t.ParentUniqueId!.Value).ToHashSet();
        foreach (var t in tasks) t.IsSummary = parents.Contains(t.UniqueId);
        return tasks;
    }
}
