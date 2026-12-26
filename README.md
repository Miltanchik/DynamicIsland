<div align="center">

<img src="./assets/hero_banner.svg" alt="Dynamic Island for Windows 10 / 11" width="100%" />

<br /><br />

<p>
  <b>Бесплатный нативный High-FPS оверлей для Windows 10 / 11 x64 от Miltanchik и Kayot.</b><br />
  Мульти-плеер с Ambient Glow, буфер обмена, быстрые заметки, индикатор загрузок, Live-уведомления и игровой режим с профилями игр.
</p>

<br />

<a href="https://github.com/Miltanchik/DynamicIsland/releases/latest/download/DynamicIslandWin_Setup.exe">
  <img src="./assets/download_button.svg" alt="Скачать Dynamic Island" width="340" />
</a>

<br /><br />

<p>
  <a href="https://github.com/Miltanchik/DynamicIsland/releases/latest/download/DynamicIslandWin_Portable.zip">Скачать портативный архив (.zip)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Miltanchik/DynamicIsland/releases/latest/download/DynamicIslandWin.exe">Только .exe (x64)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Miltanchik/DynamicIsland/releases/latest">Релиз v4.0.3</a>
  &nbsp;·&nbsp;
  <a href="#latest-update">Что нового</a>
  &nbsp;·&nbsp;
  <a href="#install">Установка</a>
  &nbsp;·&nbsp;
  <a href="#controls">Управление</a>
</p>

<p>
  <!-- VERSION_BADGE_START -->
  <img src="https://img.shields.io/badge/Version-4.0.3-22D3EE?style=flat" alt="Version 4.0.3" />
  <!-- VERSION_BADGE_END -->
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=flat&logo=windows&logoColor=white" alt="Windows 10 / 11 x64" />
  <img src="https://img.shields.io/badge/Render-DWM%20VSync%20High--FPS-2ea44f?style=flat" alt="DWM VSync High-FPS" />
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat" alt=".NET Framework 4.8" />
  <img src="https://img.shields.io/badge/Dependencies-None-2ea44f?style=flat" alt="No Dependencies" />
</p>

<sub>C# Win32 Layered DIB + DWM VSync (PerMonitorV2 DPI) · без внешних зависимостей · проверка целостности SHA-256</sub>

</div>

---

<a id="latest-update"></a>

<!-- LATEST_UPDATE_START -->
## 🆕 Последнее обновление — v4.0.3

- **Устранение самопроизвольного закрытия (`0xc0000374` / `STATUS_HEAP_CORRUPTION`) в WinRT SMTC:** по анализу дампа падения полностью переработан жизненный цикл COM/WinRT-обёрток `Windows.Media.Control` — добавлена явная отписка (`UnwireSessionEvents` / `UnwireAllSmtcSessions`) от `MediaPropertiesChanged`, `PlaybackInfoChanged`, `SessionsChanged` и `CurrentSessionChanged` вне `_smtcLock`, удалена пустая подписка `TimelinePropertiesChanged`, а кэш сессий переиспользуется до реального события смены сессий или сверки раз в 10 сек.
- **Устранение утечки и повторного освобождения `ReferenceImpl<MediaPlaybackType>`:** в список pure-music плееров добавлены `ru.yandex.desktop.music` (`YandexMusicMod` / Яндекс Музыка) и `music.yandex` — для музыкальных приложений нативный `PlaybackType` больше вообще не дёргается, а для браузеров и видеоплееров читается ровно 1 раз на трек/видео (`ApplyPlaybackTypeValue`) и кэшируется.
- **Стабилизация `WaitWinRt` и загрузчика обложек:** в `WaitWinRt<T>` синхронизировано освобождение `ManualResetEventSlim` и добавлен детерминированный `info.Close()` после завершения `IAsyncOperation`; чтение обложек через `OpenReadAsync()` сериализовано под `_coverWinRtReadLock` с мгновенным сбросом устаревших задач при быстром перелистывании треков (убирает накопление `SHCore`-потоков) и вызовом `reader.DetachStream()` перед `Dispose()`.
- **Включено из `v4.0.2`:** мгновенная синхронизация лайков новых треков за `0–2 мс` через локальный CDP-мост (`127.0.0.1:19222`) даже при свёрнутом плеере, тихий фон `HWND_BOTTOM | SWP_NOACTIVATE`, однотонный калькулятор с живыми курсами **ЦБ РФ** и интерактивной подсказкой **`?`**.

📦 [Скачать релиз v4.0.3 в GitHub Releases](https://github.com/Miltanchik/DynamicIsland/releases/tag/v4.0.3) · [SHA256SUMS.txt](https://github.com/Miltanchik/DynamicIsland/releases/latest/download/SHA256SUMS.txt)
<!-- LATEST_UPDATE_END -->

---

## 🎬 Промо и демонстрация

<div align="center">

<a href="https://github.com/Miltanchik/DynamicIsland/releases/download/v3.7.5/promo_github.mp4">
  <img src="./assets/promo_demo.webp" alt="Dynamic Island for Windows — промо-демонстрация" width="88%" />
</a>

<br />

<sub>
  Автопроигрываемое превью ·
  <a href="https://github.com/Miltanchik/DynamicIsland/releases/download/v3.7.5/promo_github.mp4">▶ Скачать полное видео со звуком (Full HD 60 FPS · 8.74 МБ)</a>
</sub>

</div>

---

## ✨ Основные возможности

- **Мульти-плеер, Ambient Glow и управление звуком:** интеграция с Яндекс Музыкой, Spotify, VK Музыкой, YouTube Music, Apple Music, AIMP и браузерами через WinRT SMTC, подсветка капсулы в цвет обложки (**Ambient Glow**), гонкобезопасные обложки, строгий allowlist-фильтр **«Игнорировать видео (браузер и файлы)»** (оставляет только музыку), пункт **«Очистить текущую сессию»**, переключение активных сессий (`1/2`), эквалайзер с автопаузой, двусторонняя синхронизация лайков (`♥`) и раздельная регулировка громкости (`Общий звук` и `Музыка`) с ручным вводом процентов.
- **Продуктивность, Полки (Скрины / Буфер / Заметки) и Dropzone:** встроенный таймер фокусировки (Помодоро), быстрый док приложений (`[ + ]`) с цикличной прокруткой, Dropzone для файлов, хранилище скриншотов (`Win + Shift + S`), **история буфера обмена (5 записей)** с авто-вставкой (`↵` / `Shift+ЛКМ`), **быстрые заметки и чеклист** (`notes.json`), **умный индикатор загрузок (`Downloads`)** с кнопкой *«Открыть папку»* и стоп-таймер закачек (Сон / Гибернация / Выключение).
- **Системные Live-уведомления и Умный игровой режим:** компактные click-through пилюли раскладки (`RU`/`EN`), `Caps Lock` и Bluetooth (+ заряд `%`); автоматическое определение полноэкранных игр, **профили игр по `.exe`** (*Шутер / Онлайн*, *Сингл / Сюжет*, *Свой профиль*, *Отключить оверлей*), античит-безопасный опциональный **ETW FPS** (без DLL-инъекций), телеметрия `FPS • CPU • GPU • Temp • RAM • Ping • Часы`, сохранение позиции/прозрачности по `RAlt` в профиль игры, авто-скрытие при видео (`Telegram.exe`, браузеры) и режим «Призрака».
- **Современный интерфейс и Пульт настроек (`Kinetic Stage & Deck`):** тёмные скруглённые контекстные меню и подменю в стиле острова, чёткие шрифты без «лесенок», 4 раздела настроек с переключением клавишами `1`–`4`, живой предпросмотр, точный ввод чисел и встроенное автообновление с проверкой `SHA-256`.

---

<a id="install"></a>

## 🚀 Установка и запуск

### Вариант 1 — Готовый установщик (рекомендуется)
1. Нажмите большую кнопку **«Скачать DYNAMIC ISLAND»** вверху страницы или загрузите **`DynamicIslandWin_Setup.exe`** (либо портативный **`DynamicIslandWin_Portable.zip`**) из раздела [GitHub Releases](https://github.com/Miltanchik/DynamicIsland/releases/latest).
2. Запустите установщик и нажмите **«Установить Dynamic Island»** — приложение установится в `%LOCALAPPDATA%\Programs\DynamicIslandWin`, создаст ярлыки и сразу запустится.

<a id="build"></a>

### Вариант 2 — Сборка из исходников
Никаких сторонних SDK устанавливать не нужно — используется встроенный компилятор `csc.exe` из Windows 10 / 11 и скрипт сборки:

```powershell
py -3 tools/publish_release.py sync --no-push
```

---

<a id="controls"></a>

## 🎮 Управление и горячие клавиши

| Действие | Как использовать |
| :--- | :--- |
| **Раскрыть / свернуть остров** | Наведите курсор на капсулу у верхнего края экрана или кликните ЛКМ |
| **Глобальная горячая клавиша** | **`Alt + Space`** — мгновенно раскрыть/свернуть остров или выйти из режима «Призрака» |
| **Переключение страниц острова** | Нажмите на стрелочки **`‹`** и **`›`** по левому и правому краям раскрытого острова |
| **Открыть настройки (`Studio Pro`)** | Нажмите **ПКМ** по свёрнутому острову, иконку **`⚙`** или через меню в трее; разделы переключаются клавишами **`1`–`4`** |
| **Изменение размера на рабочем столе** | **`Левый Ctrl` + ЛКМ** — ресайз; **`Левый Ctrl` + Колёсико** — масштаб; **`Левый Ctrl` + СКМ** — сброс |
| **Перетаскивание и прозрачность в игре** | **`Правый Alt (RAlt)` + ЛКМ** — свободно перетащить окно игровых метрик; **`RAlt` + Колёсико** — прозрачность (`20%–100%`, шаг 5%); **`RAlt` + СКМ** — вернуть в центр сверху (сохраняется строго в профиль активного `.exe`; `LAlt` и `LCtrl` в играх игнорируются) |
| **Настройка размера и пресета в игре** | Строго **`Правый Ctrl (RCtrl)` + мышь** — размер, масштаб, ползунок прозрачности, быстрый переключатель пресета игры и сброс (левый `Ctrl` в играх полностью игнорируется) |
| **Шпаргалка всех горячих клавиш** | Нажмите кнопку **`?`** в шапке настроек, **`ВСЕ ХОТКЕИ (?)`** во вкладке «Экран и режимы» или пункт **«Горячие клавиши и жесты...»** в меню трея |
| **Регулировка громкости** | Перетаскивайте ползунки **`Общий звук`** / **`Музыка`**, крутите колёсико или кликните по **`%`** для точного ввода числа |
| **Смена, запуск и очистка плеера** | ЛКМ по бейджу плеера — следующий (`1/2`); ПКМ по медиа-карточке/обложке или компактному острову с активным треком — список плееров, запуск другого плеера или **«Очистить текущую сессию»** |
| **Полки: Скрины, Буфер и Заметки** | На 2-й странице острова переключайте **`Скрины`** / **`Буфер`** (ЛКМ — копировать, **`↵`** или **`Shift+ЛКМ`** — авто-вставка `Ctrl+V`) / **`Заметки`** (клик по полю → `Enter` добавить, клик по строке — отметить `✓`) |
| **Точный ввод чисел в настройках** | Кликните по числовому значению справа от любого ползунка, введите число и нажмите `Enter` |

---

<a id="settings"></a>

## 🗂 Где хранятся настройки

Конфигурация сохраняется автоматически в `%APPDATA%\DynamicIslandWin\config.json` (с зеркалом `%APPDATA%\DinamicIsland\settings.json`), а быстрые заметки — в `%APPDATA%\DynamicIslandWin\notes.json`. Все пользовательские данные полностью сохраняются при обновлениях.
