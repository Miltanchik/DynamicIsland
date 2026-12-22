# PROGRESS.md — Журнал прогресса Dynamic Island

## Завершённая задача: v3.7.5 — Фикс залипания локальных медиафайлов, резолв hex-AUMID, игнор всех видео и ручной сброс сессии
- Базовый коммит (точка возврата): `3c28058` (`v3.7.4`).

### Статус шагов
- [x] Анализ первопричин в `NativeDynamicIsland.cs` (`QueryAllPlayers`, `PureMusicOnlyKeywords`, `FormatFriendlyAppName`, `IsBrowserAppId`, `ShowPlayerSelectionMenu`, `OnMouseDown`, `SettingsForm`).
- [x] Обновлены `SPEC.md`, `PLAN.md`, `PROGRESS.md`.
- [x] Шаг 2 (TDD): добавлены красные автотесты в `tests/DynamicIslandTests.cs`, подтверждён красный прогон на `v3.7.4` (`44 passed, 8 failed`).
- [x] Шаг 3: реализованы очистка закрытых локальных медиафайлов (без воскрешения `GetCurrentSession()`, сброс `Closed`/`Opened`/`Stopped`/`Changing`, проверка живости процесса на паузе, мгновенная чистка `_sessionCache`), резолв `hex-AUMID` без утечки сырого hex в `DisplayAppName`/`Artist`, расширение и включение по умолчанию «Игнорировать видео (браузер и файлы)» (`ignore_video_v375_applied`) и пункт «Очистить текущую сессию» в контекстных меню острова и трея.
- [x] Шаг 4: сборка `v3.7.5`, пройдены 86/86 автотестов.
- [x] Шаг 5: независимое ревью субагентом выявило 6 краевых случаев (`RawTrackKey` при пустых метаданных, `ClearDismissedSession` при `Stopped`/выходе процесса, автоподбор шрифта в `DrawSegmentedToggle` без `...`, защита кэша `ResolveHexAumid` от системных окон, UWP-процесс `Yandex.Music`, висящее тире в Live-баннере) — все 6 исправлены, пройдены **88/88** автотестов, визуальный рендер `SettingsForm` чистый (без обрезаний), Windows Defender — **0 угроз** на всех 4 артефактах.
- [x] Шаг 6: публикация `v3.7.5` в `main` + **GitHub Releases** и обновление локально установленной версии без затирания `config.json`.

---

## Завершённая задача: v3.7.4 — Фикс залипания YouTube hover-preview + «Игнорировать видео из браузера»
- Базовый коммит: `e40a120` (`v3.7.3`) → опубликован `3c28058` (`v3.7.4`), 43/43 автотеста, 0 угроз Defender.
