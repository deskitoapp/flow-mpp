// SPDX-License-Identifier: LGPL-2.1-or-later
// Port del sottoinsieme necessario di MPPUtility.java (MPXJ) tramite mpxrust (src/dec.rs).
//  - date: giorni dall'epoca 1983-12-31
//  - orari: unità di 6 secondi dalla mezzanotte
//  - durate: decimi di minuto, con unità a parte
//  - lavoro: millesimi di minuto (double / 60000 = ore)
//  - valuta: centesimi

namespace DeskitoFlow.Formats.Mpp.Internal;

internal enum DurationUnit { Minutes, Hours, Days, ElapsedDays, Weeks, Months }

internal static class Decode
{
    public static readonly DateTime Epoch = new(1983, 12, 31, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Timestamp MPP: <c>time:u16</c> (unità di 6 s) + <c>date:u16</c> (giorni dall'epoca),
    /// con le euristiche di MPXJ per i valori "NA".
    /// </summary>
    public static DateTime? Timestamp(ReadOnlySpan<byte> data, int offset)
    {
        if (Bytes.U16(data, offset + 2) is not { } days || days <= 1 || days == 65535) return null;
        int time = Bytes.U16(data, offset) ?? 0;
        if (time == 65535) time = 0;
        var seconds = time * 6;
        // MPXJ: pochi giorni con secondi sparsi == NA in Project
        if (days < 100 && seconds % 60 != 0) return null;
        return Epoch.AddDays(days).AddSeconds(seconds);
    }

    /// <summary>Data MPP a 2 byte: giorni dall'epoca (65535 = assente).</summary>
    public static DateOnly? Date(ReadOnlySpan<byte> data, int offset)
    {
        if (Bytes.U16(data, offset) is not { } days || days == 65535) return null;
        return DateOnly.FromDateTime(Epoch.AddDays(days));
    }

    /// <summary>Unità di durata MPP (maschera 0x1F); quelle sconosciute valgono giorni, come in MPXJ.</summary>
    public static DurationUnit Units(int raw) => (raw & 0x1F) switch
    {
        3 or 4 => DurationUnit.Minutes,
        5 or 6 => DurationUnit.Hours,
        8 => DurationUnit.ElapsedDays,
        9 or 10 => DurationUnit.Weeks,
        11 or 12 => DurationUnit.Months,
        _ => DurationUnit.Days,
    };

    /// <summary>
    /// Durata in decimi di minuto → giorni lavorativi del progetto. Le unità lavorative sono
    /// tutte salvate in decimi di minuto: si distingue solo lavorativo (giorni da
    /// <paramref name="minutesPerDay"/>) da trascorso (giorni da 24 h).
    /// </summary>
    public static double? DurationToDays(int tenthsOfMinute, DurationUnit units, double minutesPerDay)
    {
        if (tenthsOfMinute == -1 || minutesPerDay == 0) return null;
        var minutes = tenthsOfMinute / 10.0;
        return units == DurationUnit.ElapsedDays ? minutes / (24.0 * 60.0) : minutes / minutesPerDay;
    }

    /// <summary>Lavoro: double in millesimi di minuto → ore. MPXJ ignora meno di 1 minuto.</summary>
    public static double? WorkHours(ReadOnlySpan<byte> data, int offset) =>
        Bytes.F64(data, offset) is { } raw ? (Math.Abs(raw) < 1000.0 ? 0.0 : raw / 60000.0) : null;

    /// <summary>Valuta: double in centesimi. MPXJ ignora meno di 0,1 centesimi.</summary>
    public static decimal? Currency(ReadOnlySpan<byte> data, int offset)
    {
        if (Bytes.F64(data, offset) is not { } raw || double.IsNaN(raw) || double.IsInfinity(raw)) return null;
        if (Math.Abs(raw) < 0.1) return 0m;
        var value = raw / 100.0;
        return Math.Abs(value) > (double)decimal.MaxValue / 2 ? null : Math.Round((decimal)value, 2);
    }

    /// <summary>Percentuale: short 0..100; fuori intervallo = null.</summary>
    public static int? Percentage(ReadOnlySpan<byte> data, int offset) =>
        Bytes.U16(data, offset) is { } v && v <= 100 ? v : null;
}
