# PROGRESS.md — Журнал прогресса Dynamic Island

## Текущая задача: v4.0.0 — 6 новых модулей + исправления фильтра видео и обложек (локальная сборка на тест, без пуша)
- Базовый коммит: `d597fe8` (включает уже реализованные локально фиксы фильтра видео и обложек `v3.7.6` — 110/110 тестов).

### Статус шагов
- [x] Реализованы и проверены локально фиксы фильтра видео (default-deny allowlist + `hex-AUMID`) и гонкобезопасных обложек (110/110 тестов).
- [x] Согласованы с пользователем все 4 архитектурных решения и целевая версия `v4.0.0`.
- [x] Субагенты составили точную карту интеграции (`WndProc`, Page 2, `MicroTelemetryService`, Fullscreen, `SettingsForm`).
- [x] Обновлены `SPEC.md`, `PLAN.md`, `PROGRESS.md`.
- [x] Шаг 1 (TDD): добавлены автотесты для всех 6 модулей `v4.0.0` (подтверждён RED baseline `110 passed, 15 failed`).
- [x] Шаг 2: реализованы все 6 модулей (`ClipboardShelfManager`, `QuickNotesStore`, `SmartDownloadsWatcher`, `AmbientGlowController`, `SystemEventsMonitor`, `GameOverlayProfileManager` + `EtwFpsCounter`) в `NativeDynamicIsland.cs`.
- [x] Шаг 3: интегрирован UI (Page 2 мини-вкладки `Скрины`/`Буфер`/`Заметки`, активируемый попап ввода заметок, Smart Downloads тост, Ambient Glow, `RCtrl`/`RAlt` по профилю игры, `SettingsForm`, `GameProfilesDialogForm`).
- [x] Шаг 4: локальная сборка `v4.0.0`, **161/161** автотестов PASS, два независимых ревью кода (все P0/P1/P2 исправлены), визуальная проверка PNG-рендера 4 экранов UI (0 перекрытий/обрезок), Windows Defender (0 угроз на всех 4 артефактах), локальное обновление `DynamicIslandWin.exe` `v4.0.0.0` выполнено без затирания `config.json`.
- [x] Шаг 5 (Публикация `v4.0.0`): получено одобрение пользователя; обновлён `README.md`, выполняется коммит, пуш в `main` и публикация GitHub Release `v4.0.0`.
