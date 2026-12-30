// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di MPP14Reader.process (MPXJ) tramite mpxrust (src/reader/mod.rs,
// src/reader/project_props.rs), con il calendario da mppgo (mpp/reader.go).

using DeskitoFlow.Formats.Mpp.Internal;

namespace DeskitoFlow.Formats.Mpp;

/// <summary>
/// Lettore di file .mpp in formato MPP14 (salvati dal 2010 in poi), in sola lettura.
/// Ogni problema del file diventa una <see cref="MppReadException"/> con un motivo leggibile.
/// </summary>
public static class MppReader
{
    // Chiavi del Props di progetto (PropsKey.java).
    private const int ProjectStartDate = 37748738;
    private const int ProjectFinishDate = 37748739;
    private const int Title = 37748744;
    private const int MinutesPerDay = 37748765;
    private const int MinutesPerWeek = 37748766;

    public static MppProject Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var ms = new MemoryStream(data, writable: false);
        return Read(ms);
    }

    public static MppProject Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var container = MppContainer.Open(stream);
        try
        {
            return ReadProject(container);
        }
        catch (MppReadException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Mai eccezioni grezze verso chi chiama: un file strano è "danneggiato", non un crash.
            throw new MppReadException(MppErrorKind.Corrupt, "Il file .mpp è danneggiato o contiene dati inattesi.", inner: ex);
        }
    }

    /// <summary>True se i primi byte sono quelli di un contenitore .mpp (non garantisce che sia leggibile).</summary>
    public static bool LooksLikeMpp(ReadOnlySpan<byte> header) =>
        header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 });

    private static MppProject ReadProject(MppContainer c)
    {
        var props = c.ProjectProps();
        var minutesPerDay = props.I32(MinutesPerDay) is { } mpd && mpd > 0 ? mpd : 480;

        var taskMap = FieldMap.ForTasks(props);
        var tasks = TaskReader.ReadTasks(taskMap, TaskReader.ReadBlocks(c), c.ApplicationVersion, minutesPerDay);
        RelationReader.Attach(c, tasks, minutesPerDay);

        var resources = ResourceReader.ReadResources(c, FieldMap.ForResources(props));
        var taskUids = tasks.Select(t => t.UniqueId).ToHashSet();
        var assignments = ResourceReader.ReadAssignments(c, FieldMap.ForAssignments(props), taskUids);

        // Il calendario non deve mai impedire l'apertura del piano: in caso di problemi si va avanti senza.
        List<MppCalendar> calendars;
        try { calendars = CalendarReader.Read(c, props); }
        catch (Exception) { calendars = []; }

        return new MppProject
        {
            ApplicationName = c.ApplicationName,
            ApplicationVersion = c.ApplicationVersion,
            Title = props.UnicodeString(Title) is { Length: > 0 } t ? t.Trim() : null,
            StartDate = props.ByteArray(ProjectStartDate) is { } s ? Decode.Timestamp(s, 0) : null,
            FinishDate = props.ByteArray(ProjectFinishDate) is { } f ? Decode.Timestamp(f, 0) : null,
            MinutesPerDay = minutesPerDay,
            MinutesPerWeek = props.I32(MinutesPerWeek) is { } mpw && mpw > 0 ? mpw : null,
            Tasks = tasks,
            Resources = resources,
            Assignments = assignments,
            Calendars = calendars,
            ProjectCalendar = CalendarReader.PickProjectCalendar(calendars, props),
        };
    }

    /// <summary>Giorni lavorativi effettivi del calendario (indice 0 = domenica), ereditando dal calendario base.</summary>
    public static bool[] EffectiveWorkingDays(MppProject project, MppCalendar calendar) =>
        CalendarReader.EffectiveWorkingDays(calendar, project.Calendars);
}
