# Русская версия и собственные значки BHOP

Поручение владельца после B5: установка отдельного LinuxGSM #12, русские сообщения,
отдельный Workshop-аддон через Steam владельца и удаление прежнего dev-стенда после переноса.
Публичный запуск и ranked не объявляются принятыми автоматически.

lang/ru.json содержит все 156 ключей исходного словаря с прежними параметрами.
lang/en.json использует тот же русский текст как fallback для сервера сообщества.
Статусы/UUID/причины сохраняются для серверной диагностики; обычный чат получает
русское объяснение без raw IDs/epoch/ошибок хранилища. Команды и машинные состояния прежние.

11 оригинальных PNG с настоящим alpha созданы built-in image_gen и включены
в addon/materials/bhop/ranks вместе с vtex/provenance. Текстуры ограничены 256px
при компиляции; исходные изображения сохранены без изменения. Чужие rank icons не нужны.
Промпт основы: original compact esports BHOP badge, graphite angular shield,
leaping hare, forward chevrons, no weapons/text/numbers, actual transparent background.
Варианты: bronze/silver/gold/platinum/diamond/master/legend/royalty/god/champion;
для каждого сохраняются силуэт щита и заяц, меняются материал и степень оформления.

Значок показывается в «Мой прогресс». Это косметическое звание карты/стиля
по общему месту и прежним percentile bands 100/85/70/55/40/25/10/3/1; первое
место — Чемпион, отсутствие результата — Без звания. Отсутствие данных скрывает
блок. Это не новый рейтинг очков: формула, MySQL journal, admission и сортировка
не изменены. Постоянный HUD/тост, их геометрия, lease и capture остались прежними.

Проверки: production/ruleset/gameplay builds, Panorama lifecycle, skill validator,
reproducible generator, compiled source/image associations и VPK CRC/readback.
Новые native delivery/клики/иконки и кириллица всё равно проверяются на обычном клиенте.
