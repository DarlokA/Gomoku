using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.Models;
using GomokuGame.Services;
using System.Diagnostics;
using static GomokuGame.AI.AiPlayer;
using static GomokuGame.Trainer.PathHelper;
using static GomokuGame.Trainer.TopologyPrinter;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Оркестратор обучения — выносит логику запуска и управления сессиями из Program.cs.
    /// </summary>
    internal static class TrainingOrchestrator
    {
        // ============ ОБУЧЕНИЕ (перенесено из Program.cs) ============

        private static readonly object SaveLock = new object();

        /// <summary>
        /// Диспетчер обучения — выбирает алгоритм и запускает соответствующий метод.
        /// </summary>
        public static void RunTraining(TrainingArguments arguments)
        {
            // Топология по умолчанию может принадлежать плагину (например, Q-сеть
            // плагина G): если ключ topology: не задан — берём её из дескриптора.
            if (!arguments.TopologyExplicit)
            {
                var descriptor = PluginLoader.FindPlugin(arguments.Plugin);
                if (descriptor?.DefaultTopology != null)
                    arguments.Topology = descriptor.DefaultTopology;
            }

            SingleNetworkFactory.ValidateTopology(arguments.Topology);

            PrintRequestedTopology(arguments.Topology);

            switch (arguments.Algorithm.ToLowerInvariant())
            {
                case "genetic":
                    RunGeneticTraining(arguments);
                    break;

                case "league":
                    RunLeagueTraining(arguments);
                    break;

                case "opponent":
                    RunOpponentTraining(arguments);
                    break;

                default:
                    RunStandardTraining(arguments);
                    break;
            }
        }

        /// <summary>
        /// Запускает стандартное обучение (gradient descent).
        /// </summary>
        private static void RunStandardTraining(TrainingArguments arguments)
        {
            RunGradientTraining(arguments, TrainingExecutors.TrainStandardChunk);
        }

        /// <summary>
        /// Запускает градиентное обучение (gradient descent).
        /// </summary>
        /// <param name="arguments">Аргументы обучения.</param>
        /// <param name="trainChunk">Выполнитель чанка обучения.</param>
        /// <param name="demoOpponent">
        /// Соперник для демо-партий (алгоритм opponent): демо играется против
        /// настоящего соперника, а не self-play. Null — демо в режиме
        /// self-play (клон сети).
        /// </param>
        public static void RunGradientTraining(
            TrainingArguments arguments,
            Func<AiPlayer, TrainingChunkOptions, TrainingStats> trainChunk,
            IGameParticipant? demoOpponent = null)
        {
            GradientTrainingArguments options = arguments.Gradient;

            int boardWidth = arguments.Game.BoardWidth;
            int boardHeight = arguments.Game.BoardHeight;
            int winLength = arguments.Game.WinLength;

            int games = options.Games;
            bool infinite = games <= 0;

            double lr = options.LearningRate;
            double epsilon = options.Epsilon;

            double decayTargetFraction = options.DecayTargetFraction;
            bool decayExplicit = options.DecayExplicit;
            double decay = options.Decay;

            string saveName = arguments.SaveName;
            bool showDemo = options.ShowDemo;
            string algorithm = arguments.Algorithm;
            int chunk = arguments.Chunk;
            int progressEvery = arguments.ProgressEvery;
            
            if (chunk <= 0)
            {
                Console.WriteLine("Размер чанка должен быть больше нуля.");
                return;
            }

            int warmupGames = options.League.WarmupGames;
            int snapshotEvery = options.League.SnapshotEvery;

            bool leagueMode = algorithm.Equals(
                "league",
                StringComparison.OrdinalIgnoreCase);

            // Сеть тренера хранится в папке обучающего плагина:
            // ...\GomokuGame\[Плагин]\{save}.json — там же она доступна
            // игре и матчу как сеть плагина.
            string savePath = GetSavePath(arguments.Plugin, saveName);
            bool continuing = File.Exists(savePath);

            // Legacy: сети, сохранённые в корень хранилища до разделения по
            // плагинам, автоматически НЕ продолжаются — только предупреждаем,
            // чтобы пользователь мог перенести файл вручную.
            if (!continuing)
            {
                string legacyPath = GetSavePath(saveName);
                if (File.Exists(legacyPath))
                    Console.WriteLine(
                        $"!! Найдена старая сеть в корне хранилища: {legacyPath}\n" +
                        $"   Обучение пойдёт с новой сети в {savePath}.\n" +
                        $"   Чтобы перенести прогресс, переместите файл в папку плагина.");
            }

            if (!decayExplicit && !infinite && games > 0)
            {
                const double epsilonFloor = 0.1;
                long targetGames = Math.Max(1, (long)(games * decayTargetFraction));
                decay = Math.Pow(epsilonFloor / epsilon, 1.0 / targetGames);
            }

            var ai = continuing
                        ? AiPlayer.LoadOrCreate(savePath, arguments.Seed, arguments.Topology)
                        : AiPlayer.CreateFresh(arguments.Seed, arguments.Topology);

            const int SnapshotInterval = 25_000;
            const int PlateauWindowChunks = 20;
            const double PlateauThreshold = 0.001;

            bool plateauNoted = false;

            long gamesDoneBeforeThisSession = ai.TotalGamesPlayed;
            long totalXWins = ai.TotalXWins;
            long totalOWins = ai.TotalOWins;
            long totalDraws = ai.TotalDraws;
            long totalMovies = ai.TotalMoves;
            long totalMissedWins = ai.TotalMissedWins;
            long lastSnapshotAt = gamesDoneBeforeThisSession;

            int sessionXWins = 0, sessionOWins = 0, sessionDraws = 0, sessionTotalMovies = 0, sessionMissedWins = 0;

            Console.Title = $"Gomoku Trainer — {saveName} ({algorithm}) — {boardWidth}x{boardHeight} win{winLength}";

            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                Console.WriteLine("\n=== Ctrl+C — сохраняем текущее состояние и выходим ===");
                lock (SaveLock)
                {
                    try
                    {
                        ai.Save();
                        Console.WriteLine($"Saved to: {ai.NetworkPath}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"ОШИБКА при сохранении: {ex.Message}");
                        Console.WriteLine("Внимание: последнее состояние НЕ сохранено.");
                    }
                }
                Program.LogShutdown();
                Environment.Exit(0);
            };

            ai.LearningRate = lr;
            ai.Epsilon = continuing ? 0.1 : epsilon;
            ai.EpsilonMin = 0.1;
            ai.EpsilonDecay = decay;
            ai.NetworkPath = savePath;

            if (continuing)
                Console.WriteLine($"Продолжаем обучение с Epsilon = {ai.Epsilon} (сеть загружена из {savePath})");
            else
                Console.WriteLine($"Новая сеть, старт с Epsilon = {epsilon} (min 0.1, decay {decay})");

            if (gamesDoneBeforeThisSession > 0)
            {
                Console.WriteLine($"Восстановлена статистика: {gamesDoneBeforeThisSession:N0} партий сыграно ранее " +
                    $"(X {totalXWins:N0} / O {totalOWins:N0} / Draw {totalDraws:N0}, missed wins {totalMissedWins:N0})");
            }

            ai.Correction = options.Correction;
            ai.Discount = options.Discount;
            ai.AttackWeight = options.AttackWeight;
            ai.DefenseWeight = options.DefenseWeight;
            ai.OpponentMoveValue = options.OpponentMoveValue;

            // Обучение идёт через плагин (чистый API IGamePlugin): выбор хода,
            // цель режима и буфер критичных семплов — внутри плагина; партии
            // обучаются по записям (GameTranscript), движок состояния не кодирует.
            // Плагин выбирается ключом plugin:<Имя> и создаётся поверх сети
            // игрока: буфер — собственный буфер игрока (сид из CreateFresh /
            // файл сети), гиперпараметры скопированы с игрока — результат
            // бит-в-бит совпадает с прежним прямым путём.
            var trainingPlugin = TrainingPluginFactory.AttachTo(ai, arguments.Plugin);

            // Дисконт по умолчанию может принадлежать плагину (например, γ=0.95
            // у плагина G): применяем, только если discount: не задан явно.
            if (!options.DiscountExplicit)
            {
                var descriptor = PluginLoader.FindPlugin(arguments.Plugin);
                if (descriptor?.DefaultDiscount is double defaultDiscount)
                    ai.Discount = defaultDiscount;
            }

            Console.WriteLine("=== GomokuGame Trainer / TRAIN ===");
            Console.WriteLine($"Board:   {boardWidth}x{boardHeight}");
            Console.WriteLine($"Win len: {winLength}");
            Console.WriteLine($"Games:   {(infinite ? "∞ (стоп — закрыть окно / Ctrl+C)" : games.ToString())}");
            Console.WriteLine($"LR:      {lr}");
            Console.WriteLine($"Epsilon: {ai.Epsilon} (min 0.1, decay {decay})");
            Console.WriteLine($"Correction: {ai.Correction}");
            Console.WriteLine($"Chunk:    {chunk}");
            if (progressEvery > 0)
                Console.WriteLine($"Progress: каждые {progressEvery:N0} партий");
            Console.WriteLine($"Algorithm: {algorithm}");
            Console.WriteLine($"Plugin:   {trainingPlugin.Name} (обучение по записи партии)");
            if (arguments.Opponent is { } opponentArgs)
            {
                string network = string.IsNullOrWhiteSpace(opponentArgs.NetworkName)
                    ? ""
                    : $" [{opponentArgs.NetworkName}]";
                Console.WriteLine($"Opponent: {opponentArgs.PluginName}{network} — learner за {(opponentArgs.LearnerPlays == CellState.Own ? "X" : "O")}");
            }
            Console.WriteLine(arguments.Seed == 0
                        ? "Seed:     случайный"
                        : $"Seed:     {arguments.Seed}");
            if (leagueMode)
            {
                Console.WriteLine($"WarmUp:   {warmupGames}");
                Console.WriteLine($"Snapshot: {snapshotEvery}");
            }
            Console.WriteLine($"Save as: {savePath}");
            Console.WriteLine();

            double lastLoss = ai.LastAverageLoss, avg_movies = 0;

            var sw = Stopwatch.StartNew();
            long sessionGames = 0;

            long lastCriticalBufferSize = ai.CriticalBuffer.BufferSize;
            long lastCriticalSamplesLearnedCount = ai.CriticalBuffer.LearnedSamplesCount;

            Console.WriteLine($"{"Done",12} | {"X",10} {"O",10} {"Draw",8} | {"Loss",7} | {"Eps",5} | {"Missed",10} | {"Time",8} | {"PerParty time",7} | {"PerParty movies",7}");
            Console.WriteLine(new string('-', 130));

            // league: warmup сгорает на ВСЮ сессию обучения, а не повторяется
            // в каждом чанке. TrainManyLeague играет warmup внутри вызова и
            // возвращается, если warmup >= games: при warmup >= chunk лига
            // снапшотов не включилась бы НИКОГДА — каждый чанк вырождался бы
            // в обычный self-play (режим standard).
            int warmupLeft = leagueMode ? warmupGames : 0;

            int b = 0;
            
            while (infinite || sessionGames < games)
            {
                int currentChunkSize = infinite ? chunk : (int)Math.Min((long)chunk, games - sessionGames);

                var chunkOptions = new TrainingChunkOptions(
                    algorithm: algorithm,
                    game: arguments.Game,
                    games: currentChunkSize,
                    league: new LeagueTrainingSettings(warmupLeft, snapshotEvery),
                    progressEvery: progressEvery,
                    sessionGamesBefore: sessionGames,
                    totalSessionGames: infinite ? 0 : games,
                    lifetimeGamesBefore: gamesDoneBeforeThisSession);

                // Видимость для оператора: этот чанк ещё прогрев или уже лига.
                if (leagueMode)
                    Console.WriteLine(warmupLeft > 0
                        ? $"League: warmup осталось {warmupLeft:N0} партий (чанк — self-play)"
                        : $"League: партии против снимка (snapshotEvery {snapshotEvery})");

                TimeSpan before = sw.Elapsed;

                TrainingStats stats = trainChunk(ai, chunkOptions);

                long playedInChunk = (long)stats.XWins + stats.OWins + stats.Draws;

                if (playedInChunk <= 0)
                {
                    Console.WriteLine("Чанк не вернул ни одной завершённой партии. Обучение остановлено.");
                    break;
                }

                sessionGames += playedInChunk;

                // Прогрев лиги потреблён этим чанком: внутри TrainManyLeague
                // self-play партий сыграно не больше, чем партий чанка.
                if (leagueMode)
                    warmupLeft = Math.Max(0, warmupLeft - (int)playedInChunk);

                TimeSpan after = sw.Elapsed;

                totalMovies += stats.totalMoves;
                totalMissedWins += stats.MissedWins;
                totalXWins += stats.XWins;
                totalOWins += stats.OWins;
                totalDraws += stats.Draws;

                sessionTotalMovies += stats.totalMoves;
                sessionMissedWins += stats.MissedWins;
                sessionXWins += stats.XWins;
                sessionOWins += stats.OWins;
                sessionDraws += stats.Draws;

                avg_movies = stats.AverageMovies;
                lastLoss = stats.LastAverageLoss;

                // Дельта к последнему значению из истории (прошлый чанк),
                // а не ко второму с конца. На первом чанке истории нет — дельта 0.
                double previousLoss = ai.RecentLossHistory.Count > 0
                    ? ai.RecentLossHistory[^1]
                    : lastLoss;
                double deltaLoss = previousLoss - lastLoss;

                long done = gamesDoneBeforeThisSession + sessionGames;

                ai.TotalGamesPlayed = done;
                ai.TotalXWins = totalXWins;
                ai.TotalOWins = totalOWins;
                ai.TotalDraws = totalDraws;
                ai.TotalMissedWins = totalMissedWins;
                ai.TotalMoves = totalMovies;

                Console.WriteLine(
                    $"{done,12:N0} | {totalXWins,10:N0} {totalOWins,10:N0} {totalDraws,8:N0} | " +
                    $"{lastLoss,7:F4} ({deltaLoss,6:+#,##0;-#,##0;0}) | {ai.Epsilon,5:F3} | {totalMissedWins,10:N0} | " +
                    $"{sw.Elapsed.TotalSeconds,7:F1}s | { (after - before).TotalMilliseconds / playedInChunk,6:F1}ms | {avg_movies,6:F1}");

                long deltaCriticalBufferSize = ai.CriticalBuffer.BufferSize - lastCriticalBufferSize;
                long deltaCriticalSamplesLearnedCount = ai.CriticalBuffer.LearnedSamplesCount - lastCriticalSamplesLearnedCount;

                Console.WriteLine(
                    $"CriticalBufferSize {ai.CriticalBuffer.BufferSize,12:N0} {deltaCriticalBufferSize,10:+#,##0;-#,##0;0} | " +
                    $"CriticalSamplesLearnedCount {ai.CriticalBuffer.LearnedSamplesCount,10:N0} {deltaCriticalSamplesLearnedCount,10:+#,##0;-#,##0;0} | " +
                    $"AverageAttemptsToLearn {ai.CriticalBuffer.AverageAttemptsToLearn,10:F2}");

                // Проба работает только с GradeMain-кодировкой (окно 9×9×4): для
                // сетей с другой кодировкой (например Q-сеть G) пропускаем.
                if (PatternProbe.IsCompatible(ai))
                {
                    var patternValues = PatternProbe.EvaluateAll(ai, boardWidth, boardHeight, winLength);
                    PatternProbe.LogToConsole(b + 1, done, patternValues);
                    PatternProbe.AppendCsv(saveName, gamesDoneBeforeThisSession, done, stats, lastLoss, ai.Epsilon, sw.Elapsed.TotalSeconds, (after - before).TotalMilliseconds / playedInChunk, avg_movies, ai.CriticalBuffer.BufferSize, ai.CriticalBuffer.LearnedSamplesCount, ai.CriticalBuffer.AverageAttemptsToLearn, patternValues);
                }

                if (showDemo)
                {
                    // Демо-партия: в режиме opponent — learner против того же
                    // соперника, что и обучающие партии (иначе демо показывало
                    // бы self-play, не соответствующий обучению); в остальных
                    // режимах — self-play (клон сети). Имена сторон печатаются,
                    // чтобы из лога было видно, кто за X и кто за O.
                    string learnerLabel = $"{trainingPlugin.Name} [{saveName}]";

                    IGameParticipant demoX, demoO;
                    string xLabel, oLabel;

                    if (demoOpponent != null && arguments.Opponent is { } demoOpponentArgs)
                    {
                        string opponentLabel = string.IsNullOrWhiteSpace(demoOpponentArgs.NetworkName)
                            ? demoOpponentArgs.PluginName
                            : $"{demoOpponentArgs.PluginName} [{demoOpponentArgs.NetworkName}]";

                        if (demoOpponentArgs.LearnerPlays == CellState.Own)
                        {
                            // Learner за X, соперник за O.
                            demoX = ai;
                            demoO = demoOpponent;
                            xLabel = learnerLabel;
                            oLabel = opponentLabel;
                        }
                        else
                        {
                            // Learner за O, соперник за X.
                            demoX = demoOpponent;
                            demoO = ai;
                            xLabel = opponentLabel;
                            oLabel = learnerLabel;
                        }
                    }
                    else
                    {
                        var demoOClone = ai.Clone(seed: 111 + b);
                        demoOClone.Epsilon = 0.1;
                        demoX = ai;
                        demoO = demoOClone;
                        xLabel = learnerLabel;
                        oLabel = $"{learnerLabel} (клон)";
                    }

                    var (board, winner, demMoves, winLine) = GameSession.PlayDemoGame(
                        demoX, demoO, boardWidth, boardHeight, winLength);
                    Console.WriteLine();
                    Console.WriteLine($"=== Demo game (chunk {b + 1}, after {done:N0} games) ===");
                    Console.WriteLine($"X: {xLabel}  vs  O: {oLabel}");
                    Console.WriteLine(board.ToAsciiString(winLine));
                    Console.WriteLine($"Winner: {winner switch { CellState.Own => "X", CellState.Enemy => "O", _ => "Draw" }}, moves: {demMoves}");
                    Console.WriteLine();
                }

                if (done - lastSnapshotAt >= SnapshotInterval)
                {
                    SaveSnapshotAtomic(ai, arguments.Plugin, saveName, done);
                    lastSnapshotAt = done;
                }

                ai.AppendLossHistory(lastLoss);
                if (ai.RecentLossHistory.Count >= PlateauWindowChunks * 2)
                {
                    var history = ai.RecentLossHistory;
                    var recentWindow = history.Skip(history.Count - PlateauWindowChunks).Take(PlateauWindowChunks);
                    var previousWindow = history.Skip(history.Count - PlateauWindowChunks * 2).Take(PlateauWindowChunks);
                    double recentAvg = recentWindow.Average();
                    double previousAvg = previousWindow.Average();

                    if (Math.Abs(recentAvg - previousAvg) < PlateauThreshold)
                    {
                        if (!plateauNoted)
                        {
                            Console.WriteLine($"  [Возможное плато loss: {recentAvg:F4} держится ~{(PlateauWindowChunks * chunk):N0} партий. Решение останавливаться — твоё.]");
                            plateauNoted = true;
                        }
                    }
                    else
                    {
                        plateauNoted = false;
                    }
                }
                
                lock (SaveLock)
                {
                    string checkpointPath = GetSavePath(arguments.Plugin, saveName);
                    ai.NetworkPath = checkpointPath;
                    ai.Save();
                }

                b++;
                lastCriticalBufferSize = ai.CriticalBuffer.BufferSize;
                lastCriticalSamplesLearnedCount = ai.CriticalBuffer.LearnedSamplesCount;
            }
            sw.Stop();

            if (!infinite)
            {
                double denominator = Math.Max(1L, sessionGames);

                Console.WriteLine();
                Console.WriteLine("=== FINAL (эта сессия) ===");
                Console.WriteLine($"Games:        {sessionGames:N0}");
                Console.WriteLine($"X wins:       {sessionXWins,6:N0} ({sessionXWins / denominator:P1})");
                Console.WriteLine($"O wins:       {sessionOWins,6:N0} ({sessionOWins / denominator:P1})");
                Console.WriteLine($"Draws:        {sessionDraws,6:N0} ({sessionDraws / denominator:P1})");
                Console.WriteLine($"Missed wins:  {sessionMissedWins,6:N0} (avg {sessionMissedWins / denominator:F2} за партию)");
                Console.WriteLine($"Movies:       {sessionTotalMovies,6:N0} ({sessionTotalMovies / denominator:F1})");
                Console.WriteLine($"Last loss:    {lastLoss:F4}");
                Console.WriteLine($"Time:         {sw.Elapsed.TotalSeconds:F1}s");

                Console.WriteLine();
                Console.WriteLine($"Всего партий с начала обучения этой сети: {ai.TotalGamesPlayed:N0}");
            }

            lock (SaveLock)
            {
                ai.Save();
            }
            Console.WriteLine($"Saved to:  {savePath}");
        }

        public static void RunLeagueTraining(TrainingArguments arguments)
        {
            RunGradientTraining(arguments, TrainingExecutors.TrainLeagueChunk);
        }

        /// <summary>
        /// Обучение против соперника-плагина (алгоритм opponent): оппонент
        /// (бот или другая сеть) создаётся один раз на сессию — сети
        /// загружаются из хранилища плагина и не перечитываются в чанках.
        /// </summary>
        public static void RunOpponentTraining(TrainingArguments arguments)
        {
            if (arguments.Opponent is not { } opponentArguments)
                throw new FormatException(
                    "Алгоритм opponent требует настроек соперника (ключ opponent:<Имя плагина>).");

            var opponent = OpponentFactory.Create(opponentArguments);

            RunGradientTraining(
                arguments,
                (ai, options) => TrainingExecutors.TrainOpponentChunk(
                    ai, options, opponent, opponentArguments.LearnerPlays),
                // Демо-партии — против того же соперника, что и обучение
                // (не self-play): стороны демо определяет side:.
                demoOpponent: opponent);
        }

        public static void RunGeneticTraining(TrainingArguments arguments)
        {
            GeneticTrainingArguments options = arguments.Genetic;

            int boardWidth = arguments.Game.BoardWidth;
            int boardHeight = arguments.Game.BoardHeight;
            int winLength = arguments.Game.WinLength;
            int chunk = arguments.Chunk;

            if (chunk <= 0)
            {
                Console.WriteLine("Размер чанка должен быть больше нуля.");
                return;
            }

            if (arguments.ProgressEvery > 0)
                Console.WriteLine(
                    $"!! Алгоритм genetic не поддерживает прогресс внутри чанка " +
                    $"(ключ progress: проигнорирован): особи обучаются параллельно.");

            string saveName = arguments.SaveName;
            string pluginName = arguments.Plugin;

            int population = options.Population;
            int eliteCount = options.EliteCount;
            double mutationSigma = options.MutationSigma;
            int gamesPerPair = options.GamesPerPair;
            int maxCycles = options.MaxCycles;
            bool infiniteCycles = maxCycles <= 0;

            string savePath = GetSavePath(arguments.Plugin, saveName);
            string? existingPath = File.Exists(savePath) ? savePath : null;

            Console.WriteLine("=== GomokuGame Trainer / TRAIN (genetic) ===");
            Console.WriteLine($"Board:         {boardWidth}x{boardHeight}");
            Console.WriteLine($"Win len:       {winLength}");
            Console.WriteLine($"Chunk games:   {chunk}");
            Console.WriteLine($"Population:    {population}");
            Console.WriteLine($"Elite count:   {eliteCount}");
            Console.WriteLine($"Mutation sigma:{mutationSigma}");
            Console.WriteLine($"Training plugin: {pluginName}");
            Console.WriteLine($"Games/pair:    {gamesPerPair}");
            Console.WriteLine($"Cycles:        {(infiniteCycles ? "∞ (стоп — Ctrl+C)" : maxCycles.ToString())}");
            Console.WriteLine($"Seed:          {arguments.Seed}");
            Console.WriteLine($"Save as:       {savePath}");
            Console.WriteLine();

            var trainer = new GeneticTrainer(
                population, eliteCount, mutationSigma,
                gamesPerPair, boardWidth, boardHeight, winLength, chunk,
                pluginName, saveName,
                arguments.Topology, arguments.Seed);

            trainer.InitializePopulation(existingPath);

            // Ctrl+C → сохранить лучшую особь и выйти
            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                Console.WriteLine("\n=== Ctrl+C — сохраняем лучшую сеть и выходим ===");
                lock (trainer.SaveLock)
                {
                    try
                    {
                        var best = trainer.GetBest();
                        trainer.SaveBestToDisk(best);
                        Console.WriteLine($"Saved best to: {trainer.SavePath}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"ОШИБКА при сохранении: {ex.Message}");
                    }
                }
                Program.LogShutdown();
                Environment.Exit(0);
            };

            int cycle = 0;
            while (infiniteCycles || cycle < maxCycles)
            {
                var stop_watch = Stopwatch.StartNew();
                trainer.RunChunkCycle();
                stop_watch.Stop();

                var best = trainer.GetBest();
                
                Console.WriteLine(
                    $"Cycle {cycle,6:N0} | best score {best.Score,6:F1} | " +
                    $"W/D/L {best.Wins}/{best.Draws}/{best.Losses} | time {stop_watch.Elapsed.TotalSeconds:F1}s");

                cycle++;
            }

            if (!infiniteCycles)
                Console.WriteLine($"=== Готово: {maxCycles} циклов эволюции пройдено ===");
        }

        /// <summary>
        /// Сохраняет чекпоинт атомарно в отдельный файл {saveName}_ep{done}.json
        /// в папке плагина: модель пишется во временный файл, затем он
        /// атомарно перемещается на место снимка.
        /// Основной файл модели при этом не перезаписывается, ai.NetworkPath
        /// восстанавливается. Ошибка снимка не прерывает обучение.
        /// </summary>
        private static void SaveSnapshotAtomic(
            AiPlayer ai, string pluginName, string saveName, long done)
        {
            string finalPath = GetSavePath(pluginName, $"{saveName}_ep{done}");
            string tempPath = finalPath + ".tmp";

            lock (SaveLock)
            {
                string? originalPath = ai.NetworkPath;
                try
                {
                    ai.NetworkPath = tempPath;
                    ai.Save();

                    File.Move(tempPath, finalPath, overwrite: true);
                    Console.WriteLine($"  Checkpoint snapshot saved: {finalPath}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  ОШИБКА снимка на {done:N0}: {ex.Message}");
                    if (File.Exists(tempPath))
                    {
                        try { File.Delete(tempPath); } catch { }
                    }
                }
                finally
                {
                    ai.NetworkPath = originalPath;
                }
            }
        }
    }
}
