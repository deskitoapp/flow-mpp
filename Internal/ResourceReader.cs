// SPDX-License-Identifier: LGPL-2.1-or-later
// Port semplificato di MPP14Reader.processResourceData e ResourceAssignmentFactory (MPXJ)
// tramite mpxrust (src/reader/resources.rs): identità della risorsa e assegnazioni
// attività↔risorsa con unità e lavoro. I FixedData di entrambi passano dall'offuscamento XOR.

namespace DeskitoFlow.Formats.Mpp.Internal;

internal static class ResourceReader
{
    /// <summary>MicrosoftProjectConstants.ASSIGNMENT_NULL_RESOURCE_ID (MPXJ).</summary>
    private const int NullResourceId = -65535;

    public static List<MppResource> ReadResources(MppContainer c, FieldMap fm)
    {
        const string dir = "TBkndRsc";
        if (!c.HasStream($"{dir}/VarMeta") || !c.HasStream($"{dir}/Var2Data")) return [];
        var varMeta = VarMeta.Parse(c.Stream($"{dir}/VarMeta"), dir);
        var varData = Var2Data.Parse(varMeta, c.Stream($"{dir}/Var2Data"));

        var nameKey = fm.VarKey(ResourceField.Name) ?? ResourceField.Name;
        var emailKey = fm.VarKey(ResourceField.EmailAddress) ?? ResourceField.EmailAddress;

        var resources = new List<MppResource>();
        foreach (var uid in varMeta.UniqueIds)
        {
            var name = NonEmpty(varData.UnicodeString(uid, nameKey));
            var email = NonEmpty(varData.UnicodeString(uid, emailKey));
            if (name is not null || email is not null)
                resources.Add(new MppResource { UniqueId = uid, Name = name, Email = email });
        }
        return resources;
    }

    public static List<MppAssignment> ReadAssignments(MppContainer c, FieldMap fm, HashSet<int> validTaskUids)
    {
        const string dir = "TBkndAssn";
        if (!c.HasStream($"{dir}/VarMeta") || !c.HasStream($"{dir}/FixedData")) return [];
        var varMeta = VarMeta.Parse(c.Stream($"{dir}/VarMeta"), dir);
        var varData = Var2Data.Parse(varMeta, c.Stream($"{dir}/Var2Data"));
        // item sequenziali da 110 byte (MPP14Reader: new FixedData(110, ...))
        var data = FixedData.ParseSequential(c.StreamDecrypted($"{dir}/FixedData"), 110);

        int? Off(int field) => fm.FixedOffset(field)?.offset;
        var uidOff = Off(AssignmentField.UniqueId) ?? 0;
        var taskOff = Off(AssignmentField.TaskUniqueId) ?? 4;
        var rscOff = Off(AssignmentField.ResourceUniqueId) ?? 8;

        var assignments = new List<MppAssignment>();
        for (var index = 0; index < data.ItemCount; index++)
        {
            if (data.Item(index) is not { } item) continue;
            if (Bytes.I32(item, uidOff) is not { } uid) continue;
            // ResourceAssignmentFactory: solo le assegnazioni presenti nel VarMeta
            if (!varMeta.HasEntries(uid)) continue;
            if (Bytes.I32(item, taskOff) is not { } taskUid || taskUid <= 0) continue;
            if (Bytes.I32(item, rscOff) is not { } rscUid || rscUid == NullResourceId || rscUid < 0) continue;
            if (!validTaskUids.Contains(taskUid)) continue;

            // WORK e UNITS possono stare nei dati fissi o variabili, secondo la mappa
            double? ReadF64(int field)
            {
                if (fm.FixedOffset(field) is { block: 0 } f) return Bytes.F64(item, f.offset);
                return fm.VarKey(field) is { } key && varData.ByteArray(uid, key) is { } b ? Bytes.F64(b, 0) : null;
            }

            assignments.Add(new MppAssignment(
                taskUid,
                rscUid,
                ReadF64(AssignmentField.Units) is { } u ? u / 100.0 : null,
                ReadF64(AssignmentField.Work) is { } w ? (Math.Abs(w) < 1000.0 ? 0.0 : w / 60000.0) : null));
        }
        return assignments;
    }

    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
