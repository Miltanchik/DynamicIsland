# PLAN.md — План реализации v3.7.5

1. **Память проекта:** обновить `SPEC.md`, `PLAN.md`, `PROGRESS.md` под требования `v3.7.5`.
2. **TDD (красные автотесты):** расширить `tests/DynamicIslandTests.cs` новыми тестами и обновить ожидание `ignore_browser_video = true` по новой спецификации:
   - `IslandConfigData.ignore_browser_video` по умолчанию `true` + наличие `ignore_video_v375_applied` + JSON roundtrip;
   - `MultiPlayerMediaController.IsHexAumid` и `ResolveHexAumid` (`308046B0AF4A39CB` → `Firefox`, браузер определяется корректно, нераспознанный hex не считается выделенной музыкой, `FormatFriendlyAppName` никогда не возвращает сырой hex);
   - `BrowserMediaFilter.IsLocalVideoSession`: `MediaPlaybackType.Video`, `.mp4`/`.mkv`/`.mov`/`.avi`/`.webm` в `Microsoft.ZuneMusic` (Windows 11 Media Player), `Microsoft.ZuneVideo`, `Microsoft.Windows.Photos`, `VLC`, `MPC-HC`, `PotPlayer`, `wmplayer` → `true`; аудио в `Microsoft.ZuneMusic` / `Spotify` / `Яндекс Музыка` → `false`;
   - `MultiPlayerMediaController.ShouldDropSessionStatus`: `Closed (0)`, `Stopped (3)`, `Opened (1)`, `Changing (2)` отбрасываются корректно;
   - `MultiPlayerMediaController.DismissSession` / `ShouldSuppressDismissedSession`: скрытая сессия не возвращается на опросах, сбрасывается при смене трека или новом `Playing`.
   Запустить `py -3 tools/run_tests.py` на текущем `v3.7.4` и подтвердить красные падения.
3. **Реализация в `NativeDynamicIsland.cs`:**
   - `IslandConfigData` + `ConfigManager.Load`: `ignore_browser_video = true` по умолчанию + однократная миграция `ignore_video_v375_applied`.
   - `MultiPlayerMediaController`:
     - убрать `"zunemusic"` и `"music.ui"` из `PureMusicOnlyKeywords`, расширить `DedicatedVideoAppKeywords`;
     - добавить `IsHexAumid`, `ResolveHexAumid` (карта + кэш реестра + окна/процессы) и подключить к `IsBrowserAppId`, `IsDedicatedVideoApp`, `IsDedicatedMusicApp`, `FormatFriendlyAppName`, `CoreAudioBridge.MatchesBrowserFamily`, `CollectCandidatePidsAndExe`;
     - добавить `BrowserMediaFilter.IsLocalVideoSession` и `MultiPlayerMediaController.ShouldDropSessionStatus`;
     - в `QueryAllPlayers`: не воскрешать удалённые сессии из `GetCurrentSession()`, сбрасывать `Closed`/`Stopped`/`Opened`/`Changing` и завершённые процессы на паузе, сразу чистить `_sessionCache`, не копировать `AppId`/`DisplayAppName` в пустой `Artist`, фильтровать локальные видео при `ignoreBrowserVideo == true` после обновления `foundSmtcVideoPlaying`, подавлять отклонённые пользователем сессии;
     - добавить `DismissSession` / `ShouldSuppressDismissedSession` / `ResetDismissedSessions`.
   - `DynamicIslandOverlayForm` и `Program.Main`:
     - добавить `HasActiveMediaSession()` и `ClearCurrentMediaSession()`;
     - добавить «Очистить текущую сессию» (`trash`, `isDestructive: true`) в `ShowPlayerSelectionMenu` (расширив ПКМ-зону на обложку), компактное ПКМ-меню при активной сессии и меню трея;
     - чистый рендер компактного HUD при пустом `Artist` (вертикальное центрирование `Title` без дублирования/hex);
     - в `OpenSettingsDialog -> SettingsSaved` мгновенно удалять `IsVideoPlayback || IsBrowserVideo`.
   - `SettingsForm`: переименовать тумблер в «ИГНОРИРОВАТЬ ВИДЕО (БРАУЗЕР И ФАЙЛЫ)» и добавить ключевые слова в `RouteFilterQuery`.
4. **Сборка и зелёные TDD-тесты:** собрать `v3.7.5` (`--no-push --update-local`), прогнать `py -3 tools/run_tests.py` до 100% pass без ослабления тестов.
5. **Независимое ревью, визуальный рендер UI и Windows Defender:**
   - субагент-ревьюер по `SPEC.md` → исправить все замечания;
   - реальный рендер `SettingsForm` (Tab 1 → «ПЛЕЕР») и проверка влезания новой подписи;
   - `MpCmdRun.exe -Scan -ScanType 3` по всем 4 артефактам (`0` угроз).
6. **Релиз `v3.7.5`:** обновить `PROGRESS.md` и `README.md` (без упоминания и коммита локальных `assets/promo_*.mp4`), запушить в `main`, опубликовать тег `v3.7.5` в **GitHub Releases** и обновить локальное приложение без затирания `config.json`.
