// SPDX-License-Identifier: LGPL-2.1-or-later
// Port di MPPReader.java + CompObj.java + MPP14Reader.populateMemberData /
// DocumentInputStreamFactory (MPXJ) tramite mpxrust (src/container.rs).

using OpenMcdf;

namespace DeskitoFlow.Formats.Mpp.Internal;

/// <summary>
/// Apertura del file, riconoscimento della versione e gestione della protezione.
/// Supporta solo MPP14 (file salvati dal 2010 in poi).
/// </summary>
internal sealed class MppContainer : IDisposable
{
    /// <summary>Storage radice dei dati di progetto in un MPP14.</summary>
    private const string Mpp14Root = "   114";

    // Chiavi del Props14 radice (PropsKey.java).
    private const int PasswordFlag = 893386752;
    private const int ProtectionPasswordHash = 893386756;
    private const int EncryptionCode = 893386759;

    private readonly RootStorage _root;
    private readonly Storage _project;
    private readonly byte _encryptionMask;

    public string ApplicationName { get; }
    public string FileFormat { get; }

    /// <summary>Versione interna dell'applicazione che ha scritto il file (14 = 2010, 15 = 2013, 16 = 2016+).</summary>
    public int ApplicationVersion { get; }

    private MppContainer(RootStorage root, Storage project, string appName, string format, int version, byte mask)
    {
        _root = root;
        _project = project;
        ApplicationName = appName;
        FileFormat = format;
        ApplicationVersion = version;
        _encryptionMask = mask;
    }

    public static MppContainer Open(Stream stream)
    {
        RootStorage root;
        try
        {
            root = RootStorage.Open(stream, StorageModeFlags.LeaveOpen);
        }
        catch (Exception ex)
        {
            throw new MppReadException(MppErrorKind.NotACompoundFile,
                "Il file non è un .mpp valido (contenitore non riconosciuto).", inner: ex);
        }

        try
        {
            var (appName, format) = ReadCompObj(root);
            if (format != "MSProject.MPP14")
            {
                var found = format switch
                {
                    "MSProject.MPP12" => "MPP12",
                    "MSProject.MPP9" => "MPP9",
                    "MSProject.MPP8" => "MPP8",
                    "MSProject.MPP4" => "MPP4",
                    "" => "sconosciuta",
                    _ => format,
                };
                throw new MppReadException(MppErrorKind.UnsupportedVersion,
                    $"File .mpp in formato {found}: sono supportati solo i file salvati dal 2010 in poi (MPP14).", found);
            }

            if (!root.TryOpenStorage(Mpp14Root, out var project) || project is null)
                throw MppReadException.Corrupt("radice", "il file dichiara MPP14 ma manca lo storage '   114'");

            // "Microsoft Project 14.0" → 14 (CompObj.java estrae il primo intero dal nome)
            var version = 14;
            var digits = new string(appName.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit).ToArray());
            if (int.TryParse(digits, out var parsed)) version = parsed;

            // Protezione: Props14 dello storage RADICE (non "   114/Props").
            byte mask = 0;
            if (root.TryOpenStream("Props14", out var props14Stream) && props14Stream is not null)
            {
                var props = Props.Parse(ReadAll(props14Stream), "Props14");
                var flag = props.ByteArray(PasswordFlag) is { Length: > 0 } f ? f[0] : (byte)0;
                var readPassword = (flag & 0x1) != 0;
                var hasHash = props.ByteArray(ProtectionPasswordHash) is not null;
                // MPXJ: flag di lettura + hash presente = illeggibile (nemmeno MPXJ lo decifra)
                if (readPassword && hasHash)
                    throw new MppReadException(MppErrorKind.PasswordProtected,
                        "Il file .mpp è protetto da password: salvalo senza password e riprova.");
                if (flag != 0)
                {
                    var code = props.ByteArray(EncryptionCode) is { Length: > 0 } c ? c[0] : (byte)0;
                    mask = code == 0 ? (byte)0 : (byte)(0xFF - code);
                }
            }

            return new MppContainer(root, project, appName, format, version, mask);
        }
        catch (MppReadException)
        {
            root.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            root.Dispose();
            throw new MppReadException(MppErrorKind.Corrupt, "Il file .mpp è danneggiato o illeggibile.", inner: ex);
        }
    }

    /// <summary>Legge per intero uno stream relativo allo storage di progetto (es. "TBkndTask/VarMeta").</summary>
    public byte[] Stream(string relative)
    {
        var (storage, name) = Resolve(relative);
        if (storage is null || !storage.TryOpenStream(name, out var s) || s is null)
            throw MppReadException.Corrupt(relative, "stream mancante");
        return ReadAll(s);
    }

    /// <summary>
    /// Come <see cref="Stream"/> ma applica la maschera XOR dei file con password di scrittura.
    /// MPXJ la applica solo a: Props di progetto e FixedData di risorse, assegnazioni,
    /// collegamenti e calendari. MAI agli stream delle attività.
    /// </summary>
    public byte[] StreamDecrypted(string relative)
    {
        var buf = Stream(relative);
        if (_encryptionMask != 0)
            for (var i = 0; i < buf.Length; i++) buf[i] ^= _encryptionMask;
        return buf;
    }

    public bool HasStream(string relative)
    {
        var (storage, name) = Resolve(relative);
        if (storage is null || !storage.TryOpenStream(name, out var s) || s is null) return false;
        s.Dispose();
        return true;
    }

    /// <summary>Props di progetto ("   114/Props", soggetto a offuscamento).</summary>
    public Props ProjectProps() => Props.Parse(StreamDecrypted("Props"), "Props");

    public void Dispose() => _root.Dispose();

    private (Storage? storage, string name) Resolve(string relative)
    {
        var parts = relative.Split('/');
        Storage? current = _project;
        for (var i = 0; i < parts.Length - 1 && current is not null; i++)
            current = current.TryOpenStorage(parts[i], out var next) ? next : null;
        return (current, parts[^1]);
    }

    private static byte[] ReadAll(CfbStream s)
    {
        using (s)
        {
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    /// <summary>
    /// Port di CompObj.java: salta 28 byte, poi tre volte <c>len:i32</c> + stringa ANSI
    /// (la lunghezza include il terminatore). Restituisce (applicationName, fileFormat).
    /// </summary>
    private static (string appName, string format) ReadCompObj(RootStorage root)
    {
        if (!root.TryOpenStream("\u0001CompObj", out var s) || s is null)
            return (string.Empty, string.Empty);
        var buf = ReadAll(s);

        var pos = 28;
        string? Next()
        {
            if (Bytes.I32(buf, pos) is not { } len || len < 1 || pos + 4 + len - 1 > buf.Length) return null;
            var str = new string(buf.AsSpan(pos + 4, len - 1).ToArray().Select(b => (char)b).ToArray());
            pos += 4 + len;
            return str;
        }

        var appName = Next() ?? string.Empty;
        // "Microsoft Project 4.0" non ha fileFormat; tutti gli altri sì
        var format = appName == "Microsoft Project 4.0" ? "MSProject.MPP4" : Next() ?? string.Empty;
        return (appName, format);
    }
}
