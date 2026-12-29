# D2C Launcher (Windows 7 SP1 x64 fork)

Лаунчер для **Dotaclassic** — сообщественного сервера, запускающего оригинальную Dota 2 на движке Source 1.

---

## О проекте

Dotaclassic — это сообщественный проект по сохранению и поддержке старой версии Dota 2, которую Valve официально прекратила поддерживать. Лаунчер обеспечивает полный цикл для игры на сервере сообщества: аутентификацию через Steam, поиск матча и запуск игры.

**Бэкенд:** `https://dotaclassic.ru`

---

## Возможности

- **Аутентификация через Steam** — получение тикета аутентификации через вспомогательный процесс SteamBridge
- **Поиск матча** — очередь с обновлениями в реальном времени через Socket.IO (long-polling поверх BouncyCastle TLS)
- **Управление пати** — отправка и принятие приглашений, выход из пати
- **Проверка и загрузка игры** — валидация и обновление файлов игры по манифесту
- **Запуск игры** — автоматический запуск с нужными аргументами Source 1
- **Настройки игры** — управление cvars (лимит FPS, консоль, автоатака и др.) с двусторонней синхронизацией `config.cfg`

---

## Системные требования

- **ОС:** Windows 7 SP1 (x64)
- **VxKex:** для `d2c-launcher.exe` не требуется; нужен только для вспомогательного процесса `d2c-steam-bridge.exe`, чтобы загружать актуальный `steamclient64.dll` из установленного клиента Steam ([i486/VxKex](https://github.com/i486/VxKex) или форк [YuZhouRen86/VxKex-NEXT](https://github.com/YuZhouRen86/VxKex-NEXT))
- **Steam:** должен быть запущен для аутентификации
- **Игра:** папка с Dotaclassic (указывается при первом запуске)

---

## Настройка VxKex

VxKex подменяет импорты функций Windows 8/10 на собственные библиотеки совместимости, не затрагивая системные файлы Windows 7:

1. Скачайте релиз [i486/VxKex](https://github.com/i486/VxKex/releases) (или актуальную сборку [YuZhouRen86/VxKex-NEXT](https://github.com/YuZhouRen86/VxKex-NEXT/releases)) и установите его на Windows 7 SP1 x64
2. Распакуйте архив `d2c-win7.zip` в отдельную папку
3. Нажмите правой кнопкой мыши по `d2c-steam-bridge.exe` → **Свойства** → откройте вкладку **VxKex**
4. Включите галочку **Enable VxKex for this program** и нажмите **OK**
5. Для `d2c-launcher.exe` VxKex не включайте — основной процесс работает на Windows 7 SP1 напрямую

При переносе папки с лаунчером в другое место повторите шаги 3–4 для нового пути к `d2c-steam-bridge.exe`.

---

## Быстрый старт

1. Распакуйте архив `d2c-win7.zip` в отдельную папку
2. Включите VxKex только для `d2c-steam-bridge.exe` по инструкции выше
3. Убедитесь, что Steam запущен и вы вошли в аккаунт
4. Запустите `d2c-launcher.exe` и укажите папку с установленной Dotaclassic
5. Выберите режим игры и нажмите «Найти матч»

---

## Настройки игры

Лаунчер позволяет управлять основными игровыми параметрами прямо из интерфейса:

| Параметр | Cvar |
|----------|------|
| Лимит FPS | `fps_max` |
| Включить консоль | `con_enable` |
| Отключить зум камеры | `dota_camera_disable_zoom` |
| Принудительная атака правой кнопкой | `dota_force_right_click_attack` |
| Автоповтор правой кнопки | `dota_player_auto_repeat_right_mouse` |
| Сброс камеры при спавне | `dota_reset_camera_on_spawn` |
| Режим автоатаки | `dota_player_units_auto_attack` |
| Режим для дальтоников | (составной) |

Настройки синхронизируются двусторонне: изменения в игре подхватываются лаунчером, и наоборот.

---

## Сборка из исходников

### Требования

- .NET SDK (кросс-сборка с Linux поддерживается через `-p:EnableWindowsTargeting=true`)
- Python 3 (вызывается автоматически из MSBuild-таргета `PackageWin7Bundle` для запуска `patch-win7-time.py`)
- `zip` (для автоматической упаковки `d2c-win7.zip`)

### Сборка

```bash
dotnet build
```

### Запуск (отладка)

```bash
dotnet run --project d2c-launcher
```

### Публикация и упаковка (win-x64, Windows 7 SP1)

Одна команда собирает и публикует `d2c-launcher` и `SteamBridge` в `out/win7`, подкладывает `System.Diagnostics.DiagnosticSource.dll` (`8.0.1`, сборка `net6.0`), прогоняет `patch-win7-time.py` и создаёт `d2c-win7.zip`:

```bash
rm -rf out/win7 && dotnet publish d2c-launcher.csproj \
  -c Release \
  -r win-x64 \
  --self-contained true \
  -p:EnableWindowsTargeting=true \
  -o out/win7
```

### Тесты

```bash
dotnet test
```

---

## Особенности адаптации под Windows 7 SP1

- **Целевая платформа `net6.0-windows`** — последняя ветка .NET, запускающаяся на Windows 7 SP1.
- **TLS 1.2 / 1.3 в обход SChannel** — HTTPS-запросы в `LauncherHttp` и `SteamBridge` идут поверх `BouncyCastle.Cryptography` (`2.4.0`), а `RealSocket` работает через `TransportProtocol.Polling` (`AutoUpgrade = false`) с тем же `HttpClient`.
- **Патч `GetSystemTimePreciseAsFileTime`** — скрипт `patch-win7-time.py` автоматически заменяет ASCII и UTF-16LE строки `GetSystemTimePreciseAsFileTime` на `GetSystemTimeAsFileTime` (с добивкой нулями до исходной длины) в `.exe` и `.dll` внутри `out/win7`.
- **Проверка Защитника Windows** — пропускается на ОС старше Windows 8 (`OperatingSystem.IsWindowsVersionAtLeast(6, 2)`).

---

## Стек технологий

| Слой | Технология |
|------|-----------|
| Язык | C# (`net6.0-windows`) |
| UI | Avalonia UI 11.x (Fluent, тёмная тема) |
| Паттерн UI | MVVM (CommunityToolkit.Mvvm) |
| Сеть и TLS | `SocketsHttpHandler` + `BouncyCastle.Cryptography` 2.4.0 |
| Реальное время | SocketIOClient 3.1.1 (long-polling) |
| Steam | Steamworks.NET 2024.8.0 + SteamBridge subprocess |
| API-клиент | NSwag (генерация из OpenAPI) |

---

## Структура проекта

```text
d2c-launcher/        — основное приложение
  Views/             — Avalonia XAML-интерфейсы
  ViewModels/        — MVVM ViewModels
  Services/          — бизнес-логика (API, Socket.IO, LauncherHttp, настройки)
  Integration/       — мониторинг Steam, консольные команды Dota
  Models/            — модели данных
  Generated/         — авто-сгенерированный API-клиент (не редактировать)
SteamBridge/         — вспомогательный процесс для Steam SDK
patch-win7-time.py   — пост-патчер GetSystemTimePreciseAsFileTime для Windows 7 SP1
d2c-launcher.Tests/  — xUnit-тесты
```

---

## Сборка и публикация релиза

Сборка под Windows 7 SP1 x64 выполняется одной командой `dotnet publish` через MSBuild-таргет `PackageWin7Bundle`, после чего готовый архив загружается в тег `nightly`:

1. Публикация `d2c-launcher` и `SteamBridge` в `out/win7` и копирование `System.Diagnostics.DiagnosticSource.dll` (`8.0.1`, сборка `net6.0`)
2. Автоматический прогон `patch-win7-time.py` по `.exe` и `.dll` в `out/win7`
3. Упаковка результата в `d2c-win7.zip` и публикация в GitHub Release `nightly`

---

## Лицензия

Проект сообщества Dotaclassic. Не является официальным продуктом Valve.
