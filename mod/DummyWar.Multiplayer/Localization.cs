using System;
using System.Collections.Generic;
using CombatSandbox.Demo;

namespace DummyWar.Multiplayer
{
    internal static class ModText
    {
        private static readonly Dictionary<string, string> Russian = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "DUMMYWAR MULTIPLAYER", "DUMMYWAR — СЕТЕВАЯ ИГРА" },
            { "LAN co-op / PvP · mod ", "LAN кооп / PvP · мод " },
            { "PLAYERS & CHAT", "ИГРОКИ И ЧАТ" },
            { "Connection", "Подключение" },
            { "CREATE STEAM ROOM (HOST)", "СОЗДАТЬ STEAM-КОМНАТУ (ХОСТ)" },
            { "Host SteamID64", "SteamID64 хоста" },
            { "STEAM P2P (SPACEWAR 480)", "STEAM P2P (SPACEWAR 480)" },
            { "LAN (TCP)", "LAN (TCP)" },
            { "SteamID64: ", "SteamID64: " },
            { "COPY ID", "КОПИРОВАТЬ ID" },
            { " (share with your friend)", " (передайте другу)" },
            { "Message...", "Сообщение..." },
            { "SEND", "ОТПРАВИТЬ" },
            { " players", " игроков" },
            { "Waiting for players...", "Ожидание игроков..." },
            { " (you)", " (вы)" },
            { "Waiting for the other players to load the map.", "Ожидание загрузки карты другими игроками." },
            { "Drop drone", "Дрон-бомбардировщик" },
            { "Load", "Заряды" },
            { "Room play", "Режим комнаты" },
            { "VERSUS", "ДРУГ ПРОТИВ ДРУГА" },
            { "CO-OP", "СОВМЕСТНО" },
            { "Your name", "Ваше имя" },
            { "Player name", "Имя игрока" },
            { "CREATE ROOM (HOST)", "СОЗДАТЬ КОМНАТУ (ХОСТ)" },
            { "Host LAN address", "LAN-адрес хоста" },
            { "JOIN ROOM", "ПОДКЛЮЧИТЬСЯ" },
            { "Host: create a room, share the address. Both players choose a map and opposite sides, then the host loads the battle. Each player builds only their own side in the sandbox. Both press READY to start. F7 panel, F5 possess, F6 release.", "Хост: создайте комнату и передайте адрес. Оба игрока выбирают карту и противоположные стороны, затем хост загружает бой. В песочнице каждый строит только свою сторону. Для старта оба нажимают READY. F7 — панель, F5 — взять солдата, F6 — отпустить." },
            { "Your side", "Ваша сторона" },
            { "Map", "Карта" },
            { "Win condition", "Условие победы" },
            { "KILL ALL", "УБИТЬ ВСЕХ" },
            { "CAPTURE POINTS", "ЗАХВАТ ТОЧЕК" },
            { "LOAD BATTLE FOR BOTH", "ЗАГРУЗИТЬ БОЙ ДЛЯ ОБОИХ" },
            { "READY TO START", "ГОТОВ К СТАРТУ" },
            { "READY ✓ (WAITING)", "ГОТОВ ✓ (ЖДЁМ)" },
            { "BACK TO SETUP", "НАЗАД В РЕДАКТОР" },
            { "RESEND SCENARIO", "ОТПРАВИТЬ СЦЕНАРИЙ" },
            { "DISCONNECT / CLOSE ROOM", "ОТКЛЮЧИТЬСЯ / ЗАКРЫТЬ КОМНАТУ" },
            { "DISCONNECT", "ОТКЛЮЧИТЬСЯ" },
            { "POSSESS (F5)", "ВЗЯТЬ СОЛДАТА (F5)" },
            { "RELEASE (F6)", "ОТПУСТИТЬ (F6)" },
            { "F7 close · F5 possess · F6 release · Esc menu", "F7 — закрыть · F5 — взять · F6 — отпустить · Esc — меню" },
            { "Multiplayer is off", "Сетевая игра выключена" },
            { "Your address: ", "Ваш адрес: " },
            { "Player: ", "Игрок: " },
            { "Waiting for a player to join...", "Ожидание подключения игрока..." },
            { "Host: ", "Хост: " },
            { "connecting...", "подключение..." },
            { "Waiting for the host. The editor is synchronized.", "Ожидание хоста. Редактор синхронизирован." },
            { "Waiting for the host...", "Ожидание хоста..." },
            { "Battle synchronized.", "Бой синхронизирован." },
            { "Synchronizing the battle...", "Синхронизация боя..." },
            { "Spectating", "Наблюдение" },
            { "Controlling: ", "Управление: " },
            { "READY: ", "ГОТОВЫ: " },
            { " / ", " / " },
            { "   · you are ready", "   · вы готовы" },
            { "  ✓", "  ✓" },
            { "  (other)", "  (другой игрок)" },
            { "Alpha", "Альфа" },
            { "Bravo", "Браво" },
            { "The other player has that side. Choose the opposite side.", "Эта сторона занята другим игроком. Выберите противоположную." },
            { "The side is fixed once the battle has started.", "После начала боя сторону менять нельзя." },
            { "Could not listen on port ", "Не удалось открыть порт " },
            { ". Another program may use it.", ". Возможно, порт занят другой программой." },
            { "Connecting to ", "Подключение к " },
            { "Connected. Waiting for the host...", "Подключено. Ожидание хоста..." },
            { "The connection was closed", "Соединение закрыто" },
            { "The other player disconnected", "Другой игрок отключился" },
            { "Disconnected by the player", "Отключено игроком" },
            { "Disconnected", "Отключено" },
            { "Connection lost - back to the setup.", "Связь потеряна — возврат в редактор." },
            { "Waiting for the other player to load the map.", "Ожидание загрузки карты другим игроком." },
            { "The battle is still synchronizing.", "Бой ещё синхронизируется." },
            { "The battle is still synchronizing", "Бой ещё синхронизируется" },
            { "No free soldiers of your side.", "Нет свободных солдат вашей стороны." },
            { "Start a battle first.", "Сначала начните бой." },
            { "The host took that soldier.", "Хост забрал этого солдата." },
            { "The other player is controlling that soldier", "Этим солдатом управляет другой игрок" },
            { "The host is controlling that soldier", "Этим солдатом управляет хост" },
            { "You command ", "Вы командуете только стороной " },
            { " only", "" },
            { "Only the host ends the battle.", "Бой завершает только хост." },
            { "Waiting for the other player to be ready.", "Ожидание готовности другого игрока." },
            { "Waiting for the other player.", "Ожидание другого игрока." },
            { "Both players are not ready yet.", "Оба игрока ещё не готовы." },
            { "The fight is on.", "Бой начался." },
            { "Fight started.", "Бой начался." },
            { "Fight started. Synchronizing...", "Бой начался. Синхронизация..." },
            { "Battle started. Waiting for the host's state...", "Бой начался. Ожидание состояния от хоста..." },
            { "Back in the sandbox.", "Возврат в редактор." },
            { "Back in the sandbox. You can edit again.", "Возврат в редактор. Можно снова редактировать." },
            { "Sandbox ready. Waiting for the other player.", "Редактор готов. Ожидание другого игрока." },
            { "Sandbox ready.", "Редактор готов." },
            { "In the sandbox. Waiting for the host.", "В редакторе. Ожидание хоста." },
            { "Other player is ready.", "Другой игрок готов." },
            { "Other player is ", "Другой игрок — " },
            { "Connected: ", "Подключено: " },
            { "Connected to ", "Подключено к " },
            { "Loading ", "Загрузка " },
            { "...", "..." },
            { "Unknown message ", "Неизвестное сообщение " },
            { "Protocol mismatch: update the mod on both machines.", "Несовпадение версий: обновите мод на обоих ПК." },
            { "Room is open. Your address: ", "Комната открыта. Ваш адрес: " },
            { "Player connected, handshake...", "Игрок подключён, рукопожатие..." },
            { "You are ", "Вы — " },
            { "You are down.", "Вы ранены и не можете действовать." },
            { "Fight started before the client scene was ready; waiting for SceneReady", "Бой начался до готовности клиента; ожидание SceneReady" },
            { "Reinforcements are controlled by the host.", "Подкреплением управляет хост." },
            { "Win condition: ", "Условие победы: " },
            { "capture points", "захват точек" },
            { "kill all", "убить всех" },
            { "Point ", "Точка " },
            { " captured by ", " захвачена стороной " },
            { " is contested.", " оспаривается." },
            { " captured all points - VICTORY!", " захватила все точки — ПОБЕДА!" },
            { " wins by capture.", " побеждает захватом." },
            { " is held by ", " удерживается стороной " },
            { "Both sides are down - draw.", "Обе стороны уничтожены — ничья." },
            { " eliminated the enemy - VICTORY!", " уничтожила противника — ПОБЕДА!" },
            { " wins by elimination.", " побеждает уничтожением." },
            { "You eliminated the enemy - VICTORY!", "Вы уничтожили противника — ПОБЕДА!" },
            { "Draw - both sides are down.", "Ничья — обе стороны уничтожены." },
            { "The other player is ready.", "Другой игрок готов." },
            { "Connection failed: ", "Ошибка подключения: " },
            { "Could not resolve ", "Не удалось разрешить адрес " },
            { "Could not resolve", "Не удалось разрешить адрес" },
            { "Bad roster json: ", "Ошибка ростера: " },
            { "Multiplayer manager ready. F7 - panel, F5 - possess, F6 - release.", "Менеджер сетевой игры готов. F7 — панель, F5 — взять, F6 — отпустить." }
        };

        public static string T(string english)
        {
            if (string.IsNullOrEmpty(english))
            {
                return english;
            }
            bool russian;
            try
            {
                russian = !Loc.English;
            }
            catch
            {
                russian = false;
            }
            string result;
            if (russian && Russian.TryGetValue(english, out result))
            {
                return result;
            }
            return english;
        }

        public static string Dynamic(string english)
        {
            if (string.IsNullOrEmpty(english))
            {
                return english;
            }
            string t = T(english);
            if (t != english)
            {
                return t;
            }
            if (!IsRussian())
            {
                return english;
            }
            if (english.StartsWith("Your address: "))
            {
                return "Ваш адрес: " + english.Substring(14);
            }
            if (english.StartsWith("Room is open. Your address: "))
            {
                return "Комната открыта. Ваш адрес: " + english.Substring(28);
            }
            if (english.StartsWith("Player: "))
            {
                return "Игрок: " + english.Substring(8);
            }
            if (english.StartsWith("Connected: "))
            {
                return "Подключено: " + english.Substring(11);
            }
            if (english.StartsWith("Connected to "))
            {
                return "Подключено к " + english.Substring(13);
            }
            if (english.StartsWith("You are "))
            {
                return "Вы — " + english.Substring(8);
            }
            if (english.StartsWith("Controlling: "))
            {
                return "Управление: " + english.Substring(13);
            }
            if (english.StartsWith("Loading "))
            {
                return "Загрузка " + english.Substring(8);
            }
            if (english.StartsWith("Other player is "))
            {
                return "Другой игрок — " + english.Substring(16);
            }
            if (english.StartsWith("Win condition: "))
            {
                return "Условие победы: " + english.Substring(15);
            }
            if (english.StartsWith("Point "))
            {
                return "Точка " + english.Substring(6);
            }
            if (english.EndsWith(" wins by capture."))
            {
                return english.Substring(0, english.Length - 18) + " побеждает захватом.";
            }
            if (english.EndsWith(" wins by elimination."))
            {
                return english.Substring(0, english.Length - 22) + " побеждает уничтожением.";
            }
            if (english.EndsWith(" eliminated the enemy - VICTORY!"))
            {
                return english.Substring(0, english.Length - 34) + " уничтожила противника — ПОБЕДА!";
            }
            if (english.EndsWith(" captured all points - VICTORY!"))
            {
                return english.Substring(0, english.Length - 34) + " захватила все точки — ПОБЕДА!";
            }
            if (english.EndsWith(" is ready."))
            {
                return english.Substring(0, english.Length - 10) + " готов.";
            }
            if (english.StartsWith("The battle is still synchronizing"))
            {
                return "Бой ещё синхронизируется.";
            }
            if (english.StartsWith("Waiting for "))
            {
                return "Ожидание: " + english.Substring(12);
            }
            return english;
        }

        private static bool IsRussian()
        {
            try
            {
                return !Loc.English;
            }
            catch
            {
                return false;
            }
        }

        public static string F(string english, params object[] args)
        {
            return string.Format(T(english), args);
        }
    }
}
