# PLAN.md — План реализации v4.0.0

1. **Память проекта и TDD (красные автотесты):** обновить `SPEC.md`, `PLAN.md`, `PROGRESS.md` и добавить автотесты в `tests/DynamicIslandTests.cs` для всех 6 новых модулей:
   - конфиг (`enable_clipboard_shelf`, `enable_quick_notes`, `enable_smart_downloads`, `enable_ambient_glow` default `true`, `enable_sys_lang_caps_pills`, `enable_sys_bluetooth_pills`, `sys_pills_hide_fullscreen` default `true`, `game_profiles`, JSON roundtrip);
   - `ClipboardShelfManager`: хранение макс. 5 элементов, дедупликация, очистка, фильтрация секретных форматов (`IsSensitiveFormatName`), самоподавление эха;
   - `QuickNotesStore`: добавление до 6 заметок, переключение `done`, удаление, JSON сериализация/десериализация в отдельный файл;
   - `SmartDownloadsWatcher`: распознавание `.crdownload`/`.part`/`.tmp`/`.opdownload`, расчёт скорости, завершение и формирование аргументов `explorer.exe /select,"<path>"`;
   - `AmbientGlowController`: `NormalizeGlowColor` (защита от тёмных, белых и грязно-серых цветов, плавный lerp);
   - `SystemEventsMonitor`: форматирование пилюль раскладки/Caps Lock и Bluetooth-устройств (+ батарея %);
   - `GameOverlayProfileManager` + `MicroTelemetryService`: автоопределение популярных игр (CS2 → Шутер, Cyberpunk → Сингл), ручное переопределение `.exe` (вкл. `Отключить оверлей`), сохранение позиции/прозрачности по `RAlt` в активный профиль, форматирование строки метрик по профилю и безопасный статус ETW FPS без прав админа.
2. **Реализация 6 модулей в `NativeDynamicIsland.cs`:**
   - добавить модели конфига (`GameProfileRule`, поля в `IslandConfigData`);
   - реализовать `ClipboardShelfManager`, `QuickNotesStore`, `SmartDownloadsWatcher`, `AmbientGlowController`, `SystemEventsMonitor`, `GameOverlayProfileManager` и `EtwFpsCounter`;
   - расширить `MicroTelemetryService` поддержкой `RamUsagePct`, `FpsValue`, `HasLiveFps` и `FormatNeonTelemetryLine(GameProfileRule)`;
   - улучшить `SystemSensors.IsForegroundFullscreenGame` (возврат `exe`/`pid`, приоритет пользовательских `game_profiles`, учёт смены разрешения и удержание `HWND_TOPMOST`).
3. **Интеграция UI в `DynamicIslandOverlayForm` и `SettingsForm`:**
   - 2-я страница раскрытого острова: мини-вкладки `Скрины` / `Буфер` / `Заметки`, клики (ЛКМ копировать, `↵`/Shift+ЛКМ вставить), inline `_noteInputBox` по `Enter`, чекбоксы и удаление заметок;
   - компактный HUD: Ambient Glow (обводка + мягкий радиальный отблеск), индикатор загрузок + 5-сек пилюля «Загрузка завершена» с кнопкой «Открыть папку», системные клик-сквозные пилюли раскладки/Caps/Bluetooth;
   - `RCtrl` игровая панель: переключение пресета активной игры + кнопка «Профили...»;
   - `RAlt` drag/wheel: запись координат/прозрачности в профиль активной игры;
   - `SettingsForm` (вкладки 1, 2, 3) + диалог `GameProfilesDialogForm` (выбор из процессов / обзор `.exe`, выбор пресета и метрик, заметка про античиты и Borderless).
4. **Локальная сборка `v4.0.0`, зелёные тесты, ревью, визуальный UI-рендер и Defender (БЕЗ ПУША!):**
   - собрать `v4.0.0` (`--no-push --skip-readme --update-local`), добиться 100% pass всех автотестов;
   - провести независимое ревью субагентом по `SPEC.md` и исправить все замечания;
   - отрендерить реальные PNG-скриншоты всех изменённых вкладок `SettingsForm`, диалога `GameProfilesDialogForm` и 2-й страницы острова (`Скрины`/`Буфер`/`Заметки`) для визуальной проверки отсутствия наложений;
   - просканировать артефакты Windows Defender (`0` угроз) и обновить локальное приложение для тестирования пользователем.
5. **Публикация в GitHub (ТОЛЬКО после явного одобрения пользователя).**
