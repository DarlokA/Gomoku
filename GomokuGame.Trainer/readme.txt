GomokuGame Trainer
==================
Консольный тренер нейросети для игры в Гомоку (5 в ряд).

СИНТАКСИС
---------
    GomokuGame.Trainer.exe <команда> ключ:значение ...

    Команды:
        train     — обучение сети
        match     — матч между двумя сетями
        matchlog  — одна партия между двумя сетями с логированием ходов
        cards     — карта запуска обучения (JSON): режимы, плагины, сети

    Аргументы всегда в формате ключ:значение (разделитель — первое двоеточие).
    Ключи регистронезависимы. Аргумент без двоеточия игнорируется с предупреждением
    "!! Аргумент без ключа проигнорирован". При повторе ключа побеждает последнее значение.

    Пути к сетям задаются именем без расширения .json; файлы лежат в
    %Documents%\My Games\GomokuGame\{имя}.json


ОБЩИЕ АРГУМЕНТЫ (работают со всеми командами)
---------------------------------------------
    consolelog:<путь>   Путь к файлу лога консоли. Весь вывод программы дублируется
                        в файл один к одному, как в консоль. Без ключа лог не пишется.
                        Если файл открыть не удалось, сообщение об ошибке выводится
                        в stderr и в лог не попадает.


АРГУМЕНТЫ СЕТИ (только train)
-----------------------------
    topology:<строка>   Топология сети.
                        Синтаксис одной сети: {вход,скрытые...,выход}[подписи](тренер)
                        Подписей выходов должно быть столько же, сколько выходов.
                        Несколько сетей разделяются "->" (каскад пока не поддерживается).
                        По умолчанию: {324,128,64,1}[Grade](Оценка позиции)
                        Требования: ровно одна сеть, вход = 324, выход = 1,
                        имя тренера — "Оценка позиции".
                        При продолжении обучения сохранённая в файле топология должна
                        совпадать с запрошенной, иначе — ошибка.

    seed:N              Seed инициализации весов.
                        По умолчанию 0 = случайный (недетерминированный) seed.
                        При загрузке существующей сети веса берутся из файла.


ОБЩИЕ АРГУМЕНТЫ ОБУЧЕНИЯ (train, все алгоритмы, кроме указанных исключений)
---------------------------------------------------------------------------
    settings:<путь>     JSON-файл настроек обучения плагина (формат TrainingPluginSettings:
                        lr, discount, attackWeight, defenseWeight, epsilon,
                        decayExplicit, decay, decayTargetFraction, seed, games, chunk,
                        topology, saveName, showDemo, warmup, snapshotEvery, population,
                        eliteCount, mutationSigma, gamesPerPair, cycles).
                        Значения из файла — базовые; явные ключи командной строки
                        имеют приоритет. Настройки тренера (не плагина) — algorithm:,
                        correction:, width/height/win — в JSON не входят; выбор алгоритма
                        и коррекции в окне обучения задаёт тренер. Отсутствующий или
                        битый файл — ошибка конфигурации (exit 1).
    width:N / height:N  Размер доски по осям (по умолчанию 9x9; board:N — алиас квадрата)
    win:N               Длина выигрышной линии (по умолчанию 5)
    plugin:<Имя плагина>
                        Плагин обучения = режим обучения A–F (по умолчанию
                        DiscountedWithShaping — режим C). Соответствие букв и
                        имён плагинов — в карте команды cards. Неизвестное имя —
                        ошибка конфигурации (exit 1) со списком загруженных плагинов.
    chunk:N             Число партий в чанке между логами (по умолчанию 500)
                        chunk <= 0 — обучение не запускается, выводится сообщение
    progress:N          Как часто печатать прогресс ТЕКУЩЕЙ СЕССИИ обучения
                        (по умолчанию 0 — печатать только итог чанка).
                        Строка: "  Прогресс обучения: N/M партий
                        (всего с начала обучения сети: T)" — N из M партий
                        этой сессии, T — всего партий с начала обучения сети
                        (прошлые сессии + текущая), без верхней границы.
                        Для genetic не поддерживается (особи обучаются
                        параллельно) — ключ игнорируется с сообщением.
    save:имя            Имя файла сети без .json (по умолчанию network)
                        Сеть сохраняется в папке обучающего плагина:
                        %Documents%\My Games\GomokuGame\[Имя плагина]\{save}.json
                        Основная сеть сохраняется после каждого чанка и по завершении.

    Для gradient-алгоритмов (standard, opponent, league) дополнительно:
    games:N             Число партий; 0 = бесконечно (по умолчанию 10000)
    lr:double           Learning rate (по умолчанию 0.001)
    epsilon:double      Стартовый epsilon для новой сети (по умолчанию 0.3)
                        При продолжении обучения игнорируется: берётся 0.1
                        EpsilonMin всегда 0.1
    decay:double        Коэффициент затухания epsilon (по умолчанию 0.9995)
                        Если ключ не указан и games > 0, decay считается автоматически:
                            decay = (0.1 / epsilon) ^ (1 / (games * decayTarget))
                        При games:0 (бесконечное обучение) авто-расчёт не делается,
                        используется значение 0.9995
    decayTarget:double  Целевая доля партий, за которую epsilon дойдёт до 0.1
                        (по умолчанию 0.85; действует только при авто-расчёте decay)
    correction:Full|Once|Off|All
                        Режим коррекции критического буфера (по умолчанию Full)
    discount:double     Дисконт будущей награды (по умолчанию 0.9)
    attackweight:double Вес атаки α в режиме AttackDefenseShaping (по умолчанию 0.4)
    defenseweight:double
                        Вес защиты β в режиме AttackDefenseShaping (по умолчанию 0.6)
    demo:1|0            Показывать демо-партию после каждого чанка (по умолчанию 1)


РЕЖИМЫ ОБУЧЕНИЯ (plugin)
------------------------
    Режим задаётся плагином обучения (ключ plugin:); буквы A–F — историческое
    обозначение режимов, соответствие букв и имён плагинов отдаёт команда cards.

    A — plugin:LineLengthOnly: reward = длина линии после хода, без учёта
        исхода партии.
    B — plugin:DiscountedOutcome: reward = дисконт от победы. Ходы победителя —
        0.5 + 0.5*gamma^dist, остальные — 0.5.
    C — plugin:DiscountedWithShaping: дисконт + shaping за длину линии.
        По умолчанию.
    D — plugin:AttackDefenseShaping: дисконт + shaping за потенциальную длину
        линии (веса attackweight/defenseweight).
    E — plugin:LocalTactical (LTT): локальная тактическая оценка хода.
    F — plugin:OutcomeCorrection: вознаграждение только за победу. Ходы победителя —
        полный дисконт gamma^dist, остальные — 0. Коррекция e_t = y_t − y1_t
        (y1_t — оценка сети выбранного хода).

    Неизвестное имя плагина — ошибка конфигурации (exit 1) со списком
    загруженных плагинов.


РЕЖИМЫ КОРРЕКЦИИ (correction)
-----------------------------
    FULL — полная коррекция после каждого шага (по умолчанию)
    ONCE — коррекция один раз
    OFF  — коррекция отключена
    ALL  — коррекция всех весов сразу

    Дефолт зависит от алгоритма: standard / league / genetic — FULL,
    opponent (против соперника) — OFF (форс-коррекция не подменяет
    цель режима). Явный ключ correction: переопределяет дефолт.

    Регистр не важен. Неизвестное значение трактуется как Full.


КОМАНДА train algorithm:standard  (алгоритм по умолчанию)
---------------------------------------------------------
Сеть учится на самостоятельной игре (обе стороны — одна и та же сеть).
Принимает все "общие аргументы обучения".

    Пример:
        GomokuGame.Trainer.exe train algorithm:standard width:15 height:15 win:5 games:20000 plugin:LineLengthOnly save:network_a_2

    Пример (режим E, без коррекции):
        GomokuGame.Trainer.exe train algorithm:standard width:9 height:9 win:5 games:20000 plugin:LocalTactical correction:Off save:network_e

    Короткий тестовый прогон с логом в файл:
        GomokuGame.Trainer.exe train algorithm:standard width:15 height:15 win:5 games:10 chunk:2 plugin:LineLengthOnly correction:Full save:network_a_test consolelog:c:\logs\network_a_test.txt


КОМАНДА train algorithm:opponent
--------------------------------
Партии тренируются против соперника-плагина вместо самостоятельной игры сети:
бот (например ThreatBlockBot) или сеть другого плагина (GradeMain-режим).
Обучается только тренируемая сеть; соперник ходы выбирает, но не обучается.
Принимает все "общие аргументы обучения" плюс:

    opponent:<Имя плагина>      Плагин-соперник (из Deploy\Plugins). Без ключа —
                                ошибка конфигурации (exit 1).
    opponentnetwork:<Имя сети>  Сеть внутри плагина-соперника (только для плагинов
                                с сетями). По умолчанию — сеть "default", иначе
                                первая доступная сеть плагина. У плагина-бота
                                (ThreatBlockBot) сетей нет — ключ игнорируется.
    side:X|O                    За какую сторону играет обучаемая сеть
                                (по умолчанию X); соперник играет противоположную.

    Игровые настройки соперника (например, вес обороны бота) читаются из его
    ...\GomokuGame\[Плагин]\settings.json при создании соперника. В UI окна
    обучения они редактируются панелью «Настройки соперника (игра)».

    Пример (против бота, обучаемая сеть за X):
        GomokuGame.Trainer.exe train algorithm:opponent width:9 height:9 win:5 games:20000 opponent:ThreatBlockBot side:X save:network_vs_bot

    Пример (против сети другого плагина, обучаемая сеть за O):
        GomokuGame.Trainer.exe train algorithm:opponent width:9 height:9 win:5 games:20000 opponent:DiscountedOutcome opponentnetwork:default side:O save:network_vs_net


КОМАНДА train algorithm:league
------------------------------
Игра с замороженным противником — снимок сети, обновляемый каждые
snapshotEvery партий. Learner чередует игру за X и за O против снимка.
Принимает все "общие аргументы обучения" плюс:

    warmup:N            Число партий прогрева (обычный self-play) НА ВСЮ
                        СЕССИЮ обучения, а не на каждый чанк (по умолчанию 500).
                        Прогрев расходуется по чанкам: при warmup >= chunk
                        первые чанки — чистый self-play, лига включается,
                        когда прогрев выбран. Если warmup >= games, лига не
                        включится вообще (вся сессия — self-play).
                        При продолжении обучения сессия новая — warmup
                        считается заново.
    snapshotEvery:N     Как часто брать новый снапшот соперника, в партиях
                        (по умолчанию 100). Минимум фактически 1: за один
                        снимок играется по половине партий за X и за O
                        (ceil/floor от snapshotEvery/2, не меньше 1 каждой
                        стороной).

    Пример:
        GomokuGame.Trainer.exe train algorithm:league width:9 height:9 win:5 games:50000 warmup:1000 snapshotEvery:200 save:network_league


КОМАНДА train algorithm:genetic
-------------------------------
Эволюция популяции сетей: обучение -> турнир all-vs-all -> отбор лучших ->
мутация потомков. Лучшая особь каждого цикла сохраняется в {save}.json.

    width:N / height:N  Размер доски по осям (по умолчанию 9x9; board:N — алиас квадрата)
    win:N               Длина выигрышной линии (по умолчанию 5)
    chunk:N             Число партий обучения на особь за цикл (по умолчанию 500)
    plugin:<Имя плагина>
                        Режим обучения (по умолчанию DiscountedWithShaping — режим C)
    population:N        Размер популяции (по умолчанию — число ядер процессора)
    eliteCount:N        Сколько лучших особей переживает цикл без мутации
                        (по умолчанию population/2, минимум 1)
    mutationSigma:double  Сила мутации весов (по умолчанию 0.05)
                        Шум затухает по слоям вдвое: 1.0, 0.5, 0.25, 0.125...
                        с нижним пределом 1/16 от sigma. Смещения не мутируют.
    gamesPerPair:N      Число партий в турнирном матче пары (по умолчанию 100)
                        Турнир all-vs-all: каждая пара играет gamesPerPair партий,
                        где первый — за X, второй — за O, плюс обратная пара.
    cycles:N            Число полных циклов эволюции; 0 = бесконечно, стоп по Ctrl+C
                        (по умолчанию 0)
    save:имя            Имя файла сети (по умолчанию network); сохраняется
                        в папке обучающего плагина: ...\GomokuGame\[Имя плагина]\{save}.json
    seed:N              Seed инициализации популяции (по умолчанию 0 = случайный).
                        Мутации детерминированы: одинаковый seed даёт одинаковый
                        набор особей и шума.
    topology:<строка>   Топология всех сетей популяции. Работает как и для
                        остальных алгоритмов; при продолжении обучения сохранённая
                        топология должна совпадать с запрошенной.

    Если файл [Имя плагина]\{save}.json существует, популяция выращивается из него
    (элита — чистые клоны, остальные — мутанты). Иначе база создаётся с нуля
    по seed/topology.

    Параметры lr, epsilon, decay, decayTarget, correction, demo для genetic
    не используются: особи обучаются со значениями AiPlayer по умолчанию
    (lr 0.01, epsilon 0.3 -> min 0.02, decay 0.995, correction Full).

    Пример (короткий прогон, 3 цикла):
        GomokuGame.Trainer.exe train algorithm:genetic width:9 height:9 win:5 chunk:50 population:4 eliteCount:2 mutationSigma:0.05 gamesPerPair:20 cycles:3 save:test_sigma

    Пример (нестандартная топология):
        GomokuGame.Trainer.exe train algorithm:genetic width:9 height:9 win:5 cycles:5 "topology:{324,64,1}[Grade](Оценка позиции)" save:network_genetic

    Пример (длинный прогон без ограничения циклов):
        GomokuGame.Trainer.exe train algorithm:genetic width:9 height:9 win:5 population:8 eliteCount:4 mutationSigma:0.03 gamesPerPair:100 save:network_genetic


КОМАНДА cards
-------------
Карта того, чем можно запустить обучение — JSON в stdout. Нужна внешним
агентам (например LocalTrainAgent), которые собирают командную строку
тренера по-человечески: пользователь говорит «режим A» или «против бота»,
а тренеру нужны plugin:<Имя> и opponent:<Имя>.

    Поля:
        modes[]          режимы обучения: letter (A–F), plugin, canTrain,
                         hasNetworks, networks[], defaultNetwork
        opponents[]      плагины-соперники: plugin, isBot, networks[],
                         defaultNetwork
        networks[]       сохранённые сети в корне хранилища (save:-файлы)
        algorithms[]     доступные алгоритмы
        trainerPath      путь к GomokuGame.Trainer.exe (или null)
        networksDirectory  хранилище сетей (Документы\My Games\GomokuGame)
        pluginsDirectory   папка плагинов (Deploy\Plugins)

    Источник имён — реальные DLL из Deploy\Plugins, поэтому карта не
    устаревает при добавлении плагина.

    Пример:
        GomokuGame.Trainer.exe cards


КОМАНДА match
-------------
Матч между двумя сетями, партии распределяются по потокам (по числу ядер CPU).

    width:N / height:N  Размер доски по осям (по умолчанию 9x9; board:N — алиас квадрата)
    win:N               Длина выигрышной линии (по умолчанию 5)
    games:N             Число партий матча (по умолчанию 1000).
                        Должно быть больше нуля: games:0 — ошибка конфигурации
                        (код выхода 1). Бесконечного режима у match нет.
    x:имя|random        Сеть за X (по умолчанию network)
    o:имя|random        Сеть за O (по умолчанию network)

    Пример:
        GomokuGame.Trainer.exe match width:9 height:9 win:5 games:500 x:network_a o:network_b

    Выводится: счёт X/O/ничьи, win rate, число ходов (avg), время.


КОМАНДА matchlog
----------------
Одна партия между двумя сетями с записью ходов (доска в лог после каждого хода).

    width:N / height:N  Размер доски по осям (по умолчанию 15x15 для матчей, не 9!; board:N — алиас квадрата)
    win:N               Длина выигрышной линии (по умолчанию 5)
    x:имя|random        Сеть за X (по умолчанию network)
    o:имя|random        Сеть за O (по умолчанию network)
    epsilon:double      Epsilon для обеих сетей в этой партии (по умолчанию 0.0,
                        т.е. детерминированная игра)
    log:<путь>          Файл для записи лога; без ключа лог идёт в консоль

    Пример:
        GomokuGame.Trainer.exe matchlog width:9 height:9 win:5 x:network_a o:network_b epsilon:0 log:match1.txt


ПОВЕДЕНИЕ ПРИ ЗАГРУЗКЕ СЕТЕЙ (x:random / o:random и train)
----------------------------------------------------------
    В match/matchlog (Program.LoadOrRandom):
        - имя "random" (регистр не важен) → свежая сеть, Epsilon = 1.0,
          ротационная оценка (TTA) отключена;
        - файл не найден → предупреждение "!! File not found: <путь>, using random"
          и тоже свежая сеть с Epsilon = 1.0;
        - существующий файл загружается с Epsilon = 0.4, TTA отключена.

    В train:
        - файл сети ищется в папке обучающего плагина:
          ...\GomokuGame\[Имя плагина]\{save}.json;
        - если файл существует, обучение продолжается с него:
          статистика (партии, победы, ничьи, missed wins, loss history,
          критический буфер) восстанавливается, Epsilon = 0.1;
        - иначе создаётся новая сеть с seed и topology (или значениями по умолчанию);
        - если сеть того же имени найдена в КОРНЕ хранилища (legacy до разделения
          по плагинам), выводится предупреждение — автопродолжения нет, файл
          можно перенести в папку плагина вручную.


СОХРАНЕНИЕ И ЧЕКПОИНТЫ
----------------------
    %Documents%\My Games\GomokuGame\
        [Имя плагина]\{save}.json         основная сеть (в папке обучающего
                                 плагина): веса, топология, статистика,
                                 recent loss history, критический буфер
        [Имя плагина]\{save}_ep{партии}.json
                                 чекпоинт-снимок каждые 25 000 партий сессии
        settings.json            настройки UI-приложения (общие с клиентом)
        pattern_logs\pattern_log_{save}_{старт}.csv
                                 CSV со статистикой по чанкам (в корне)
        pattern_logs\genetic_log_{save}.csv
                                 CSV генетического обучения по циклам (в корне)

    Сети тренера лежат в папках плагинов — там же они доступны игре и матчам
    как сети плагина. Сети в корне хранилища — legacy (match/matchlog грузят
    их по имени; train в корень больше не пишет).

    Снимок пишется атомарно: сначала во временный .tmp, затем File.Move
    с перезаписью. Ошибка снимка не прерывает обучение.
    Основная сеть сохраняется после каждого чанка и при завершении.


ВЫВОД ВО ВРЕМЯ ОБУЧЕНИЯ
-----------------------
    Каждый чанк печатает строку:
        Done | X O Draw | Loss (дельта) | Eps | Missed | Time | PerParty time | PerParty movies
    Затем:
        CriticalBufferSize (дельта) | CriticalSamplesLearnedCount (дельта) |
        AverageAttemptsToLearn
    Затем — значения PatternProbe и строка в CSV.

    Предупреждение о плато: если средний loss за последние 20 чанков отличается
    от предыдущих 20 меньше чем на 0.001, печатается "[Возможное плато loss ...]".
    Решение останавливаться — за пользователем.

    После завершения (не в бесконечном режиме) — блок "=== FINAL (эта сессия) ===".


ПРЕРЫВАНИЕ (Ctrl+C)
-------------------
    Ctrl+C не убивает процесс сразу: текущее состояние сети сохраняется в
    {save}.json, выводится "=== Ctrl+C — сохраняем текущее состояние и выходим ===",
    после чего процесс завершается. При ошибке сохранения печатается
    "Внимание: последнее состояние НЕ сохранено."


КОДИРОВКИ И ПЕРЕНАПРАВЛЕНИЕ ВЫВОДА
----------------------------------
    Если stdout или stderr перенаправлены (запуск из WPF-UI), тренер принудительно
    включает UTF-8, иначе .NET использует OEM-кодировку (CP866) и русский текст
    в UI превращается в "кракозябры". Интерактивная консоль работает нативно.

    Коды выхода:
        0 — нормальное завершение;
        1 — ошибка конфигурации: FormatException (некорректная топология,
            испорченный файл сети) или match с games <= 0. Сообщение
            выводится в stderr ("Ошибка конфигурации обучения: ..." для
            train, "Ошибка матча: ..." для match/matchlog).


СВОДНАЯ ТАБЛИЦА ДЕФОЛТОВ
------------------------
    Параметр        standard/opponent  league  match   matchlog  genetic
    width           9             9       9       15        9
    height          9             9       9       15        9
    win             5             5       5       5         5
    progress        0             0       —       —         (не поддерживается)
    games           10000 (0=∞)   10000   1000    —         —
    lr              0.001         0.001   —       —         (0.01 из AiPlayer)
    epsilon         0.3 (прод. 0.1) 0.3    —       0.0       (0.3 из AiPlayer)
    decay           0.9995 / авто 0.9995  —       —         (0.995 из AiPlayer)
    decayTarget     0.85          0.85    —       —         —
    plugin          DiscountedWithShaping (C) для всех обучающих алгоритмов; в match/matchlog не используется
    correction      Full / Off    Full    —       —         (Full из AiPlayer)
    chunk           500           500     —       —         500
    save            network       network —       —         network
    demo            1             1       —       —         —
    seed            0 (случайный) 0       —       —         0 (случайный)
    warmup          —             500     —       —         —
    snapshotEvery   —             100     —       —         —
    population      —             —       —       —         ядра CPU
    eliteCount      —             —       —       —         population/2
    mutationSigma   —             —       —       —         0.05
    gamesPerPair    —             —       —       —         100
    cycles          —             —       —       —         0 (∞)
    x / o           —             —       network network   —


ПРИМЕРЫ
-------
    Обучение на доске 15, режим A, 20 000 партий:
        GomokuGame.Trainer.exe train algorithm:standard width:15 height:15 win:5 games:20000 plugin:LineLengthOnly save:network_a_2

    Обучение в лиге:
        GomokuGame.Trainer.exe train algorithm:league width:9 height:9 win:5 games:50000 warmup:1000 snapshotEvery:200 save:network_league

    Обучение против бота-плагина:
        GomokuGame.Trainer.exe train algorithm:opponent width:9 height:9 win:5 games:20000 opponent:ThreatBlockBot side:X save:network_vs_bot

    Матч двух сетей:
        GomokuGame.Trainer.exe match width:9 height:9 win:5 games:500 x:network_a o:network_b

    Матч сети против случайного игрока:
        GomokuGame.Trainer.exe match width:9 height:9 win:5 games:200 x:network_a o:random

    Одна партия с логом:
        GomokuGame.Trainer.exe matchlog width:9 height:9 win:5 x:network_a o:network_b epsilon:0 log:match1.txt

    Обучение с зеркалированием консоли в файл:
        GomokuGame.Trainer.exe train algorithm:standard width:9 height:9 win:5 games:1000 save:test consolelog:test_log.txt
