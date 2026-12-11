<div align="center">

<img src="./assets/hero_banner.svg" alt="Dynamic Island for Windows 10 / 11" width="100%" />

<br /><br />

<p>
  <b>Бесплатный нативный High-FPS оверлей для Windows 10 / 11 x64 от Miltanchik и Kayot.</b><br />
  Мульти-плеер, полка скриншотов, файловый Dropzone, современные контекстные меню и умный игровой режим.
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
  <a href="https://github.com/Miltanchik/DynamicIsland/releases/latest">Релиз v3.7.2</a>
  &nbsp;·&nbsp;
  <a href="#latest-update">Что нового</a>
  &nbsp;·&nbsp;
  <a href="#install">Установка</a>
  &nbsp;·&nbsp;
  <a href="#controls">Управление</a>
</p>

<p>
  <!-- VERSION_BADGE_START -->
  <img src="https://img.shields.io/badge/Version-3.7.2-22D3EE?style=flat" alt="Version 3.7.2" />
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
## 🆕 Последнее обновление — v3.7.2

- **Чистая сборка без антивирусных триггеров:** удалены эвристические паттерны (`:Zone.Identifier`, `WScript.Shell`, устаревшее имя ресурса `Payload`), добавлен Win32-манифест `app.manifest` (`asInvoker`, `PerMonitorV2`) и полные метаданные сборок; все файлы проверены Windows Defender (0 угроз) и сопровождаются `SHA256SUMS.txt` и портативным архивом `DynamicIslandWin_Portable.zip`.
- **Мгновенный отклик и высокий FPS (120 / 144 / 165 / 240 Hz):** добавлен энергоэффективный DWM VSync-пейсер с абсолютным приоритетом пользовательского ввода (`GetQueueStatus(QS_INPUT)`), адаптивной частотой (быстрые переходы ~110–120 FPS, фоновый эквалайзер ~45 FPS, 0% в простое) и плавным открытием окон без мигания.
- **Игровой режим строго по `RCtrl`:** настройка окна игровых метрик переведена исключительно на правый Ctrl (`VK_RCONTROL`); левый Ctrl в играх полностью игнорируется, а само окно метрик остаётся пассивным (`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`).
- **Умный выбор плееров и мгновенные автообновления:** убран ложный запуск текущей сессии (`Opera` и др.) при выборе другого плеера, добавлено автопереключение активной сессии и обход 5-минутного кэша CDN при проверке обновлений.

📦 [Скачать релиз v3.7.2 в GitHub Releases](https://github.com/Miltanchik/DynamicIsland/releases/tag/v3.7.2) · [SHA256SUMS.txt](https://github.com/Miltanchik/DynamicIsland/releases/latest/download/SHA256SUMS.txt)
<!-- LATEST_UPDATE_END -->

---

## 🎬 Промо и демонстрация

<div align="center">

https://github.com/user-attachments/assets/53f2b2b7-8033-47a6-a0eb-30f060b7d3dc

</div>

---

## ✨ Основные возможности

- **Мульти-плеер и управление звуком:** интеграция с Яндекс Музыкой, Spotify, VK Музыкой, YouTube Music, Apple Music, AIMP, VLC и браузерами через WinRT SMTC, переключение активных сессий (`1/2`), строгий запуск другого плеера без ложного старта текущей сессии, эквалайзер с автопаузой, двусторонняя синхронизация лайков (`♥`) и раздельная регулировка громкости (`Общий звук` и `Музыка`) с ручным вводом процентов.
- **Продуктивность и файловая полка (Dropzone):** встроенный таймер фокусировки (Помодоро) со стандартными и своими мелодиями, быстрый док приложений (`[ + ]`) с цикличной прокруткой и тултипами, а также удобный Dropzone для временного хранения файлов.
- **Хранилище скриншотов и Стоп-таймер загрузок:** перехват `Win + Shift + S` / `PrtScn` с копированием в буфер и перетаскиванием в чаты, плюс автоматический перевод ПК в Сон / Гибернацию / Выключение после завершения загрузок.
- **Умный игровой режим и Режим «Призрака»:** автоматическое определение полноэкранных D3D-игр с переключением в пассивную полоску неоновой телеметрии (`CPU • GPU • Temp • RAM • Ping` через NVIDIA NVML, AMD ADL2 и PDH) или авто-скрытие, скрытие при полноэкранном видео (включая браузеры и `Telegram.exe`) и click-through режим «Призрака».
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
| **Настройка окна в игровом режиме** | Строго **`Правый Ctrl (RCtrl)` + мышь** (левый `Ctrl` в играх полностью игнорируется) |
| **Регулировка громкости** | Перетаскивайте ползунки **`Общий звук`** / **`Музыка`**, крутите колёсико или кликните по **`%`** для точного ввода числа |
| **Смена и запуск плеера** | ЛКМ по бейджу плеера — следующий (`1/2`); ПКМ по раскрытому острову — список активных плееров и запуск другого плеера |
| **Скриншоты и полка файлов** | Сделайте скриншот (`Win + Shift + S`) — клик во 2-й вкладке копирует его в буфер, перетаскивание отправляет файл в чат |
| **Точный ввод чисел в настройках** | Кликните по числовому значению справа от любого ползунка, введите число и нажмите `Enter` |

---

<a id="settings"></a>

## 🗂 Где хранятся настройки

Конфигурация сохраняется автоматически в `%APPDATA%\DynamicIslandWin\config.json` (с зеркалом `%APPDATA%\DinamicIsland\settings.json`) и полностью сохраняется при любых обновлениях приложения.
