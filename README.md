<div align="center">

<img src="./assets/hero_banner.svg" alt="Dynamic Island for Windows 10 / 11" width="100%" />

<br /><br />

<p>
  <b>Бесплатный нативный Rust-оверлей для Windows 10 / 11 x64 от Miltanchik и Kayot.</b><br />
  Direct2D + DirectWrite, мульти-плеер, полка скриншотов, файловый Dropzone и пассивный игровой режим.
</p>

<br />

<a href="https://github.com/Miltanchik/DynamicIsland/raw/main/release/DynamicIslandWin_Setup.exe">
  <img src="./assets/download_button.svg" alt="Скачать Dynamic Island" width="340" />
</a>

<br /><br />

<p>
  <a href="https://github.com/Miltanchik/DynamicIsland/raw/main/release/DynamicIslandWin.exe">Скачать только приложение (x64, ~1 МБ)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Miltanchik/DynamicIsland/tree/main/release">Релиз v4.0.0</a>
  &nbsp;·&nbsp;
  <a href="#install">Установка</a>
  &nbsp;·&nbsp;
  <a href="#controls">Управление</a>
  &nbsp;·&nbsp;
  <a href="#build">Сборка</a>
</p>

<p>
  <img src="https://img.shields.io/badge/Version-4.0.0-22D3EE?style=flat" alt="Version 4.0.0" />
  <img src="https://img.shields.io/badge/Rust-Native%20Win32%20%2F%20WinRT-DEA584?style=flat&logo=rust&logoColor=white" alt="Rust Native" />
  <img src="https://img.shields.io/badge/Render-Direct2D%20%2B%20DirectWrite-0078D6?style=flat" alt="Direct2D + DirectWrite" />
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=flat&logo=windows&logoColor=white" alt="Windows 10 / 11 x64" />
  <img src="https://img.shields.io/badge/Runtime-Zero%20Dependencies-2ea44f?style=flat" alt="Zero Runtime Dependencies" />
</p>

<sub>Rust + Direct2D / DirectWrite (Grayscale AA, PerMonitorV2 DPI) + UpdateLayeredWindowIndirect · VSync · ~0% CPU в простое · без .NET CLR</sub>

</div>

---

## 🎬 Промо и демонстрация

<div align="center">

https://github.com/user-attachments/assets/53f2b2b7-8033-47a6-a0eb-30f060b7d3dc

</div>

---

## ⚡ Что нового в v4.0.0 (Native Rust Edition)

- **Полный перенос 1-в-1 на нативный Rust**: нулевой оверхед .NET CLR и сборщика мусора, один компактный x64-бинарник (~1 МБ, `opt-level = 3`, `lto = "fat"`, `strip = true`), минимальное потребление RAM и ~0% CPU в простое благодаря рендеру по требованию и адаптивному VSync-таймеру под частоту монитора.
- **Direct2D + DirectWrite без «лесенок»**: чёткое сглаживание шрифтов (`GRAYSCALE` AA) на прозрачных слоёных окнах, поддержка `PerMonitorV2` DPI и аппаратное декодирование обложек/фонов через WIC.
- **Пассивный игровой режим без реакции на `Ctrl`**: в полноэкранных играх окно строго прозрачно для ввода (`WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW`) и полностью игнорирует нажатие/удержание `Ctrl`.
- **Современные тёмные контекстные меню и умный запуск плееров**: скруглённые слоёные меню и подменю в стиле острова, строгий SMTC-матчинг по `AppId` (выбор другого плеера никогда не запускает на паузе `Opera` и автоматически переключает остров на запущенный плеер).
- **Мгновенные автообновления**: проверка и загрузка обновлений через `WinHTTP` по актуальному commit SHA (`GitHub Git Ref API`) с проверкой `SHA-256` и обходом 5-минутного кэша CDN.

---

## ✨ Основные возможности

- **Мульти-плеер и управление звуком**: интеграция с Яндекс Музыкой, Spotify, VK Музыкой, YouTube Music, Apple Music, AIMP, foobar2000, VLC и браузерами через WinRT SMTC, переключение активных сессий (`1/2`), эквалайзер с автопаузой, двусторонняя фоновая синхронизация лайков (`♥` через UI Automation + `VK_F`), раздельная регулировка громкости (`Общий звук` и `Музыка`) с ручным вводом процентов.
- **Продуктивность и файловая полка (Dropzone)**: таймер Помодоро с синтезированными и пользовательскими мелодиями, док ярлыков (`[ + ]`) с цикличной прокруткой, Dropzone и системная телеметрия (`CPU • RAM • Net`).
- **Хранилище скриншотов и Стоп-таймер загрузок**: перехват скриншотов (`Win + Shift + S`), быстрая очистка/удаление и автоматический перевод ПК в Сон / Гибернацию / Выключение после завершения загрузок.
- **Игровой режим, скрытие при видео и Режим «Призрака»**: автоматическое определение полноэкранных D3D-игр с полоской неоновой телеметрии (`CPU • GPU • Temp • RAM • Ping` через NVML и PDH) или авто-скрытием, авто-скрытие при полноэкранном видео (включая браузеры и `Telegram.exe`) и режим «Призрака».
- **Пульт настроек (`Kinetic Stage & Deck`)**: 4 раздела с переключением клавишами `1`–`4` (с защитой текстового ввода), 9 акцентных тем острова, 5 тем окна настроек, живой предпросмотр и точный ввод значений с клавиатуры.

---

<a id="install"></a>

## 🚀 Установка и запуск

### Вариант 1 — Готовый установщик (рекомендуется)
1. Нажмите большую кнопку **«Скачать DYNAMIC ISLAND»** вверху страницы или скачайте **`DynamicIslandWin_Setup.exe`** из папки [`release/`](https://github.com/Miltanchik/DynamicIsland/tree/main/release).
2. Запустите установщик — приложение установится в `%LOCALAPPDATA%\Programs\DynamicIslandWin`, создаст ярлыки и автоматически запустится. Все существующие настройки из v3.x сохраняются полностью.

<a id="build"></a>

### Вариант 2 — Сборка из исходников (Rust)
Требуется установленный [Rust toolchain](https://rustup.rs/) (`stable-x86_64-pc-windows-msvc`):

```powershell
cd rust
cargo build --release
# Готовый бинарник: rust\target\release\DynamicIslandWin.exe
```

Запуск модульных тестов:

```powershell
cd rust
cargo test
```

Сборка полного релиза с установщиком `DynamicIslandWin_Setup.exe` и обновлением `release/version.json`:

```powershell
py -3 tools/publish_release.py patch
```

---

<a id="controls"></a>

## 🎮 Управление и горячие клавиши

| Действие | Как использовать |
| :--- | :--- |
| **Раскрыть / свернуть остров** | Наведите курсор на капсулу у верхнего края экрана или кликните ЛКМ |
| **Глобальная горячая клавиша** | **`Alt + Space`** — раскрыть/свернуть остров или выйти из режима «Призрака» (отключено в играх) |
| **Переключение страниц** | Нажмите на стрелочки **`‹`** и **`›`** по краям раскрытого острова |
| **Открыть настройки** | Нажмите **ПКМ** по свёрнутому острову, иконку **`⚙`** или через меню в трее; разделы переключаются клавишами **`1`–`4`** |
| **Изменение размера на лету** | Вне игр: **`Левый Ctrl` + ЛКМ** — ресайз; **`Левый Ctrl` + Колёсико** — масштаб UI; **`Левый Ctrl` + СКМ** — сброс |
| **Регулировка громкости** | Перетаскивайте ползунки **`Общий звук`** / **`Музыка`** или кликните по **`%`** для точного ввода числа с клавиатуры |
| **Смена и запуск плеера** | ЛКМ по бейджу плеера — следующий (`1/2`); ПКМ по раскрытому острову — меню активных плееров и запуск другого плеера |
| **Скриншоты и авто-сон** | Перейдите на 2-ю страницу острова (`📷`) для работы со скриншотами и настройки стоп-таймера загрузок (`🌙`) |

---

<a id="settings"></a>

## 🗂 Где хранятся настройки

Конфигурация сохраняется автоматически в `%APPDATA%\DynamicIslandWin\config.json` (с зеркалом в `%APPDATA%\DinamicIsland\settings.json`) и полностью совместима со всеми версиями 3.x и 4.x.
