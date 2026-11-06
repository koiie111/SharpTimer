# B4 — Panorama внутри SharpTimer

Ресурсы изолированного тестового аддона — addon/panorama; contract.json и
HudContract.cs генерируются одним tools/generate-hud.py. 10 read-only строк,
кнопки/переменные/classes/layout paths закреплены manifest. Таблица не запускает
реплей по номеру строки: выбор all/weekly/PB/recent использует B2 server selection,
реальные run/replay IDs остаются в серверном catalog/queue, не в Label.
Все действия имеют chat/console alternatives; универсальная команда
!bhopmenu <button_id> вызывает тот же проверенный server action handler. !bhopchat сохраняет резервное меню.

Опция BHOP_PANORAMA_ENABLED=true включает собственные HUD/!bhop внутри того же
плагина; default false до client acceptance. Она не меняет ranked admission.
BHOP_RANKED_ACCEPTED и реальная revision остаются закрыты. Без опции работает
прежний HUD; !bhop сообщает командные альтернативы. Включение не выполнялось.
Сборка 0.4.2+4ill.b4, runtime/physics/replay-format/dependency pins не менялись.

Presenter использует timer ticks и B1 reader, один as_of для all/week/self.
Динамика <=10Hz, diff + ограниченная redelivery snapshot раз в 5s, bounded
Dispatcher: 128 keys/viewer, 40 ops/viewer/frame, 256 global, 64KiB global,
8KiB/viewer, cleanup reserve=3. Чтения <=1/viewer и <=64 одновременно,
все native setters/capture только из game callbacks, после await — bhopMain.
Slot/Steam/connection generation/timer/map + request epoch и layout readiness
защищают от stale writes. Target switch/freecam сбрасывают данные.

NativeSurface/Dispatcher адаптированы из koiie111/4illDrops
255a21761606de58dd9b8cf0270ea545864a6ec7, исходный Events pin
2f7349eddcf9a7f3f95208f95bbe186e9986b816. Заимствована только transport-механика,
не Drops/Events plugin. Capture coexistence — скан чужих native layouts и отказ
от открытия поверх capture; при чужом захвате BHOP закрывает только своё меню.
Cleanup: close/repeat/death/team/disconnect/unload/map/round/rebuild. Новая
сессия сначала явно очищает menu/capture/toast для reused slot. При native
send failure после 3 попыток owned layouts пересоздаются. Общего арбитра в
закреплённых исходниках нет. Фактическая координация остаётся pending live.

Finish lease — ровно 6s от измеренного финиша; run ID guard, следующий старт
сбрасывает toast. Previous PB читается с as_of=finished_at−1ms, места — после
commit из B1; ошибки/queued/committed не продлевают lease. Доставка результата
не зависит от показа toast и не теряется при disconnect.
Preferences — прежняя B2 JSON persistence по SteamID: additive defaults
Size=normal, Speed/Records=true; скрытие HUD/keys/players сохранено. Whitelist
small/normal/large, никаких URL/произвольных CSS. Очередь сохранения не объявляется
MySQL commit; отказ storage виден через штатную health/worker диагностику.

## Воспроизведение offline

1. dotnet restore src/SharpTimer.csproj --locked-mode
2. dotnet build src/SharpTimer.csproj -c Release --no-restore
3. dotnet restore tests/panorama/Panorama.csproj --locked-mode
4. dotnet run --project tests/panorama/Panorama.csproj -c Release --no-restore
5. python -X utf8 tools/generate-hud.py
6. python <cs2-panorama-hud>/scripts/validate.py addon
7. python <cs2-panorama-hud>/scripts/preview.py addon/panorama/layout/custom_game/bhop_menu.xml 10
8. python -X utf8 tools/build-hud.py --cs2 <CS2 install> --stage <NEW external directory>
9. python -X utf8 tools/check-hud.py

Build script создаёт только новый внешний staging, копирует runtime inputs,
компилирует точный source set и собирает inline VPK v1 с CRC/readback. Никаких
выкладок, gameinfo изменения установленной игры, запуска CS2 или Workshop.
addon/dist/build.json связывает source SHA, compiled SHA и VPK; пять ресурсов,
включая минимальный probe (одна строка/кнопка) для будущего delivery smoke test.
Для раннего smoke: BHOP_PANORAMA_PROBE=true вместе с opt-in выбирает
bhop_probe вместо большого menu; !bhop открывает одну строку и кнопку close
через тот же NativeSurface/click/capture/cleanup handler. Постоянный HUD в этом
режиме не раскрывается. Probe не включался; server load/client checks pending.
Не помещать staging core VPK/bin/gameinfo, preview, manifest или server secrets
в addon package. В dist — только пять compiled entries. Test VPK — не published
Workshop artifact и не доказательство mount обычным retail клиентом.

Pinned panorama-hud-preview 9fa28b3f7acf92c1aafa14d579d6d300fe71a767:
python panorama_preview.py addon/panorama/layout/custom_game/bhop_menu.xml
  --states addon/preview-states/menu.json --populate 0
  --css addon/preview-states/preview-only.css --png --size 1280x960 --out <external>
Повторить для hud.json/toast.json и 1920x1080. preview-only.css исправляет
browser viewport/масштаб для приближения ui-scale; в VPK её нет. Populate=0
обязателен: стандартный populate автоматически раскрывает hidden pool.
Geometry gate: tools/check-hud-preview.py --browser <chrome.exe> --evidence <dir>,
где preview-final-4x3 и preview-final-16x9 — выходы. Реальные ui-scale, font,
клики, capture и delivery подтверждаются только клиентами.

## Отдельное ревью B4, 06.11.2026

Локально исправлены spectator target slot/Steam/timer reuse, выбранные вкладка/
период/настройки, toolbar рекордов, пустые строки и подписи. Кнопки по-прежнему
используют прежние server actions и command alternatives из manifest. Постоянный
HUD и toast уменьшены после просмотра реальных CS2 stills и замечания владельца:
normal 360×101, large 432×123 (с keys 432×143); toast 400×80 в browser 1280×960.
Значения зависят от font/ui-scale и не являются native measurement. На 4:3 остаётся
пересечение с раскрытым чатом и ближайшей лестницей; окончательная компоновка в
BHOP movement/landing и читаемость small pending live. Это не launch acceptance.

49 lifecycle + 22 fixture assertions; 40 final preview states / 540 assertions,
сравнение с 28 original pages. `tools/review-hud-preview.cjs --evidence <review>
--before <original-b4>` использует Playwright (`NODE_PATH` к установленному пакету)
и точный viewport 1280×960/1920×1080, сохраняет PNG и geometry.json. Сначала получить
HTML pinned preview командами выше, без необходимости его `--png`. Это устраняет
расхождение высоты viewport у CLI headless screenshot на этом Windows.
Fixture menu экспортируется actual harness (tests/panorama/README.md).
Полный визуальный разбор, provenance, до/после и pending — website
plans/bhop/panorama/REVIEW-UX.md и reviews/B4.md; логи b4-review рядом с прежними b4.
