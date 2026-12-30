// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di AbstractCalendarFactory / AbstractCalendarAndExceptionFactory (MPXJ)
// tramite mppgo (mpp/calendar.go). Per Flow servono solo: giorni lavorativi della
// settimana ed eccezioni (festività), con le ricorrenze espanse in date.

namespace DeskitoFlow.Formats.Mpp.Internal;

internal static class CalendarReader
{
    private const int NameVarType = 1;
    private const int DataVarType = 8;

    // Props di progetto (PropsKey.java)
    public const int PropsDefaultCalendarHours = 37753736;
    public const int PropsDefaultCalendarName = 37748750;

    // I dati di un calendario iniziano con 7 record giornalieri da 60 byte (domenica per prima).
    private const int DayRecordSize = 60;
    private const int DayCount = 7;
    private const int HoursSize = DayRecordSize * DayCount; // 420
    // Ogni eccezione: record fisso da 92 byte + nome a lunghezza variabile.
    private const int ExceptionSize = 92;
    // Ogni record ha spazio per 5 periodi lavorativi.
    private const int MaxWorkingPeriods = 5;
    // Tetto alle date generate dalle ricorrenze (difesa contro file corrotti).
    private const int ExpansionBudget = 20000;

    private static readonly bool[] DefaultWeek = [false, true, true, true, true, true, false];

    public static List<MppCalendar> Read(MppContainer c, Props projectProps)
    {
        const string dir = "TBkndCal";
        if (!c.HasStream($"{dir}/VarMeta") || !c.HasStream($"{dir}/FixedMeta") || !c.HasStream($"{dir}/FixedData"))
            return [];

        var varMeta = VarMeta.Parse(c.Stream($"{dir}/VarMeta"), dir);
        var varData = Var2Data.Parse(varMeta, c.Stream($"{dir}/Var2Data"));
        var fixedMeta = FixedMeta.Parse(c.Stream($"{dir}/FixedMeta"), 10, dir);
        var fixedData = FixedData.Parse(fixedMeta, c.StreamDecrypted($"{dir}/FixedData"), 12);

        // Dalla versione 2013 i campi del record da 12 byte sono riordinati.
        var (calOff, baseOff) = c.ApplicationVersion > 14 ? (8, 0) : (0, 4);

        var defaultData = projectProps.ByteArray(PropsDefaultCalendarHours);
        var defaultWeek = DefaultWeek.Select(x => (bool?)x).ToArray();
        if (defaultData is not null) ApplyHours(defaultData, defaultWeek, defaultWeek, isBase: true);

        var calendars = new List<MppCalendar>();
        var seen = new HashSet<int>();
        var budget = ExpansionBudget;

        for (var i = 0; i < fixedData.ItemCount; i++)
        {
            if (fixedData.Item(i) is not { Length: >= 12 } rec) continue;
            for (var offset = 0; offset + 12 <= rec.Length; offset += 12)
            {
                var calendarId = Bytes.I32(rec, offset + calOff) ?? 0;
                var baseId = Bytes.I32(rec, offset + baseOff) ?? 0;
                if (calendarId <= 0 || !seen.Add(calendarId)) continue;

                var isBase = baseId <= 0 || baseId == calendarId;
                var cal = new MppCalendar
                {
                    UniqueId = calendarId,
                    Name = varData.UnicodeString(calendarId, NameVarType),
                    BaseCalendarUniqueId = isBase ? null : baseId,
                };

                var data = varData.ByteArray(calendarId, DataVarType);
                if (isBase)
                {
                    // calendario base senza dati propri: settimana predefinita del progetto
                    data ??= defaultData;
                    if (data is null)
                        for (var d = 0; d < DayCount; d++) cal.WorkingDays[d] = DefaultWeek[d];
                    else
                    {
                        ApplyHours(data, cal.WorkingDays, defaultWeek, isBase: true);
                        ApplyExceptions(data, cal, ref budget);
                    }
                }
                else if (data is not null)
                {
                    // calendario derivato: i giorni non ridefiniti restano null (ereditati)
                    ApplyHours(data, cal.WorkingDays, defaultWeek, isBase: false);
                    ApplyExceptions(data, cal, ref budget);
                }
                calendars.Add(cal);
            }
        }
        return calendars;
    }

    /// <summary>
    /// Sceglie il calendario di progetto: quello nominato nelle proprietà, altrimenti il primo
    /// calendario base. Per i calendari derivati risolve i giorni ereditati dal base.
    /// </summary>
    public static MppCalendar? PickProjectCalendar(List<MppCalendar> calendars, Props projectProps)
    {
        var name = projectProps.UnicodeString(PropsDefaultCalendarName);
        var cal = calendars.FirstOrDefault(c => name is not null && string.Equals(c.Name, name, StringComparison.Ordinal))
                  ?? calendars.FirstOrDefault(c => c.BaseCalendarUniqueId is null)
                  ?? calendars.FirstOrDefault();
        return cal;
    }

    /// <summary>Giorni lavorativi effettivi (0 = domenica), risalendo i calendari base; massimo 10 livelli.</summary>
    public static bool[] EffectiveWorkingDays(MppCalendar cal, IReadOnlyList<MppCalendar> all)
    {
        var result = new bool[DayCount];
        for (var d = 0; d < DayCount; d++)
        {
            var current = cal;
            bool? value = null;
            for (var depth = 0; depth < 10 && current is not null && value is null; depth++)
            {
                value = current.WorkingDays[d];
                current = current.BaseCalendarUniqueId is { } b ? all.FirstOrDefault(x => x.UniqueId == b) : null;
            }
            result[d] = value ?? DefaultWeek[d];
        }
        return result;
    }

    /// <summary>
    /// Record giornaliero: short flag (1 = usa il predefinito), short numero di periodi, poi gli
    /// orari di inizio (2 byte, da +8) e le durate (da +20). Lavorativo = almeno un periodo non nullo.
    /// </summary>
    private static void ApplyHours(byte[] data, bool?[] target, bool?[] defaults, bool isBase)
    {
        for (var d = 0; d < DayCount; d++)
        {
            var offset = DayRecordSize * d;
            if (offset + 4 > data.Length) { if (isBase) target[d] = defaults[d]; continue; }
            if (Bytes.U16(data, offset) == 1)
            {
                // derivato: resta null per ereditare dal base
                if (isBase) target[d] = defaults[d];
                continue;
            }
            target[d] = HasWorkingPeriod(data, Bytes.U16(data, offset + 2) ?? 0, offset + 20);
        }
    }

    private static bool HasWorkingPeriod(byte[] data, int count, int durationBase)
    {
        count = Math.Min(count, MaxWorkingPeriods);
        for (var p = 0; p < count; p++)
        {
            var o = durationBase + p * 4;
            if (o + 4 > data.Length) break;
            if ((Bytes.U16(data, o) ?? 0) > 0) return true;
        }
        return false;
    }

    /// <summary>
    /// Eccezioni dopo i 420 byte di orari: short numero eccezioni a 420, record da 92 byte da 424.
    /// Da/a a +0/+2 (date a 2 byte), periodi lavorativi a +14 (numero) e +32 (durate),
    /// lunghezza del nome a +88 (arrotondata a 4), nome subito dopo il record fisso.
    /// </summary>
    private static void ApplyExceptions(byte[] data, MppCalendar cal, ref int budget)
    {
        if (data.Length <= HoursSize) return;
        var count = Bytes.U16(data, HoursSize) ?? 0;
        var offset = HoursSize + 4;

        for (var i = 0; i < count; i++)
        {
            if (offset + ExceptionSize > data.Length) break;
            var from = Decode.Date(data, offset);
            var to = Decode.Date(data, offset + 2);
            var nameLength = Bytes.I32(data, offset + 88) ?? -1;
            if (nameLength < 0) break;
            if (nameLength % 4 != 0) nameLength = (nameLength / 4 + 1) * 4;

            if (from is { } f && to is { } t && t >= f)
            {
                var working = HasWorkingPeriod(data, Bytes.U16(data, offset + 14) ?? 0, offset + 32);
                var name = nameLength != 0 ? Bytes.UnicodeString(data.AsSpan(0, Math.Min(data.Length, offset + ExceptionSize + nameLength)), offset + ExceptionSize) : null;
                foreach (var (sf, st) in Expand(data.AsSpan(offset, ExceptionSize), f, t, ref budget))
                    cal.Exceptions.Add(new MppCalendarException(sf, st, string.IsNullOrWhiteSpace(name) ? null : name, working));
            }
            offset += ExceptionSize + nameLength;
        }
    }

    /// <summary>
    /// Ricorrenza di un'eccezione (layout di AbstractCalendarAndExceptionFactory, documentato da mppgo):
    /// tipo a +72, parametri da +76.
    ///   1 giornaliera (l'intervallo stesso) · 7 ogni N giorni (+76 N)
    ///   6 settimanale (+76 bitmap giorni, bit 0 = domenica; +78 ogni N settimane)
    ///   4 mensile per data (+76 giorno; +78 ogni N mesi) · 5 mensile per posizione (+76 ordinale 0–3/4 = ultimo, +77 giorno sett. 3 = domenica, +78 ogni N mesi)
    ///   2 annuale per data (+76 mese 0–11, +77 giorno) · 3 annuale per posizione (+76 mese, +77 ordinale, +78 giorno sett.)
    /// Le date "da/a" salvate sono la prima e l'ultima occorrenza: per le ricorrenze NON vanno trattate come un
    /// intervallo continuo.
    /// </summary>
    internal static IEnumerable<(DateOnly from, DateOnly to)> Expand(ReadOnlySpan<byte> rec, DateOnly from, DateOnly to, ref int budget)
    {
        var type = Bytes.U16(rec, 72) ?? 1;
        var b76 = Bytes.U8(rec, 76) ?? 0;
        var b77 = Bytes.U8(rec, 77) ?? 0;
        var b78 = Bytes.U8(rec, 78) ?? 0;
        var s76 = Bytes.U16(rec, 76) ?? 0;
        var s78 = Bytes.U16(rec, 78) ?? 0;

        var result = new List<(DateOnly, DateOnly)>();
        void AddDay(DateOnly d, ref int left)
        {
            if (d >= from && d <= to && left > 0) { result.Add((d, d)); left--; }
        }

        switch (type)
        {
            case 7: // ogni N giorni
            {
                var period = Math.Max(1, (int)s76);
                for (var d = from; d <= to && budget > 0; d = d.AddDays(period)) AddDay(d, ref budget);
                break;
            }
            case 6: // settimanale
            {
                var period = Math.Max(1, (int)s78);
                var weekStart = from.AddDays(-(int)from.DayOfWeek);
                for (var d = from; d <= to && budget > 0; d = d.AddDays(1))
                {
                    var week = (d.DayNumber - weekStart.DayNumber) / 7;
                    if (week % period == 0 && (b76 & (1 << (int)d.DayOfWeek)) != 0) AddDay(d, ref budget);
                }
                break;
            }
            case 4: // mensile per data
            {
                var period = Math.Max(1, (int)b78);
                for (var m = new DateOnly(from.Year, from.Month, 1); m <= to && budget > 0; m = m.AddMonths(period))
                    if (b76 >= 1) AddDay(new DateOnly(m.Year, m.Month, Math.Min(b76, DateTime.DaysInMonth(m.Year, m.Month))), ref budget);
                break;
            }
            case 5: // mensile per posizione
            {
                var period = Math.Max(1, (int)s78);
                if (b77 is < 3 or > 9) goto default;
                for (var m = new DateOnly(from.Year, from.Month, 1); m <= to && budget > 0; m = m.AddMonths(period))
                    if (NthWeekday(m.Year, m.Month, b76 + 1, (DayOfWeek)(b77 - 3)) is { } d) AddDay(d, ref budget);
                break;
            }
            case 2: // annuale per data
            {
                if (b76 > 11 || b77 < 1) goto default;
                for (var y = from.Year; y <= to.Year && budget > 0; y++)
                    AddDay(new DateOnly(y, b76 + 1, Math.Min(b77, DateTime.DaysInMonth(y, b76 + 1))), ref budget);
                break;
            }
            case 3: // annuale per posizione
            {
                if (b76 > 11 || b78 is < 3 or > 9) goto default;
                for (var y = from.Year; y <= to.Year && budget > 0; y++)
                    if (NthWeekday(y, b76 + 1, b77 + 1, (DayOfWeek)(b78 - 3)) is { } d) AddDay(d, ref budget);
                break;
            }
            default: // 1 e sconosciuti: l'intervallo salvato così com'è
                if (budget > 0) { result.Add((from, to)); budget--; }
                break;
        }
        return result;
    }

    /// <summary>N-esimo giorno della settimana del mese (ordinale 1–4, 5 = ultimo).</summary>
    private static DateOnly? NthWeekday(int year, int month, int ordinal, DayOfWeek day)
    {
        if (ordinal is < 1 or > 5) return null;
        if (ordinal == 5)
        {
            var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
            return last.AddDays(-(((int)last.DayOfWeek - (int)day + 7) % 7));
        }
        var first = new DateOnly(year, month, 1);
        var d = first.AddDays(((int)day - (int)first.DayOfWeek + 7) % 7 + 7 * (ordinal - 1));
        return d.Month == month ? d : null;
    }
}
