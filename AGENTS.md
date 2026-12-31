---
description: Pravidlo pro automatické verzování práce v Gitu a odesílání commitů na GitHub po dokončených blocích.
---

# Verzování a Git workflow

Tento projekt je napojen na GitHub repozitář `https://github.com/FilipSimon/War-of-Economics` (`origin`, větev `main`).

## Pravidla pro commity a push

1. **Commituj po dokončených blocích práce:** Jakmile je hotová a zkontrolovaná logická část úkolu (nová funkce, oprava chyby, refaktor, úprava scény/assetů/nastavení), ulož změny do Gitu a odešli je na GitHub (`git push origin main`).
2. **Necommituj rozdělanou práci:** Necommituj soubory s nedokončenou logikou nebo známými kompilačními chybami.
3. **Respektuj Unity konvence a `.gitignore`:**
   - Před commitováním vždy zkontroluj `git status`.
   - Pokud jsi přidal, přesunul nebo smazal soubor v `Assets/`, nezapomeň zahrnout i odpovídající `.meta` soubor.
   - Nikdy nepřidávej generované složky (`Library/`, `Temp/`, `Logs/`, `UserSettings/`, `.vscode/`, `.csproj`, `.slnx`).
4. **Srozumitelné commit zprávy:** Používej krátké, výstižné zprávy ve formátu `<typ>: <stručný popis>` (např. `feat: přidán pohyb kamery`, `fix: oprava kolize silnic`, `refactor: úklid EconomySystem`, `chore: aktualizace .gitignore`).
5. **Bezpečný push:** Pro HTTPS push do tohoto repozitáře je lokálně nastaveno `http.postBuffer = 524288000`. Po každém pushi stručně uveď commit hash a co bylo odesláno.
