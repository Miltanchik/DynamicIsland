## Правило работы и автоматической публикации Dynamic Island (`Miltanchik/DynamicIsland`)

Следуй рабочему протоколу в `AGENTS.md` (память в `SPEC.md`/`PLAN.md`/`PROGRESS.md`, TDD — сначала красные автотесты в `tests/DynamicIslandTests.cs` без их ослабления после написания кода, независимое ревью субагентом, визуальная проверка UI и проверка Windows Defender).

Git-репозиторий (`https://github.com/Miltanchik/DynamicIsland.git`) содержит исходники, установщик и папку `release/`.
После каждого завершённого изменения в приложении необходимо выполнять полный релизный пайплайн (через `py -3 tools/publish_release.py patch --changelog-file <utf8_notes> --update-local`), не ломая систему автообновления:

### Обязательная цепочка при каждом обновлении:
1. **Сборка релиза и обновление `release/` + `version.json`:**
   - Собрать чистые x64-бинарники с манифестом `app.manifest` (`DynamicIslandWin.exe`, `DynamicIslandWin_Setup.exe`, `DinamicIsland-Setup.exe`, `DynamicIslandWin_Portable.zip`), синхронизировать `release/version.json` и `release/SHA256SUMS.txt`.
   - Правило версий: после `x.y.9` переходить на `x.(y+1).0` (не использовать двузначные патчи `.10`, `.11`).
2. **Обновление `README.md`:**
   - Актуализировать номер версии, ссылки на скачивание последнего GitHub Release и блок **«Последнее обновление»** (`<!-- LATEST_UPDATE_START --> ... <!-- LATEST_UPDATE_END -->`) с понятным описанием сути последнего изменения.
   - Удалять устаревшие описания вырезанных функций.
3. **Проверка безопасности, коммит и пуш в `main`:**
   - Убедиться, что нет секретов (`.env`, токенов, ключей) и временных папок (`node_modules`, `__pycache__`, `rust/target`).
   - Закоммитить изменения и отправить в `origin/main` (при отклонении выполнить `git pull --rebase`; никогда не использовать `git push --force` для `main`).
4. **Создание тега и публикация в GitHub Releases:**
   - Создать и запушить git-тег `vX.Y.Z` и опубликовать официальный релиз в разделе **GitHub Releases** с Release Notes и вложениями (`DynamicIslandWin_Setup.exe`, `DynamicIslandWin_Portable.zip`, `DynamicIslandWin.exe`, `DinamicIsland-Setup.exe`, `SHA256SUMS.txt`, `version.json`).
5. **Локальное обновление установленной версии на устройстве:**
   - Корректно остановить запущенный процесс `DynamicIslandWin.exe`, скопировать свежий бинарник в `%LOCALAPPDATA%\Programs\DynamicIslandWin\DynamicIslandWin.exe` **без затирания** `%APPDATA%\DynamicIslandWin\config.json` и запустить обновлённую версию.
6. **Отчёт:** в конце ответа указать хэш коммита в `main`, ссылку на опубликованный GitHub Release и подтверждение локального обновления.
