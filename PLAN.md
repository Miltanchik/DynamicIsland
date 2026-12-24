# PLAN.md — План реализации v4.0.1

1. **Память и TDD (RED):** обновить `SPEC.md`, `PLAN.md`, `PROGRESS.md`, добавить красные автотесты `v4.0.1` в `tests/DynamicIslandTests.cs` (конфиг, `PlayerFavoriteEngine` хелперы, `NotificationInterceptorService`, `QuickCalcEngine`, `ShutdownTimerService`).
2. **Бэкенд-модули и багфикс лайков (`NativeDynamicIsland.cs`):**
   - Config-поля `v4.0.1` в `IslandConfigData` + миграция/дефолты в `ConfigManager.Load`.
   - Багфикс фоновой синхронизации лайков в `PlayerFavoriteEngine` + `MultiPlayerMediaController` (non-layered DWM thumbnail хост, read-only `accHitTest` AX wake, pre-toggle DOM wake, `ExtractArtistTokens`, `ShouldBackoffDeferredDom`, Chromium launch flags, проходы `+250/+600/+900 мс`).
   - Новые автономные классы: `NotificationInterceptorService`, `QuickCalcEngine`, `ShutdownTimerService`, а также диалоги `NotificationWhitelistDialogForm` и `QuickCalcPopupForm`.
3. **Интеграция UI (`DynamicIslandOverlayForm` и `SettingsForm`):**
   - Интерактивная 3–4с пилюля уведомлений (иконка, заголовок, превью, полоса таймера, ЛКМ открыть окно, ПКМ/`×`/свайп смахнуть, подавление hover-expand/Ghost/fullscreen).
   - 4-я мини-вкладка `Кальк` на Page 2 + live-попап ввода + пункт `Калькулятор и конвертер (=)` в контекстном меню.
   - Pomodoro автоциклы (Фокус ⇄ Отдых) + лёгкий векторный контур прогресса вокруг `capsulePath` + ПКМ-меню таймера.
   - Таймер выключения ПК (30м/1ч/2ч/своё время/после загрузки + 60с предупреждение + Отмена) на кнопке `_rcExpandedWatchdogBtn`, в компактном меню и трее.
   - Плавные жирные часы по центру в простое (`_clockCenterFactor` + `_fontClockIdleBold`).
   - `SettingsForm`: Tab 1 SubMode 0 (`ТАЙМЕР`), SubMode 3 (`ПОЛКИ`), новый SubMode 4 (`УВЕД.`), шестерёнка на `LIVE УВЕДОМЛЕНИЯ`, `RouteFilterQuery`.
4. **Локальная сборка `v4.0.1` (БЕЗ ПУША!), тесты, ревью, визуальный рендер UI и Defender:**
   - Собрать `v4.0.1` (`--no-push --skip-readme`), довести автотесты до 100% PASS.
   - Провести 2 параллельных независимых ревью субагентами и исправить все замечания.
   - Отрендерить и визуально проверить PNG всех новых/обновлённых экранов UI (`SettingsForm` `ТАЙМЕР`/`ПОЛКИ`/`УВЕД.`, `NotificationWhitelistDialogForm`, `QuickCalcPopupForm`).
   - Проверить все 4 артефакта Windows Defender (0 угроз) и обновить локальное приложение (`--update-local`, `config.json` сохранён).
5. **Публикация в GitHub (`README.md`, commit, push, GitHub Release `v4.0.1`) — строго после одобрения пользователя.**
