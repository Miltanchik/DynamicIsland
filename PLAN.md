# PLAN.md — План реализации v3.7.4

1. **Протокол и память проекта:** зафиксировать `AGENTS.md`, `SPEC.md`, `PLAN.md`, `PROGRESS.md`, синхронизировать `.cursorrules`, `CLAUDE.md`, `GEMINI.md` и стейджинг в `tools/publish_release.py`.
2. **TDD (красные автотесты):** создать `tests/DynamicIslandTests.cs` и `tools/run_tests.py`, покрывающие:
   - отброс `Stopped`/`Closed`/`Opened`/`Changing` и неподтверждённых `Paused` браузерных сессий;
   - блокировку тихого YouTube hover-preview (`Playing` без WASAPI-звука — даже дольше 5 сек);
   - задержку подтверждения кратковременных (< 1200 мс) браузерных сессий со звуком и подтверждение после ≥ 1200 мс;
   - сохранение подтверждённой браузерной сессии на `Paused` и мгновенную автоочистку при `Stopped`/`Closed` или смене трека;
   - возврат к активному музыкальному плееру (Яндекс Музыка / Spotify) после остановки/игнорирования браузерного видео;
   - работу `ignore_browser_video = true` (фильтрация YouTube/Twitch/Rutube/VK Видео и `MediaPlaybackType.Video`, пропуск YouTube Music / VK Музыки / SoundCloud / Яндекс Музыки / Spotify);
   - работу `ignore_browser_video = false` (полноценное видео со звуком проходит, hover-preview всё равно отсеивается);
   - сохранность конфига (`ignore_browser_video`, `game_metrics_opacity_pct`, `game_metrics_custom_pos`).
   Запустить тесты на текущем коде (`v3.7.3`) и убедиться, что новые проверки падают.
3. **Реализация в `NativeDynamicIsland.cs`:**
   - добавить `ignore_browser_video` в `IslandConfigData`;
   - добавить `CoreAudioBridge.HasAudibleBrowserAudio(string browserAppId)` (проверка `AudioSessionStateActive`, `!Mute`, `Volume > 0.001`, `IAudioMeterInformation.GetPeakValue > 0.0005`);
   - добавить детектор заголовков окон браузера `SystemSensors.GetBrowserWindowTitleHint(string browserAppId)`;
   - реализовать `BrowserMediaFilter` (классификатор + state machine фильтрации превью) и подключить в `MultiPlayerMediaController.QueryAllPlayers` (с сохранением `SmtcVideoPlayingNow`/`SmtcBrowserPlayingNow` для `hide_on_video_playback`);
   - очистить `PaintCompactHud` от «призрачной» карточки и замершей линии эквалайзера при `NativeSession == null`;
   - добавить тумблер **«ИГНОРИРОВАТЬ ВИДЕО ИЗ БРАУЗЕРА»** в `SettingsForm` (вкладка 1 «МОДУЛИ ОСТРОВА» → «ПЛЕЕР») с мгновенным применением в `OpenSettingsDialog` -> `SettingsSaved`.
4. **Проверка зелёных тестов (TDD):** собрать `v3.7.4` (`--no-push`) и прогнать `py -3 tools/run_tests.py` без изменения тестов — добиться 100% pass.
5. **Независимое ревью:** запустить отдельного субагента-ревьюера без истории рассуждений для сверки `git diff` со `SPEC.md`. Исправить все найденные замечания.
6. **Визуальная проверка UI и Windows Defender:** отрендерить реальные скриншоты `SettingsForm` (Tab 1 → «ПЛЕЕР») и компактного острова (пустой / с треком), проверить отсутствие перекрытий/обрезаний, прогнать `MpCmdRun.exe` по всем 4 артефактам.
7. **Релиз `v3.7.4`:** обновить `README.md`, `PROGRESS.md`, `release/`, запушить в `main`, опубликовать тег `v3.7.4` + **GitHub Releases** с 6 ассетами и обновить локальное приложение без затирания `config.json`.
