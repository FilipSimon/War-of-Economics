# Katalog budov a AI integrační příručka (`The War of Logistic`)

Tento dokument slouží jako kompletní, strojově i lidsky čitelná specifikace všech budov, výrobních řetězců a 2.5D izometrických spritů ve hře **The War of Logistic** (inspirováno *The Settlers II*). Je navržen tak, aby s vygenerovanými podklady mohla okamžitě a bez dohadování pracovat **jakákoliv další AI** (Claude Code, Codex, Cursor, Antigravity i herní bot AI).

---

## 1. Kde najít data a assety (Single Source of Truth)

| Soubor / Složka | Účel pro AI a engine |
| --- | --- |
| `Game/public/sprites/buildings/*.png` | **21 hotových průhledných RGBA PNG spritů** (`640 px` pro `2×2`, `768 px` pro `3×3`, jednotný malířský 2.5D izometrický styl, čisté alfa oříznutí). |
| `Assets/_Project/Resources/Sprites/Buildings/*.png` | Stejných **21 RGBA PNG spritů + `.png.meta`** synchronizovaných pro Unity URP (`Resources.Load<Texture2D>("Sprites/Buildings/<id>")`). |
| `Game/public/sprites/buildings/manifest.json` | **Strojově čitelný JSON manifest všech 31 budov a 20 surovin** (přesné rozměry v pixelech, poměry stran, izometrické kotvy, pozice komínů, vstupy/výstupy, terénní pravidla a AI heuristiky). |
| `Game/src/sim/buildingCatalog.ts` | **Typovaný TypeScript katalog** všech 31 budov (`BUILDING_CATALOG`, `READY_BUILDING_SPRITE_IDS`, `PENDING_SPRITE_FALLBACKS`, `getBuildingScaleBoost`). |
| `Game/src/render/spriteAtlas.ts` | Automaticky načítá všech **21 hotových PNG spritů** do `atlas.buildings[id]` a pro 10 zbývajících ID nastavuje bezpečný vizuální fallback (žádné `404` chyby při vývoji). |
| `Tools/process_building_sprites.py` | **CLI nástroj pro alfa ořez a zápis do manifestu** — z libovolného nového renderu na bílém pozadí (`#FFFFFF`) jedním příkazem vytvoří oříznutý RGBA PNG pro Web i Unity a aktualizuje `manifest.json`. |

---

## 2. Přehled všech 31 budov

### Stav spritů
- **`existing` (7 budov)** — původní sprity ponechány **beze změny** (`headquarters`, `woodcutter`, `forester`, `sawmill`, `stonecutter`, `fisherman`, `guardhouse`) a chybějící 3 dosynchronizovány i do Unity.
- **`generated` (14 budov)** — nově vygenerované a čistě oříznuté 2.5D izometrické RGBA PNG sprity (`well`, `farm`, `hunter`, `pig_farm`, `slaughterhouse`, `coal_mine`, `iron_mine`, `gold_mine`, `iron_smelter`, `storehouse`, `donkey_farm`, `watchtower`, `barracks`, `fortress`).
- **`pending_sprite_quota` (10 budov)** — kompletně připravená datová specifikace + přednastavený fallback sprite v `spriteAtlas.ts` + připravené prompty níže v sekci 6 (při generování narazil model Nano Banana na 5h limit kvóty účtu).

| ID (`snake_case`) | Název (CZ / EN) | Stav spritu | Půdorys | Cena stavby | Vstupy → Výstupy | Role / Poznámka pro AI |
| --- | --- | --- | --- | --- | --- | --- |
| `headquarters` | Hrad / Headquarters | `existing` ✅ | `3×3` | — | Centrální sklad + nosiči | Startovní základna (`radius: 18`) |
| `woodcutter` | Dřevorubec / Woodcutter | `existing` ✅ | `2×2` | `2 planks` | Les → `1 timber` | Kácí stromy v okolí (`radius: 10`) |
| `forester` | Lesník / Forester | `existing` ✅ | `2×2` | `2 planks` | Vysazuje stromky | Obnovuje les (`radius: 7`) |
| `sawmill` | Pila / Sawmill | `existing` ✅ | `2×2` | `3 planks, 2 stone` | `1 timber` → `2 planks` | Základní stavební materiál |
| `stonecutter` | Kameník / Stonecutter | `existing` ✅ | `2×2` | `2 planks` | Skály → `1 stone` | Těží povrchový kámen (`radius: 11`) |
| `fisherman` | Rybář / Fisherman | `existing` ✅ | `2×2` | `2 planks` | Voda → `1 fish` | Rychlé jídlo pro doly u břehu (`radius: 14`) |
| `guardhouse` | Strážnice / Guardhouse | `existing` ✅ | `2×2` | `2 planks, 3 stone` | Posádka `3`, `radius: 13` | Vojenská budova Tier 1 |
| `well` | Studna / Water Well | `generated` ✅ | `2×2` | `2 planks, 2 stone` | Podzemní voda → `1 water` | Zásobuje pekárnu, pivovar, vepřín a chov oslů |
| `farm` | Farma / Grain Farm | `generated` ✅ | `3×3` | `4 planks, 3 stone` | Pole → `1 grain` | Pěstuje obilí na loukách (`radius: 7`) |
| `windmill` | Větrný mlýn / Windmill | `pending_quota` ⏳ | `2×2` | `3 planks, 3 stone` | `1 grain` → `1 flour` | Fallback sprite: `sawmill.png` |
| `bakery` | Pekárna / Bakery | `pending_quota` ⏳ | `2×2` | `2 planks, 3 stone` | `1 flour + 1 water` → `2 bread` | Fallback sprite: `slaughterhouse.png` |
| `hunter` | Lovecká chata / Hunter | `generated` ✅ | `2×2` | `2 planks` | Zvěř → `1 meat` | Raný zdroj masa u lesa (`radius: 13`) |
| `pig_farm` | Vepřín / Pig Farm | `generated` ✅ | `3×3` | `3 planks, 3 stone` | `1 grain + 1 water` → `1 pigs` | Chov vepřů pro řeznictví |
| `slaughterhouse` | Řeznictví / Butcher | `generated` ✅ | `2×2` | `2 planks, 3 stone` | `1 pigs` → `2 meat` | Vydatné maso pro železné a zlaté doly |
| `brewery` | Pivovar / Brewery | `pending_quota` ⏳ | `2×2` | `3 planks, 2 stone` | `1 grain + 1 water` → `1 beer` | Pivo pro rekrutování vojáků (fallback: `storehouse`) |
| `coal_mine` | Uhelný důl / Coal Mine | `generated` ✅ | `2×2` | `4 planks` | `1 jídlo` → `2 coal` | Horský důl (`coal_vein`), vyžaduje `fish`/`bread`/`meat` |
| `iron_mine` | Železný důl / Iron Mine | `generated` ✅ | `2×2` | `4 planks` | `1 jídlo` → `1 iron_ore` | Horský důl (`iron_vein`), vyžaduje jídlo |
| `gold_mine` | Zlatý důl / Gold Mine | `generated` ✅ | `2×2` | `4 planks` | `1 jídlo` → `1 gold_ore` | Horský důl (`gold_vein`), vyžaduje jídlo |
| `charcoal_burner` | Uhlíř (Milíř) / Charcoal | `pending_quota` ⏳ | `2×2` | `2 planks, 1 stone` | `2 timber` → `1 coal` | Obnovitelné uhlí ze dřeva (fallback: `woodcutter`) |
| `iron_smelter` | Slévárna železa / Smelter | `generated` ✅ | `2×2` | `2 planks, 3 stone` | `1 iron_ore + 1 coal` → `1 iron_bars` | Taví železnou rudu na ingoty |
| `toolmaker` | Nástrojář / Toolmaker | `pending_quota` ⏳ | `2×2` | `3 planks, 2 stone` | `1 iron_bars + 1 planks` → `1 tools` | Výroba nástrojů (fallback: `iron_smelter`) |
| `armory` | Zbrojírna / Armory | `pending_quota` ⏳ | `2×2` | `2 planks, 4 stone` | `1 iron_bars + 1 coal` → `1 weapons` | Meče a štíty pro kasárna (fallback: `iron_smelter`) |
| `mint` | Mincovna / Royal Mint | `pending_quota` ⏳ | `2×2` | `2 planks, 4 stone` | `1 gold_ore + 1 coal` → `1 gold_coins` | Zlaté mince pro povyšování vojáků (fallback: `stonecutter`) |
| `storehouse` | Skladiště / Storehouse | `generated` ✅ | `3×3` | `4 planks, 4 stone` | Regionální sklad a nosiči | Odlehčuje dopravní špičky u Hradu |
| `donkey_farm` | Chov oslů / Donkey Farm | `generated` ✅ | `3×3` | `4 planks, 3 stone` | `1 grain + 1 water` → `1 donkeys` | Soumaři zdvojnásobující kapacitu dlážděných cest |
| `market` | Tržiště / Marketplace | `pending_quota` ⏳ | `3×3` | `4 planks, 4 stone` | Směna surovin / karavany | Fallback sprite: `storehouse.png` |
| `harbor` | Přístav / Harbor | `pending_quota` ⏳ | `3×3` | `5 planks, 5 stone` | Námořní logistika u pobřeží | Vyžaduje pobřeží (fallback: `storehouse`) |
| `watchtower` | Strážní věž / Watchtower | `generated` ✅ | `2×2` | `3 planks, 5 stone` | Posádka `6`, `radius: 16` | Vojenská budova Tier 2 |
| `barracks` | Kasárna / Barracks | `generated` ✅ | `3×3` | `4 planks, 5 stone` | `1 weapons + 1 beer` → `1 soldier` | Výcvik vojáků do hraničních pevností |
| `fortress` | Pevnost / Fortress | `generated` ✅ | `3×3` | `5 planks, 9 stone` | Posádka `10`, `radius: 22` | Vojenská citadela Tier 3 |
| `catapult` | Katapult / Catapult | `pending_quota` ⏳ | `2×2` | `4 planks, 5 stone` | `1 stone` → střelba (`radius: 20`) | Obléhací zbraň (fallback: `watchtower`) |

---

## 3. Graf výrobních řetězců (Settlers-II Economy Flow)

```mermaid
flowchart LR
  Forester["Lesník (forester)"] -.->|sází stromy| Woodcutter["Dřevorubec (woodcutter)"]
  Woodcutter -->|timber| Sawmill["Pila (sawmill)"]
  Woodcutter -->|timber| Charcoal["Uhlíř (charcoal_burner)"]
  Sawmill -->|planks| Construction["Stavba budov"]
  Stonecutter["Kameník (stonecutter)"] -->|stone| Construction
  Stonecutter -->|stone| Catapult["Katapult (catapult)"]

  Farm["Farma (farm)"] -->|grain| Windmill["Větrný mlýn (windmill)"]
  Farm -->|grain| PigFarm["Vepřín (pig_farm)"]
  Farm -->|grain| Brewery["Pivovar (brewery)"]
  Farm -->|grain| DonkeyFarm["Chov oslů (donkey_farm)"]

  Well["Studna (well)"] -->|water| Bakery["Pekárna (bakery)"]
  Well -->|water| PigFarm
  Well -->|water| Brewery
  Well -->|water| DonkeyFarm

  Windmill -->|flour| Bakery
  PigFarm -->|pigs| Slaughter["Řeznictví (slaughterhouse)"]
  Fisherman["Rybář (fisherman)"] -->|fish| Food["Jídlo pro doly"]
  Hunter["Lovec (hunter)"] -->|meat| Food
  Bakery -->|bread| Food
  Slaughter -->|meat| Food

  Food --> CoalMine["Uhelný důl (coal_mine)"]
  Food --> IronMine["Železný důl (iron_mine)"]
  Food --> GoldMine["Zlatý důl (gold_mine)"]

  CoalMine -->|coal| Smelter["Slévárna (iron_smelter)"]
  Charcoal -->|coal| Smelter
  IronMine -->|iron_ore| Smelter
  Smelter -->|iron_bars| Toolmaker["Nástrojář (toolmaker)"]
  Sawmill -->|planks| Toolmaker

  Smelter -->|iron_bars| Armory["Zbrojírna (armory)"]
  CoalMine -->|coal| Armory
  Armory -->|weapons| Barracks["Kasárna (barracks)"]
  Brewery -->|beer| Barracks
  Barracks -->|soldier| Garrisons["Strážnice / Věž / Pevnost"]

  GoldMine -->|gold_ore| Mint["Mincovna (mint)"]
  CoalMine -->|coal| Mint
  Mint -->|gold_coins| Garrisons
```

---

## 4. Přesná matematika vykreslování a umístění (pro jinou AI)

### A. Web / TypeScript Canvas Engine (`Game/`)
- **Izometrická projekce** (`Game/src/render/isoProjection.ts`):
  - `TILE_W = 58`, `TILE_H = 29`, `ELEV_PX = 16`
  - `isoX = (gx - gy) * 29`
  - `isoY = (gx + gy) * 14.5 - elevation * 16`
- **Vstupní vlajka budovy** (`getEntranceFlagCoord`):
  - Každá budova s levým horním rohem `origin = (x, y)` a půdorysem `(footprintW, footprintH)` automaticky vytváří vlajku na buňce:
    `flagX = origin.x + Math.floor(footprintW / 2)`, `flagY = origin.y + footprintH`.
- **Kotvení a měřítko spritu** (`Game/src/render/worldRenderer.ts`):
  - Střed půdorysu: `cx = origin.x + footprintW * 0.5`, `cy = origin.y + footprintH * 0.5`
  - Šířka vykreslení: `drawW = (footprintW + footprintH) * (TILE_W * getBuildingScaleBoost(id))`
  - Výška vykreslení: `drawH = drawW * (img.height / img.width)`
  - Spodní kotva spritu: `anchorX = centerIso.x`, `anchorY = centerIso.y + (footprintW + footprintH) * (TILE_H * 0.18)`
  - Y-sort hloubka: `depth = cx + cy + 0.35`
- **Jak v `Game/` aktivovat novou budovu z katalogu**:
  1. Sprite je **už automaticky načten** v `atlas.buildings[id]` díky `Game/src/render/spriteAtlas.ts`!
  2. Přidej nové suroviny z `CatalogResourceId` do `ResourceId` v `Game/src/sim/types.ts` (a inicializuj jejich počty ve `stockpile` / bufferech v `economy.ts`).
  3. Pokud budova vyžaduje 2 vstupy (např. `iron_smelter`: `iron_ore + coal`), rozšiř `inputResourceId` v `BuildingBlueprint` na pole `inputs: ResourceAmount[]` podle `BUILDING_CATALOG[id].inputs` v `Game/src/sim/buildingCatalog.ts`.
  4. Přidej tlačítko budovy do spodní lišty v `Game/index.html` a `ActiveTool` unie v `worldRenderer.ts` / `hud.ts`.

### B. Unity URP Engine (`Assets/_Project/`)
- Všech 21 PNG spritů je uloženo v `Assets/_Project/Resources/Sprites/Buildings/<id>.png` včetně platných `.png.meta` souborů.
- `BuildingViewManager.GetBuildingSpritePath(buildingId)` nyní **automaticky** načítá `"Sprites/Buildings/" + buildingId` přes `Resources.Load<Texture2D>` (bez nutnosti ručně dopisovat `switch`).

---

## 5. Jak dogenerovat zbývajících 10 spritů po obnovení kvóty

Při hromadném generování narazil obrázkový model po 14 nových budovách na 5hodinový limit kvóty (`HTTP 429 RESOURCE_EXHAUSTED`). Jakmile se kvóta obnoví, stačí požádat AI agenta s obrázkovým generátorem:

> *„Dogeneruj zbývajících 10 budov s `spriteAvailable: false` podle `BUILDINGS_CATALOG.md` a prožeň je přes `Tools/process_building_sprites.py`."*

Pro každý vygenerovaný surový obrázek na čistě bílém pozadí (`#FFFFFF`) stačí spustit:

```bash
uv run --with pillow --with numpy --with scipy python3 Tools/process_building_sprites.py \
  --src /cesta/k/renderu.jpg --id <id_budovy> --size <640_pro_2x2_nebo_768_pro_3x3>
```

Skript automaticky odstraní bílé pozadí i vnitřní bílé průhledy mezi trámy, odstraní bílý lem na poloprůhledných hranách, uloží PNG do `Game/public/sprites/buildings/<id>.png` i `Assets/_Project/Resources/Sprites/Buildings/<id>.png` (+ `.meta`) a přepne `spriteAvailable: true` v `Game/public/sprites/buildings/manifest.json`.

### Připravená zadání pro zbylých 10 budov (stejný styl jako `forester.png` / `headquarters.png`, čisté `#FFFFFF` pozadí, bez postav a bez kouře):
1. **`windmill` (`640 px`, `2×2`)**: Octagonal stone-base and half-timbered medieval European windmill with conical terracotta-shingle cap, four wooden-lattice canvas sails completely inside frame, leaning millstone, and white flour sacks on organic dirt-cobble-grass island.
2. **`bakery` (`640 px`, `2×2`)**: Cozy half-timbered medieval bakery with brick oven chimney, glowing brick bread oven under front timber awning, wooden baker's peel, white flour sacks, and wicker baskets of golden crusty bread loaves on organic cobbled dirt-grass base.
3. **`brewery` (`640 px`, `2×2`)**: Half-timbered medieval brewhouse with steep terracotta roof, open-sided timber shed revealing a polished copper brewing kettle over brickwork, stacked oak beer casks, grain sacks, and green hops vines on organic cobbled dirt-grass base.
4. **`charcoal_burner` (`640 px`, `2×2`)**: Rustic wood-shingled charcoal burner's hut beside a domed earth-and-turf medieval charcoal kiln mound (`milíř`) braced with timber stakes, stacked cordwood logs, shovel, and baskets of black charcoal lumps on earthy base.
5. **`toolmaker` (`640 px`, `2×2`)**: Artisan half-timbered workshop with open timber porch forge, iron anvil on oak stump, sandstone grindstone wheel, wooden workbench, and rack displaying finished axes, pickaxes, saws, and scythes on cobbled dirt-grass base.
6. **`armory` (`640 px`, `2×2`)**: Fortified stone-and-timber medieval weaponsmith armory with crenellated stone accent, glowing forge canopy, water barrel, heavy anvil, and racks of steel broadswords, halberds, and crimson-gold heraldic shields on cobbled dirt-grass base.
7. **`mint` (`640 px`, `2×2`)**: Ornate dressed-stone medieval royal mint guildhouse with steep blue-slate roof, arched leaded windows, ironbound vault door, crimson-gold royal crest, covered side portico with screw coining press, scales, and chest of gleaming gold coins.
8. **`market` (`768 px`, `3×3`)**: Vibrant 3x3 cobbled medieval market square on isometric diamond island with central octagonal timber-and-stone guild weigh-house bell pavilion surrounded by three crimson-gold and cream canvas merchant stalls laden with crates, barrels, baskets, cloth bolts, and brass scales.
9. **`harbor` (`768 px`, `3×3`)**: Sturdy 3x3 medieval coastal stone-and-half-timbered harbor customs warehouse on a dressed-stone isometric quay with oak pier pilings along lower-right edge, rotating wooden cargo crane, iron bollards with coiled ropes, anchor, crates, and barrels on pure `#FFFFFF` background.
10. **`catapult` (`640 px`, `2×2`)**: Fortified medieval stone-and-timber siege bastion platform with heavy oak-and-iron torsion catapult (mangonel) on a timber swivel ring, low stone-and-gabion parapet, neat pyramid of round stone boulders, and small shingled winch shelter on rocky earth-grass base.
