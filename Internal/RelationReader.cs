// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di ConstraintFactory.java (MPXJ) tramite mpxrust (src/reader/relations.rs).
// FixedMeta con item da 10 byte, FixedData con item forzati a 20 byte agli offset del meta.
// Il ritardo (lag) cambia posizione con la versione: >2010 lag a 14 e unità a 18;
// 2010 lag a 16 e unità a 14.

namespace DeskitoFlow.Formats.Mpp.Internal;

internal static class RelationReader
{
    public static void Attach(MppContainer c, List<MppTask> tasks, double minutesPerDay)
    {
        const string dir = "TBkndCons";
        // i progetti senza collegamenti possono non avere lo storage
        if (!c.HasStream($"{dir}/FixedMeta") || !c.HasStream($"{dir}/FixedData")) return;

        var meta = FixedMeta.Parse(c.Stream($"{dir}/FixedMeta"), 10, dir);
        var data = FixedData.ParseWithItemSize(meta, c.StreamDecrypted($"{dir}/FixedData"), 20);

        var (durationOffset, unitsOffset) = c.ApplicationVersion > 14 ? (14, 18) : (16, 14);
        var bySuccessor = new Dictionary<int, List<MppRelation>>();

        for (var index = 0; index < meta.ItemCount; index++)
        {
            // flag di cancellazione: solo lo short iniziale (MPXJ, bug SourceForge 2209477)
            if ((meta.Item(index) is { } m ? Bytes.U16(m, 0) ?? 1 : 1) != 0) continue;
            if (data.Item(index) is not { Length: >= 14 } item) continue;

            var pred = Bytes.I32(item, 4) ?? 0;
            var succ = Bytes.I32(item, 8) ?? 0;
            // collegamenti con l'attività riepilogo del progetto o circolari: non validi
            if (pred <= 0 || succ <= 0 || pred == succ) continue;

            var type = (Bytes.U16(item, 12) ?? 1) switch
            {
                0 => MppRelationType.FinishFinish,
                2 => MppRelationType.StartFinish,
                3 => MppRelationType.StartStart,
                _ => MppRelationType.FinishStart, // 1 e sconosciuti (default MPXJ)
            };

            var lagDays = 0.0;
            if (Bytes.I32(item, durationOffset) is { } tenths)
                lagDays = Decode.DurationToDays(tenths, Decode.Units(Bytes.U16(item, unitsOffset) ?? 7), minutesPerDay) ?? 0.0;

            if (!bySuccessor.TryGetValue(succ, out var list)) bySuccessor[succ] = list = [];
            list.Add(new MppRelation(pred, type, lagDays));
        }

        foreach (var task in tasks)
            if (bySuccessor.TryGetValue(task.UniqueId, out var rels))
                task.Predecessors.AddRange(rels);
    }
}
