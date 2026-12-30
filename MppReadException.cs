// SPDX-License-Identifier: LGPL-2.1-or-later
// Derivato da MPXJ (Packwood Software) tramite il porting mpxrust (src/error.rs).

namespace DeskitoFlow.Formats.Mpp;

/// <summary>Motivo, comprensibile all'utente, per cui un file .mpp non si apre.</summary>
public enum MppErrorKind
{
    /// <summary>Il file non è un contenitore .mpp valido (forse non è un .mpp).</summary>
    NotACompoundFile,
    /// <summary>File salvato con una versione troppo vecchia (prima del 2010).</summary>
    UnsupportedVersion,
    /// <summary>File protetto da password in lettura.</summary>
    PasswordProtected,
    /// <summary>Struttura interna danneggiata o inattesa.</summary>
    Corrupt,
}

/// <summary>Errore di lettura di un file .mpp. Non viene mai lanciata altra eccezione dal lettore.</summary>
public sealed class MppReadException : Exception
{
    public MppErrorKind Kind { get; }

    /// <summary>Per <see cref="MppErrorKind.UnsupportedVersion"/>: versione trovata (es. "MPP12").</summary>
    public string? FoundVersion { get; }

    public MppReadException(MppErrorKind kind, string message, string? foundVersion = null, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        FoundVersion = foundVersion;
    }

    internal static MppReadException Corrupt(string context, string detail) =>
        new(MppErrorKind.Corrupt, $"Struttura interna non valida in {context}: {detail}");
}
