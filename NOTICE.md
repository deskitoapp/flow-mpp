# DeskitoFlow.Formats.Mpp — NOTICE

Lettore in C# puro dei file `.mpp` (formato MPP14, salvati dal 2010 in poi), in sola lettura.

Licenza: **GNU Lesser General Public License v2.1 o successiva** (testo in [`LICENSE`](./LICENSE)).
Questa libreria è distribuita come assembly separato e sostituibile; il resto di Deskito Flow non è
soggetto alla LGPL.

## Opera derivata

Il formato `.mpp` non ha una specifica pubblica. Tutto ciò che questa libreria sa sulla struttura
binaria del file deriva dal lavoro di reverse engineering di **MPXJ**:

- **MPXJ** — https://github.com/joniles/mpxj — Copyright (c) Packwood Software — LGPL-2.1-or-later

La traduzione in C# è stata fatta usando come riferimento questi porting di MPXJ:

| Progetto | Licenza | Cosa è stato tradotto |
| :--- | :--- | :--- |
| [mpxrust](https://github.com/jj-p-p/mpxrust) | LGPL-2.1-or-later | Struttura generale: contenitore, blocchi (Props, VarMeta, Var2Data, FixedMeta, FixedData), FieldMap, attività, collegamenti, risorse, assegnazioni |
| [zaf-mpp](https://github.com/zenith-consulting-services/zaf-mpp) | LGPL-2.1-or-later | Conversione delle note RTF in testo, campi baseline, valori attesi dei test |
| [mppgo](https://github.com/TinToSer/mppgo) | MIT (deriva da MPXJ) | Calendari, eccezioni e ricorrenze, flag "attività attiva" |

Ogni file sorgente indica in testa il file originale da cui è tradotto.

## Dipendenze

- [OpenMcdf](https://github.com/ironfede/openmcdf) — MPL-2.0 — lettura del contenitore (Compound File Binary).

## Test

I test usano i file di prova di MPXJ (`junit/data`, LGPL), scaricati da `tools/fetch-mpp-corpus.sh`
in `.mpp-corpus/` (non inclusi nel repository).
