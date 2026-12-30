// SPDX-License-Identifier: LGPL-2.1-or-later
// Modello minimo e proprio (non è il modello di MPXJ), come lo strato L4 di mpxrust (src/model.rs).

namespace DeskitoFlow.Formats.Mpp;

/// <summary>Contenuto di un file .mpp, letto in sola lettura.</summary>
public sealed class MppProject
{
    public string ApplicationName { get; init; } = string.Empty;

    /// <summary>14 = file salvato dalla versione 2010, 15 = 2013, 16 = 2016 e successive.</summary>
    public int ApplicationVersion { get; init; }

    public string? Title { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? FinishDate { get; init; }

    /// <summary>Minuti lavorativi al giorno (480 = 8 ore se il file non lo specifica).</summary>
    public int MinutesPerDay { get; init; } = 480;
    public int? MinutesPerWeek { get; init; }

    public IReadOnlyList<MppTask> Tasks { get; init; } = [];
    public IReadOnlyList<MppResource> Resources { get; init; } = [];
    public IReadOnlyList<MppAssignment> Assignments { get; init; } = [];
    public IReadOnlyList<MppCalendar> Calendars { get; init; } = [];

    /// <summary>Calendario del progetto (quello indicato nelle proprietà, altrimenti il primo calendario base).</summary>
    public MppCalendar? ProjectCalendar { get; init; }
}

public sealed class MppTask
{
    public int UniqueId { get; init; }
    public int? Id { get; init; }
    public string? Name { get; init; }
    public string? Wbs { get; init; }
    public int? OutlineLevel { get; init; }
    public int? ParentUniqueId { get; init; }
    public bool IsSummary { get; internal set; }
    public bool IsMilestone { get; init; }
    public bool IsManuallyScheduled { get; init; }
    public bool IsActive { get; init; } = true;

    public DateTime? Start { get; init; }
    public DateTime? Finish { get; init; }
    public DateTime? ActualStart { get; init; }
    public DateTime? ActualFinish { get; init; }

    /// <summary>Durata in giorni lavorativi del progetto (può avere decimali).</summary>
    public double? DurationDays { get; init; }
    public double? WorkHours { get; init; }
    public int? PercentComplete { get; init; }
    public int? Priority { get; init; }

    public MppConstraintType? ConstraintType { get; init; }
    public DateTime? ConstraintDate { get; init; }
    public DateTime? Deadline { get; init; }

    public decimal? Cost { get; init; }
    public decimal? ActualCost { get; init; }
    public decimal? FixedCost { get; init; }

    /// <summary>Baseline principale (baseline 0).</summary>
    public DateTime? BaselineStart { get; init; }
    public DateTime? BaselineFinish { get; init; }
    public decimal? BaselineCost { get; init; }

    /// <summary>Note in testo semplice (l'RTF originale viene ripulito).</summary>
    public string? Notes { get; init; }

    public List<MppRelation> Predecessors { get; } = [];
}

/// <summary>Tipi di vincolo, nell'ordine del formato.</summary>
public enum MppConstraintType
{
    AsSoonAsPossible = 0,
    AsLateAsPossible = 1,
    MustStartOn = 2,
    MustFinishOn = 3,
    StartNoEarlierThan = 4,
    StartNoLaterThan = 5,
    FinishNoEarlierThan = 6,
    FinishNoLaterThan = 7,
}

/// <summary>Tipo di collegamento, con gli stessi codici del formato XML di progetto.</summary>
public enum MppRelationType
{
    FinishFinish = 0,
    FinishStart = 1,
    StartFinish = 2,
    StartStart = 3,
}

public sealed record MppRelation(int PredecessorUniqueId, MppRelationType Type, double LagDays);

public sealed class MppResource
{
    public int UniqueId { get; init; }
    public string? Name { get; init; }
    public string? Email { get; init; }
}

public sealed record MppAssignment(int TaskUniqueId, int ResourceUniqueId, double? Units, double? WorkHours);

public sealed class MppCalendar
{
    public int UniqueId { get; init; }
    public string? Name { get; init; }

    /// <summary>Calendario base da cui eredita i giorni non definiti (null = è un calendario base).</summary>
    public int? BaseCalendarUniqueId { get; init; }

    /// <summary>Indice 0 = domenica … 6 = sabato. null = eredita dal calendario base.</summary>
    public bool?[] WorkingDays { get; } = new bool?[7];

    /// <summary>Eccezioni, con le ricorrenze già espanse in date singole o intervalli.</summary>
    public List<MppCalendarException> Exceptions { get; } = [];
}

/// <summary>Eccezione al calendario: giorni non lavorativi (festività) o lavorativi extra.</summary>
public sealed record MppCalendarException(DateOnly From, DateOnly To, string? Name, bool IsWorking);
