# DWMP Steam Mod

Форк **DWMP — DummyWar Multiplayer** для **DummyWar Alpha 0.0.5 Hotfix1**:
4–6 игроков, лобби с чатом и опциональный **Steam P2P** для теста
(Spacewar appid 480).

> **Статус: приватный репозиторий / нужно разрешение автора.**
> У upstream DWMP нет файла лицензии, поэтому его код — «все права reserved».
> Не делай репозиторий публичным и не распространяй общую сборку, пока
> iwannabeaskel не даст разрешение. См. `NOTICE.md`,
> `PERMISSION_REQUEST.md` и `LICENSE_README_RU.md`.

## Что умеет

- один хост + до **пяти клиентов** (до шести игроков);
- лобби: список игроков, стороны, готовность, кик, чат;
- каждый клиент управляет своим солдатом;
- несколько клиентов могут строить и играть на одной стороне;
- слияние сценариев: новый клиент не затирает юнитов, которых уже поставил
  другой клиент;
- LAN (TCP, порт 47821);
- опциональный **Steam P2P** через `steam_api64.dll` и Spacewar appid 480 —
  только для приватного теста, не официальная интеграция Steamworks.

## Сборка

```powershell
scripts/build.ps1 -GameDir "C:\Games\DummyWar Alpha 0.0.5 Hotfix1"
```

Результат:

```
mod/DummyWar.Multiplayer/bin/Release/net472/DummyWar.Multiplayer.dll
```

Нужен .NET SDK 8 и установленная 0.0.5. NuGet-пакеты не используются.
Подробнее — `BUILD.md`.

## Установка (0.0.5)

1. Скопируй `DummyWar.Multiplayer.dll` в папку с `DummyWar.exe`.
2. Добавь Doorstop (`winhttp.dll`, `doorstop_config.ini`) из
   [UnityDoorstop](https://github.com/NeighTools/UnityDoorstop) (LGPL-2.1).
3. Запусти `DummyWar.exe --doorstop-enabled true` или
   `packaging/DummyWar_MP.bat`.
4. В игре нажми `F7`.

Для Steam-режима положи рядом `steam_api64.dll` и `steam_appid.txt` (480).
`steam_api64.dll` в репозиторий не входит — возьми из Steamworks SDK или
локальной Steam-игры. См. `docs/STEAM.md`.

## Steam P2P

1. Запусти Steam и войди. Добавь второго игрока в друзья.
2. В панели F7 переключи **Connection** на `STEAM P2P (SPACEWAR 480)`.
3. Хост: `CREATE STEAM ROOM`, в панели появится **SteamID64**.
4. Клиент: вводит SteamID64 хоста и жмёт `JOIN ROOM`.
5. Хост: `LOAD BATTLE FOR BOTH`; все строят свою сторону и жмут `READY`.
6. Чат: `PLAYERS & CHAT`, сообщение, Enter.

Нужны **два разных Steam-аккаунта**. Самотест на одном аккаунте соединяет два
процесса, но Steam неоднозначно маршрутизирует крупные пакеты от хоста к
клиенту — это не полноценная проверка.

> Spacewar appid 480 — тестовое приложение Valve. Только приватный тест с
> бесплатной демо 0.0.5. Не для пиратки, публичного релиза или коммерции.
> См. `docs/STEAM.md` и `THIRD_PARTY_NOTICES.md`.

## Лицензия

**Оригинальные правки** — MIT (`LICENSE`). Базовый код DWMP **не** покрыт
этой лицензией: права остаются у iwannabeaskel до отдельного разрешения.
Распространение общей работы требует разрешения автора базы. Сторонние
компоненты — в `THIRD_PARTY_NOTICES.md`.

## Кредиты

- **DWMP** — iwannabeaskel, upstream-база, без лицензии;
- **UnityDoorstop** — NeighTools, LGPL-2.1;
- **Steamworks SDK / steam_api64.dll** — Valve;
- **DummyWar** — Smiling Snail Studios / GuFugu; файлов игры здесь нет.

Неофициальный мод. Не связан со Smiling Snail Studios.
