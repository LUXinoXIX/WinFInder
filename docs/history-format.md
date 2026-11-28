# História otvárania – formát pre iné aplikácie (verzia 1)

Finder pre Windows zapisuje každé otvorenie do dvoch zdrojov:

1. **Nedávne položky Windows** – `SHAddToRecentDocs(SHARD_PATHW)`, teda `.lnk` v `%APPDATA%\Microsoft\Windows\Recent`
   (rovnako ako Prieskumník). Aplikácia, ktorá už číta Recent, nemusí nič meniť.
2. **`%LOCALAPPDATA%\FinderForWindows\history.jsonl`** – presnejší zdroj, len z Findra.

## history.jsonl
- UTF-8 bez BOM, riadky končia `\n`, súbor sa len dopĺňa. Pri 5 MB sa presunie na `history.1.jsonl` (starší sa zmaže).
- Jeden riadok = jeden JSON objekt:

```json
{"time":"2026-11-28T17:05:09.123+01:00","kind":"file","path":"C:\\Users\\Ján\\Dokumenty\\Zmluva.pdf","name":"Zmluva.pdf","app":"FinderForWindows"}
```

| pole | význam |
|---|---|
| `time` | ISO 8601 s posunom časového pásma |
| `kind` | `folder` alebo `file` |
| `path` | plná cesta; pri súbore zo ZIP `archív.zip\vnútorná\cesta` |
| `name` | názov položky |
| `app` | vždy `FinderForWindows` |
| `opened` | voliteľné: čo sa skutočne otvorilo, ak sa líši (dočasná kópia súboru zo ZIP) |

## Kedy sa zapisuje
- Súbor: dvojklik / Enter / Otvoriť, po úspešnom spustení programu.
- Priečinok: keď na ňom výber vydrží 1 s (rýchle preklikávanie stĺpcami sa nezapisuje), ten istý priečinok dvakrát za sebou nie.
  Patrí sem aj priečinok vzniknutý rozbalením ZIP a odkaz `.lnk` na priečinok.
- Nezapisuje sa: Tento počítač, Sieť, Kôš a položky v ňom, Quick Look a náhľad, operácie so súbormi, režim `--screenshot`.
- Do Recent ide pri súbore zo ZIP len samotný archív.
- Vypnutie: `"RecordHistory": false` v `%LOCALAPPDATA%\FinderForWindows\settings.json`.

## Čítanie
Súbor otvárať s `FileShare.ReadWrite | FileShare.Delete`, čítať od zapamätaného offsetu, poškodený (rozpísaný) riadok preskočiť;
ak je súbor menší ako offset, prebehla rotácia. Neznáme polia ignorovať. Referenčná implementácia: `Finder.Core/History/OpenHistory.cs`
(`HistoryEntry.Parse`, `HistoryLog.ReadAll`).
