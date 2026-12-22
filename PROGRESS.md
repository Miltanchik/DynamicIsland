# PROGRESS.md — Журнал прогресса Dynamic Island

## Завершённая задача: v3.7.4 — Фикс залипания YouTube hover-preview + «Игнорировать видео из браузера»
- Базовый коммит (точка возврата): `e40a120` (`v3.7.3`).

### Статус шагов
- [x] Анализ первопричин в `NativeDynamicIsland.cs` (`MultiPlayerMediaController`, `CoreAudioBridge`, `PaintCompactHud`, `SettingsForm`, `SystemSensors`).
- [x] Созданы `AGENTS.md`, `SPEC.md`, `PLAN.md`, `PROGRESS.md`, обновлены `.cursorrules`, `CLAUDE.md`, `GEMINI.md`, `.gitignore`, `tools/publish_release.py`.
- [x] Шаг 2 (TDD): написаны автотесты `tests/DynamicIslandTests.cs` + `tools/run_tests.py`, подтверждён красный прогон на `v3.7.3` (`4 passed, 3 failed`).
- [x] Шаг 3: реализованы `CoreAudioBridge.HasAudibleBrowserAudio`, `BrowserMediaFilter`, `SystemSensors.GetBrowserWindowTitleHint`, очистка компактного HUD без «призрачной» карточки/эквалайзера и тумблер «ИГНОРИРОВАТЬ ВИДЕО ИЗ БРАУЗЕРА» в `SettingsForm` (вкладка «Модули острова» → «Плеер»).
- [x] Шаг 4: пройдены все 43/43 автотеста без изменения тестов.
- [x] Шаг 5: проведено независимое код-ревью субагентом по `SPEC.md` и устранены все 15 найденных краевых случаев (защёлка видео/музыки на `trackKey` при переключении вкладок, удаление голого «звук» из музыкальных хинтов, реальный `wasapiAvailable`, `sideEffectFreeProbe`, порядок `MatchesBrowserFamily` для Arc/Zen/Edge, пересчёт `_currentPlayerIdx`, стабильность `hide_on_video_playback`, сериализация `_queryLock`, защита `"Запуск..."`).
- [x] Шаг 6: проверен визуальный UI-рендер `SettingsForm` (Tab 1 → «Плеер») и Windows Defender (`0` угроз на всех 4 файлах).
- [x] Шаг 7: публикация `v3.7.4` в `main` + **GitHub Releases** и обновление локально установленной версии без затирания `config.json`.
