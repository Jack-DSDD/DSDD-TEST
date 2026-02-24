## Parser TXT -> SQLite (VB.NET)

Programma console che:

1. legge tutti i file `.txt` in una cartella (ogni file = un lotto);
2. individua i campi materiale presenti (`DISCO`, `FONDELLO`, `SUPPORTO`, `MEMBRANA`, ecc.);
3. crea un database SQLite;
4. inserisce una riga in `Lotti` per ogni file e una o più righe in `Materiali` per i campi materiale trovati.

### Requisiti

- .NET 8 SDK

### Esecuzione

```bash
dotnet run -- <cartella_txt> <database.sqlite>
```

Esempio:

```bash
dotnet run -- ./dati ./lotti.sqlite
```

### Tabelle create

- `Lotti(Id, NomeFile, TestoOriginale)`
- `Materiali(Id, LottoId, Posizione, CampoMateriale, Codice, Materiale, Spessore, Identificativo, Certificato)`
- `CampiMateriale(Nome)`

`CampiMateriale` contiene tutti i tipi di campo materiale distinti trovati nell'insieme dei TXT.
