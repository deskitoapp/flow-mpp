// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di FieldMap.java + FieldMap14.java (MPXJ) tramite mpxrust (src/field_map.rs).
// Indici dei campi da MPPTaskField / MPPResourceField / MPPAssignmentField (MPXJ),
// verificati su mpxrust, zaf-mpp (src/reader/mpp14.rs) e mppgo (mpp/task.go).
//
// La mappa è serializzata DENTRO ogni .mpp (chiavi *_FIELD_MAP del Props di progetto)
// come voci da 28 byte: gli offset NON sono costanti tra un file e l'altro.

namespace DeskitoFlow.Formats.Mpp.Internal;

internal static class TaskField
{
    public const int Work = 0;
    public const int Cost = 5;
    public const int BaselineCost = 6;
    public const int ActualCost = 7;
    public const int FixedCost = 8;
    public const int Name = 14;
    public const int Notes = 15;
    public const int Wbs = 16;
    public const int ConstraintType = 17;
    public const int ConstraintDate = 18;
    public const int Id = 23;
    public const int Priority = 25;
    /// <summary>In MPP14 29/35/36 sono le varianti "scheduled".</summary>
    public const int ScheduledDuration = 29;
    public const int DurationUnits = 30;
    public const int PercentComplete = 32;
    public const int ScheduledStart = 35;
    public const int ScheduledFinish = 36;
    public const int ActualStart = 41;
    public const int ActualFinish = 42;
    public const int BaselineEstimatedStart = 43;
    public const int BaselineEstimatedFinish = 44;
    public const int OutlineLevel = 85;
    public const int UniqueId = 86;
    public const int ParentTaskUniqueId = 160;
    public const int OutlineLevelAlt = 249;
    public const int Deadline = 437;
    /// <summary>"Task Start"/"Task Finish" in MPP14: date delle attività manuali.</summary>
    public const int Start = 1283;
    public const int Finish = 1284;
    public const int BaselineStart = 1299;
    public const int BaselineFinish = 1300;
}

internal static class ResourceField
{
    public const int Name = 1;
    public const int EmailAddress = 35;
}

internal static class AssignmentField
{
    public const int UniqueId = 0;
    public const int TaskUniqueId = 1;
    public const int ResourceUniqueId = 2;
    public const int Units = 7;
    public const int Work = 8;
}

internal enum FieldStore { Unknown, FixedData, VarData, MetaData }

internal readonly record struct FieldLocation(FieldStore Store, int Block = 0, int Offset = 0, int VarKey = 0);

internal sealed class FieldMap
{
    // Chiavi Props delle mappe serializzate (PropsKey.java).
    private static readonly int[] TaskKeys = [131092, 50331668];
    private static readonly int[] ResourceKeys = [131093, 50331669];
    private static readonly int[] AssignmentKeys = [131095, 50331671];

    // Basi dei fieldID per entità.
    private const int TaskFieldBase = 0x0B400000;
    private const int ResourceFieldBase = 0x0C400000;
    private const int AssignmentFieldBase = 0x0F400000;

    private readonly Dictionary<int, FieldLocation> _items = new();
    private readonly int[] _maxFixedSize = new int[2];

    public static FieldMap ForTasks(Props props) => Create(props, TaskKeys, TaskFieldBase, "TASK_FIELD_MAP");
    public static FieldMap ForResources(Props props) => Create(props, ResourceKeys, ResourceFieldBase, "RESOURCE_FIELD_MAP");
    public static FieldMap ForAssignments(Props props) => Create(props, AssignmentKeys, AssignmentFieldBase, "ASSIGNMENT_FIELD_MAP");

    private static FieldMap Create(Props props, int[] keys, int fieldBase, string context)
    {
        var data = keys.Select(props.ByteArray).FirstOrDefault(b => b is not null)
            // MPXJ ripiega su tabelle predefinite; mpxrust documenta che i file reali
            // contengono sempre la mappa serializzata.
            ?? throw MppReadException.Corrupt(context, "il file non contiene la mappa dei campi");
        return Parse(data, fieldBase);
    }

    /// <summary>Port di FieldMap.createFieldMap: voci da 28 byte.</summary>
    internal static FieldMap Parse(byte[] data, int fieldBase)
    {
        var map = new FieldMap();
        var lastOffset = 0;
        var block = 0;

        for (var index = 0; index + 28 <= data.Length; index += 28)
        {
            int dataBlockOffset = Bytes.U16(data, index + 4)!.Value;
            var typeValue = Bytes.I32(data, index + 12)!.Value;
            int category = Bytes.U16(data, index + 20)!.Value;

            // solo i campi dell'entità di questa mappa
            if ((typeValue & 0x7FFF0000) != (fieldBase & 0x7FFF0000)) continue;
            var fieldIndex = typeValue & 0xFFFF;

            FieldLocation location;
            if (category is 0x0B or 0x64)
            {
                location = new FieldLocation(FieldStore.MetaData);
            }
            else if (dataBlockOffset != 65535)
            {
                if (dataBlockOffset < lastOffset) block++; // l'offset torna indietro → blocco successivo
                lastOffset = dataBlockOffset;
                if (block < 2)
                    map._maxFixedSize[block] = Math.Max(map._maxFixedSize[block], dataBlockOffset + FixedFieldSize(fieldIndex));
                location = new FieldLocation(FieldStore.FixedData, Math.Min(block, 1), dataBlockOffset);
            }
            else if (fieldIndex != 0)
            {
                location = new FieldLocation(FieldStore.VarData, VarKey: fieldIndex);
            }
            else
            {
                location = new FieldLocation(FieldStore.Unknown);
            }

            map._items[fieldIndex] = location;
        }
        return map;
    }

    public FieldLocation Location(int fieldIndex) =>
        _items.TryGetValue(fieldIndex, out var l) ? l : new FieldLocation(FieldStore.Unknown);

    public (int block, int offset)? FixedOffset(int fieldIndex) =>
        Location(fieldIndex) is { Store: FieldStore.FixedData } l ? (l.Block, l.Offset) : null;

    public int? VarKey(int fieldIndex) =>
        Location(fieldIndex) is { Store: FieldStore.VarData } l ? l.VarKey : null;

    /// <summary>
    /// Limite inferiore della dimensione dei blocchi FixedData. Conosciamo solo la dimensione
    /// dei campi portati: serve solo all'euristica del 75% della mappa attività.
    /// </summary>
    public int MaxFixedDataSize(int block) => block is 0 or 1 ? _maxFixedSize[block] : 0;

    private static int FixedFieldSize(int fieldIndex) => fieldIndex switch
    {
        TaskField.ScheduledStart or TaskField.ScheduledFinish or TaskField.Start or TaskField.Finish
            or TaskField.ConstraintDate or TaskField.Deadline or TaskField.ActualStart or TaskField.ActualFinish => 4,
        TaskField.Id or TaskField.UniqueId or TaskField.ParentTaskUniqueId or TaskField.ScheduledDuration => 4,
        TaskField.Work or TaskField.Cost or TaskField.ActualCost or TaskField.FixedCost => 8,
        _ => 2,
    };
}
