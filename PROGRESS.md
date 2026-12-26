# PROGRESS.md — Журнал прогресса Dynamic Island

## Текущая задача: v4.0.3 — Исправление нативного падения 0xc0000374 в WinRT SMTC (утечка подписок, ReferenceImpl<MediaPlaybackType>, WaitWinRt и SHCore-потоки) (Этап 3: публикация релиза)
- Базовый коммит: `3eac49c` (`v4.0.2`, опубликован в GitHub Releases).

### Статус шагов
- [x] Диагностика дампа `DynamicIslandWin.exe.23404.dmp` (`0xc0000374 STATUS_HEAP_CORRUPTION`, `heap_failure_block_not_busy` на `FinalizerThread` → `RCW::ReleaseAllInterfaces` → `Windows_Media_MediaControl!ReferenceImpl<MediaPlaybackType>::Release`, 10 висячих `SHCore!CreateRandomAccessStreamOverStream` потоков).
- [x] Фикс WinRT/SMTC жизненного цикла в `NativeDynamicIsland.cs`: хранение делегатов и явная отписка `UnwireSessionEvents`/`UnwireAllSmtcSessions` вне `_smtcLock`, удаление пустой подписки `TimelinePropertiesChanged`, кэширование списка сессий (`ShouldRefreshSmtcSessionList`, пересборка по событиям или раз в 10с), исключение `PlaybackType` для pure-music плееров и однократное чтение `ApplyPlaybackTypeValue` для браузеров/видео, потокобезопасный `WaitWinRt` с `info.Close()`, сериализация `OpenReadAsync` и `reader.DetachStream()` в загрузчике обложек.
- [x] Автотесты (`307 passed, 0 failed`), Windows Defender (`0 threats`), локальная сборка `v4.0.3.0` установлена на ПК без затирания `config.json`.
- [x] Релиз v4.0.3: обновлены `README.md`, `release/version.json`, `SHA256SUMS.txt`, выполнен коммит и пуш в `main`, опубликован релиз `v4.0.3` в GitHub Releases.
