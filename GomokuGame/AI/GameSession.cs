using System;
using System.Threading;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;

namespace GomokuGame.AI
{
    public class GameResult
    {
        public CellState Winner { get; set; }   // X, O, или Empty (ничья)
        public int Moves { get; set; }
        public double AverageLoss { get; set; }
        public int MissedWins { get; set; }

        /// <summary>
        /// Нейтральная запись партии (все реально сыгранные ходы + подсказки движка).
        /// Заполняется только там, где партия записывается (сейчас — PlayOneGame).
        /// </summary>
        public GameTranscript? Transcript { get; set; }

        /// <summary>Финальная доска партии — для проверок и диагностики.</summary>
        public GameBoard? FinalBoard { get; set; }
    }
    /// <summary>
    /// Играть без исследования (для турниров).
    /// </summary>
    public class TrainingStats
    {
        public int GamesPlayed { get; set; }
        public int XWins { get; set; }
        public int OWins { get; set; }
        public int Draws { get; set; }
        public double LastAverageLoss { get; set; }
        public double Epsilon { get; set; }
        public int totalMoves { get; set; }
        public int MissedWins { get; set; }
        public int ForcedCorrectionCount { get; set; }
        public int TotalSamplesCount { get; set; }
        public int CriticalBufferSize { get; set; }
        public int CriticalSamplesLearnedCount { get; set; }
        public double AverageAttemptsToLearn { get; set; }

        public double XWinRate => GamesPlayed == 0 ? 0 : (double)XWins / GamesPlayed;
        public double OWinRate => GamesPlayed == 0 ? 0 : (double)OWins / GamesPlayed;
        public double DrawRate => GamesPlayed == 0 ? 0 : (double)Draws / GamesPlayed;
        public double AverageMovies => GamesPlayed == 0 ? 0 : (double)totalMoves / GamesPlayed;
        public double MissedWinRate => GamesPlayed == 0 ? 0 : (double)MissedWins / GamesPlayed;
    }

    public class MatchStats
    {
        public int Games { get; set; }
        public int XWins { get; set; }
        public int OWins { get; set; }
        public int Draws { get; set; }
        public int totalMoves { get; set; }

        public double XWinRate => Games == 0 ? 0 : (double)XWins / Games;
        public double OWinRate => Games == 0 ? 0 : (double)OWins / Games;
        public double DrawRate => Games == 0 ? 0 : (double)Draws / Games;
        public double AverageMovies => Games == 0 ? 0 : (double)totalMoves / Games;

        public override string ToString() =>
            $"X: {XWins,5} ({XWinRate:P1})  " +
            $"O: {OWins,5} ({OWinRate:P1})  " +
            $"D: {Draws,5} ({DrawRate:P1})" +
            $"Total movies: {totalMoves,5} avg: {AverageMovies:P1}";
    }

    public static class GameSession
    {
        // ─────────────────────────────────────────────────────────
        //  Стратегии для обобщённого цикла партии
        // ─────────────────────────────────────────────────────────

        /// <summary>
        /// Результат движковой записи семпла (self-play):
        /// всё, что нужно для TranscriptMove и подсчёта missedWins.
        /// </summary>
        private sealed class SelfPlaySampleResult
        {
            public MoveCandidate? SampleToRecord { get; init; }
            public double Weight { get; init; }
            public bool IsForcedCorrection { get; init; }
            public bool MissedWin { get; init; }
            public double PlayedCriticality { get; init; }
            public double SampleNetworkValue { get; init; }
            public MoveCandidate? MostCritical { get; init; }
        }

        /// <summary>
        /// Вычисляет движковый семпл для self-play: клетку обучающего
        /// примера, вес и признак форс-коррекции. Сам пример (x4-кодировка,
        /// метрики доски) восстанавливает плагин из транскрипта — старая
        /// история MoveRecord удалена вместе с легаси-путём.
        /// </summary>
        private sealed class SelfPlayRecorder
        {
            private readonly AiPlayer _ai;
            public SelfPlayRecorder(AiPlayer ai) { _ai = ai; }

            public SelfPlaySampleResult Compute(
                GameBoard board, CellState current, int winLength)
            {
                // Обвязка прежнего пути: лучший кандидат и самая критичная
                // клетка берутся из последнего ChooseMove того же AiPlayer,
                // которому принадлежит этот recorder.
                var bestCandidate = _ai.LastBestCandidate!;
                var mostCritical = _ai.LastMostCritical;

                bool missedWin = MoveCriticality.MissedWin(
                    board, bestCandidate.Row, bestCandidate.Col, current, winLength);
                bool threatWasVisible = mostCritical != null && mostCritical.Criticality >= 0.9;
                bool playedCorrectly = bestCandidate.Criticality >= 0.9;

                MoveCandidate? sampleToRecord;
                double weight;
                bool isForcedCorrection;

                // Пункт 1: пропущена победа
                if (_ai.Correction != AiPlayer.CorrectionMode.Off && missedWin)
                {
                    sampleToRecord = mostCritical;
                    weight = 5.0;
                    isForcedCorrection = true;
                }
                // Пункт 2: видна угроза, но не закрыла
                else if (_ai.Correction != AiPlayer.CorrectionMode.Off
                         && threatWasVisible && !playedCorrectly)
                {
                    sampleToRecord = mostCritical;
                    isForcedCorrection = true;

                    // Гонка: AI вместо блока разогнал свою линию до уровня критичности.
                    board[bestCandidate.Row, bestCandidate.Col] = current;
                    double ownPotentialAfterChosen =
                        board.GetLinePotential(
                            bestCandidate.Row, bestCandidate.Col, current, winLength);
                    board[bestCandidate.Row, bestCandidate.Col] = CellState.Empty;

                    bool isRaceMistake = ownPotentialAfterChosen >= 5.0;
                    weight = isRaceMistake ? 8.0 : 5.0;
                }
                else if (playedCorrectly)
                {
                    sampleToRecord = bestCandidate;
                    weight = 3.0;
                    isForcedCorrection = false;
                }
                else
                {
                    sampleToRecord = bestCandidate;
                    weight = 1.0;
                    isForcedCorrection = false;
                }

                // Симуляция + x4-кодировка + запись истории — удалены вместе
                // с легаси-путём: обучающий пример плагин восстановит
                // из transcript (позиция + клетка семпла + подсказки).

                return new SelfPlaySampleResult
                {
                    SampleToRecord = sampleToRecord,
                    Weight = weight,
                    IsForcedCorrection = isForcedCorrection,
                    MissedWin = missedWin,
                    PlayedCriticality = bestCandidate.Criticality,
                    SampleNetworkValue = sampleToRecord?.Value ?? 0.0,
                    MostCritical = mostCritical
                };
            }
        }

        /// <summary>
        /// Фабрика TranscriptMove — создаёт запись хода в зависимости от режима.
        /// </summary>
        private delegate TranscriptMove TranscriptMoveFactory(
            Playfield fieldBefore,
            CellState current,
            int col, int row,
            SelfPlaySampleResult? selfPlayResult);

        /// <summary>
        /// TranscriptMove для self-play: движковые подсказки + семпл.
        /// </summary>
        private static TranscriptMove CreateSelfPlayTranscriptMove(
            Playfield fieldBefore,
            CellState current,
            int col, int row,
            SelfPlaySampleResult? sp)
        {
            return new TranscriptMove
            {
                Field = fieldBefore,
                Player = current,
                X = col,
                Y = row,
                MissedWin = sp!.MissedWin,
                PlayedCriticality = sp.PlayedCriticality,
                MostCritical = sp.MostCritical == null
                    ? null
                    : new TranscriptCell
                    {
                        X = sp.MostCritical.Col,
                        Y = sp.MostCritical.Row,
                        Criticality = sp.MostCritical.Criticality
                    },
                Sample = sp.SampleToRecord == null
                    ? null
                    : new TranscriptSample
                    {
                        X = sp.SampleToRecord.Col,
                        Y = sp.SampleToRecord.Row,
                        NetworkValue = sp.SampleNetworkValue,
                        Criticality = sp.SampleToRecord.Criticality,
                        Weight = sp.Weight,
                        IsForcedCorrection = sp.IsForcedCorrection,
                        IsCritical = sp.Weight >= 5.0
                    }
            };
        }

        // ─────────────────────────────────────────────────────────
        //  Проверка хода участника
        // ─────────────────────────────────────────────────────────

        /// <summary>
        /// Единственная точка проверки легальности хода, вернувшегося от
        /// участника: координаты внутри поля и клетка свободна.
        ///
        /// Ответ участника — недоверенные данные (плагин — чужой код):
        /// занятая клетка не перезаписывается, координаты за границами поля
        /// не доходят до индексации массива. Нелегальный ход — нарушение
        /// контракта <see cref="IGameParticipant"/>: движок не подменяет его
        /// молча (подмена исказила бы обучение и эталонные прогоны), а
        /// прерывает партию явной ошибкой с диагностикой.
        ///
        /// Публичный: тот же контракт обязателен и у путей, где цикл партии
        /// не один (например, ход компьютера в UI — MainViewModel).
        /// </summary>
        public static void EnsureLegalMove(GameBoard board, CellState player, int row, int col)
        {
            bool inside = row >= 0 && row < board.Height && col >= 0 && col < board.Width;
            if (inside && board[row, col] == CellState.Empty) return;

            string problem = inside
                ? $"клетка занята ({board[row, col]})."
                : $"координаты вне поля {board.Width}×{board.Height}.";

            throw new InvalidOperationException(
                $"Участник {(player == CellState.Own ? "X" : "O")} вернул нелегальный ход (Row={row}, Col={col}): {problem}");
        }

        /// <summary>
        /// Проверка конфигурации обучения: прямого пути без плагина больше нет,
        /// поэтому обучающаяся партия требует подключённого <see cref="ITrainingPlugin"/>.
        /// Ошибка конфигурации называется сразу, до первого хода.
        /// </summary>
        public static void RequireTrainingPlugin(AiPlayer player)
        {
            if (player == null)
                throw new ArgumentNullException(nameof(player));

            if (player.MovePlugin is not ITrainingPlugin)
                throw new InvalidOperationException(
                    "Обучение требует подключённого обучающего плагина " +
                    "(ITrainingPlugin): прямой путь по истории MoveRecord удалён. " +
                    "Подключите обучающий плагин (например, DiscountedWithShaping) до обучения.");
        }

        // ─────────────────────────────────────────────────────────
        //  Обобщённый цикл партии
        // ─────────────────────────────────────────────────────────

        /// <summary>
        /// Единый цикл партии для всех режимов.
        ///
        /// chooseMove — делегат выбора хода (инкапсулирует AiPlayer /
        ///            любого <see cref="IGameParticipant"/> без сети).
        /// wasLastMoveRandom — был ли последний ход случайным (ε-greedy).
        ///            Нужна только self-play ветке; для участника AiPlayer
        ///            совпадает с «LastBestCandidate == null».
        /// selfPlayRecorderFor — движковая запись семплов (AiPlayer),
        ///            по стороне хода. Null — у участника без этой обвязки:
        ///            в транскрипт идёт сыгранный ход без Sample, движковые
        ///            подсказки не считаются.
        /// isSelfPlay — ε-greedy random → ранний выход без семпла.
        /// learnerPlays — CellState.Empty в self-play (обе стороны учатся).
        /// learner — AiPlayer в партиях fixed/bot (в self-play не используется);
        ///            нужен, чтобы отметить случайные ходы learner в транскрипте.
        /// transcript — ОБЯЗАТЕЛЬНАЯ запись партии: единственный источник обучения.
        /// </summary>
        private static GameResult PlayGameLoop(
            GameBoard board,
            int winLength,
            Func<GameBoard, CellState, (int Row, int Col)?> chooseMove,
            Func<CellState, bool>? wasLastMoveRandom,
            GameTranscript transcript,
            bool isSelfPlay,
            Func<CellState, SelfPlayRecorder?>? selfPlayRecorderFor,
            AiPlayer? learner,
            CellState learnerPlays,
            TranscriptMoveFactory createTranscript,
            Action<TranscriptMove>? observeMove,
            Func<CellState, double> learn)
        {
            var current = CellState.Own; // X всегда ходит первым
            int moves = 0;
            int missedWinsCount = 0;

            while (true)
            {
                // Позиция ДО хода — снимок чистого поля, до любых симуляций ниже.
                Playfield fieldBefore = Playfield.From(board, current);

                var move = chooseMove(board, current);
                if (move == null) break;

                var (row, col) = move.Value;
                EnsureLegalMove(board, current, row, col);

                if (isSelfPlay)
                {
                    // ───────── self-play ─────────

                    // ε-greedy: случайный ход без семпла
                    if (wasLastMoveRandom!(current))
                    {
                        // Случайный ход в запись входит — он реально был сыгран,
                        // просто обучающего семпла у него нет.
                        var randomRecord = new TranscriptMove
                        {
                            Field = fieldBefore,
                            Player = current,
                            X = col,
                            Y = row,
                            IsRandom = true
                        };
                        transcript.AddMove(randomRecord);
                        observeMove?.Invoke(randomRecord);

                        board[row, col] = current;
                        moves++;

                        var winLineRandom = board.GetWinningLine(row, col, current);
                        if (winLineRandom != null)
                        {
                            double lossRandom = learn(current);
                            return new GameResult
                            {
                                Winner = current,
                                Moves = moves,
                                AverageLoss = lossRandom,
                                Transcript = transcript,
                                FinalBoard = board
                            };
                        }

                        if (board.IsFull())
                        {
                            double lossRandom = learn(CellState.Empty);
                            return new GameResult
                            {
                                Winner = CellState.Empty,
                                Moves = moves,
                                AverageLoss = lossRandom,
                                Transcript = transcript,
                                FinalBoard = board
                            };
                        }

                        current = current == CellState.Own ? CellState.Enemy : CellState.Own;
                        continue;
                    }

                    // Движковая запись семпла — только прежний путь (SelfPlayRecorder
                    // поверх AiPlayer). Универсальный участник без этой обвязки:
                    // в транскрипт идёт фактический ход без Sample и подсказок,
                    // партия всё равно передаётся участнику целиком.
                    SelfPlaySampleResult? spResult =
                        selfPlayRecorderFor?.Invoke(current)?.Compute(board, current, winLength);
                    if (spResult?.MissedWin == true) missedWinsCount++;

                    // Transcript-запись
                    var playedRecord = spResult != null
                        ? createTranscript(fieldBefore, current, col, row, spResult)
                        : new TranscriptMove
                        {
                            Field = fieldBefore,
                            Player = current,
                            X = col,
                            Y = row
                        };
                    transcript.AddMove(playedRecord);
                    observeMove?.Invoke(playedRecord);

                    // Реальный ход
                    board[row, col] = current;
                    moves++;

                    var winLine = board.GetWinningLine(row, col, current);
                    if (winLine != null)
                    {
                        double loss = learn(current);
                        return new GameResult
                        {
                            Winner = current,
                            Moves = moves,
                            AverageLoss = loss,
                            MissedWins = missedWinsCount,
                            Transcript = transcript,
                            FinalBoard = board
                        };
                    }

                    if (board.IsFull())
                    {
                        double loss = learn(CellState.Empty);
                        return new GameResult
                        {
                            Winner = CellState.Empty,
                            Moves = moves,
                            AverageLoss = loss,
                            MissedWins = missedWinsCount,
                            Transcript = transcript,
                            FinalBoard = board
                        };
                    }
                }
                else
                {
                    // ───────── fixed / opponent ─────────
                    bool isLearner = current == learnerPlays;

                    // Реальный ход
                    board[row, col] = current;
                    moves++;

                    // Transcript-запись (fixed/bot): семпл = сыгранный ход
                    // learner, вес 1.0 — единственный источник обучения.
                    bool isRandom = isLearner && learner!.LastBestCandidate == null;
                    var moveRecord = new TranscriptMove
                    {
                        Field = fieldBefore,
                        Player = current,
                        X = col,
                        Y = row,
                        IsRandom = isRandom,
                        Sample = isLearner
                            ? new TranscriptSample
                            {
                                X = col,
                                Y = row,
                                NetworkValue = learner!.LastBestCandidate?.Value ?? 0.0,
                                Criticality = 0.0,
                                Weight = 1.0,
                                IsForcedCorrection = false,
                                IsCritical = false,
                                IsRandom = isRandom
                            }
                            : null
                    };
                    transcript.AddMove(moveRecord);
                    observeMove?.Invoke(moveRecord);

                    var winLine = board.GetWinningLine(row, col, current);
                    if (winLine != null)
                    {
                        double loss = learn(current);
                        return new GameResult
                        {
                            Winner = current,
                            Moves = moves,
                            AverageLoss = loss,
                            Transcript = transcript
                        };
                    }

                    if (board.IsFull())
                    {
                        double loss = learn(CellState.Empty);
                        return new GameResult
                        {
                            Winner = CellState.Empty,
                            Moves = moves,
                            AverageLoss = loss,
                            Transcript = transcript
                        };
                    }
                }

                current = current == CellState.Own ? CellState.Enemy : CellState.Own;
            }

            // Сюда не должны попасть, но на всякий случай
            double finalLoss = learn(CellState.Empty);
            if (isSelfPlay)
                return new GameResult
                {
                    Winner = CellState.Empty,
                    Moves = moves,
                    AverageLoss = finalLoss,
                    MissedWins = missedWinsCount,
                    Transcript = transcript,
                    FinalBoard = board
                };

            return new GameResult
            {
                Winner = CellState.Empty,
                Moves = moves,
                AverageLoss = finalLoss,
                Transcript = transcript
            };
        }

        // ─────────────────────────────────────────────────────────
        //  Публичные методы — тонкие обёртки над PlayGameLoop
        // ─────────────────────────────────────────────────────────

        /// <summary>
        /// Сыграть одну партию AI vs AI с обучением.
        /// Прежний путь AiPlayer (сеть, SelfPlayRecorder, коррекции) — без
        /// изменений: AiPlayer — участник <see cref="IGameParticipant"/>,
        /// обе стороны играет один и тот же игрок.
        /// </summary>
        public static GameResult PlayOneGame(
            AiPlayer ai,
            int boardWidth, int boardHeight,
            int winLength)
            => PlaySelfPlayGame(ai, ai, boardWidth, boardHeight, winLength);

        /// <summary>
        /// Сыграть одну self-play партию двумя участниками произвольной
        /// природы (<see cref="IGameParticipant"/>): адаптерам над плагинами
        /// без нейросети и без обвязки GradeMain. Движок сам применяет ходы,
        /// проверяет легальность и исход; по завершении каждый участник
        /// получает полную нейтральную запись партии — даже без единого
        /// обучающего семпла GradeMain.
        /// </summary>
        public static GameResult PlayOneGame(
            IGameParticipant x,
            IGameParticipant o,
            int boardWidth, int boardHeight,
            int winLength)
            => PlaySelfPlayGame(x, o, boardWidth, boardHeight, winLength);

        /// <summary>
        /// Общий self-play цикл. Единственное место, где движок различает
        /// участников прежнего пути (переходная совместимость): обвязка
        /// GradeMain — SelfPlayRecorder с его семплами, коррекциями и прямой
        /// историей — создаётся только для участников-<see cref="AiPlayer"/>.
        /// Остальным участникам транскрипт пишется фактическими ходами без
        /// Sample и передаётся целиком.
        /// </summary>
        private static GameResult PlaySelfPlayGame(
            IGameParticipant x,
            IGameParticipant o,
            int boardWidth, int boardHeight,
            int winLength)
        {
            bool samePlayer = ReferenceEquals(x, o);

            // Обучение — только через обучающий плагин. Проверяем ДО партии,
            // чтобы не играть вслепую и сразу назвать ошибку конфигурации.
            if (x is AiPlayer xAi) RequireTrainingPlugin(xAi);
            if (!samePlayer && o is AiPlayer oAi) RequireTrainingPlugin(oAi);

            x.ResetForNewGame();
            if (!samePlayer) o.ResetForNewGame();

            var board = new GameBoard(boardWidth, boardHeight, winLength);

            // Нейтральная запись партии — единственный источник обучающих
            // данных: фиксирует факт игры и подсказки движка, ничего не
            // считает и не трогает генераторы случайных чисел.
            var transcript = new GameTranscript(boardWidth, boardHeight, winLength);

            // Движковая запись семплов — только для AiPlayer (у остальных
            // участников нет LastBestCandidate/LastMostCritical).
            var aiX = x as AiPlayer;
            var aiO = samePlayer ? aiX : o as AiPlayer;

            SelfPlayRecorder? RecorderOf(AiPlayer? ai) => ai == null
                ? null
                : new SelfPlayRecorder(ai);

            var recorderX = RecorderOf(aiX);
            var recorderO = samePlayer ? recorderX : RecorderOf(aiO);

            // Единая точка обучения для всех выходов из цикла.
            double Learn(CellState winner)
            {
                transcript.Complete(winner);

                if (samePlayer)
                    return x.LearnFromTranscript(transcript);

                double lossX = x.LearnFromTranscript(transcript);
                double lossO = o.LearnFromTranscript(transcript);
                return (lossX + lossO) / 2.0;
            }

            return PlayGameLoop(
                board,
                winLength,
                chooseMove: (b, c) => (c == CellState.Own ? x : o).ChooseMove(b, c),
                wasLastMoveRandom: c => (c == CellState.Own ? x : o).LastMoveWasRandom,
                transcript: transcript,
                isSelfPlay: true,
                selfPlayRecorderFor: c => c == CellState.Own ? recorderX : recorderO,
                learner: aiX,
                learnerPlays: CellState.Empty,
                createTranscript: CreateSelfPlayTranscriptMove,
                observeMove: move =>
                {
                    // Наблюдение хода в self-play: ход передаётся участнику,
                    // который его сыграл (обе стороны — одна и та же сеть);
                    // плагин сам решает — учиться сразу или копить до конца партии.
                    var participant = move.Player == CellState.Own ? x : o;
                    participant.ObserveMove(move);
                },
                learn: Learn);
        }

        /// <summary>
        /// Прогнать N партий с обучением. Периодически дёргает onProgress.
        /// </summary>
        public static TrainingStats TrainMany(
            AiPlayer ai,
            int games,
            int boardWidth, int boardHeight,
            int winLength,
            Action<TrainingStats>? onProgress = null,
            CancellationToken ct = default,
            int progressEvery = 100)
        {
            var stats = new TrainingStats();

            for (int i = 0; i < games; i++)
            {
                if (ct.IsCancellationRequested) break;

                GameResult result = PlayOneGame(ai, boardWidth, boardHeight, winLength);

                stats.GamesPlayed++;
                stats.totalMoves += result.Moves;
                stats.MissedWins += result.MissedWins;
                stats.CriticalBufferSize = ai.CriticalBuffer.BufferSize;
                stats.CriticalSamplesLearnedCount = ai.CriticalBuffer.LearnedSamplesCount;
                stats.AverageAttemptsToLearn = ai.CriticalBuffer.AverageAttemptsToLearn;
                switch (result.Winner)
                {
                    case CellState.Own: stats.XWins++; break;
                    case CellState.Enemy: stats.OWins++; break;
                    default: stats.Draws++; break;
                }
                stats.LastAverageLoss = result.AverageLoss;
                stats.Epsilon = ai.Epsilon;

                if ((i + 1) % progressEvery == 0 || i == games - 1)
                {
                    onProgress?.Invoke(stats);
                }
            }

            return stats;
        }


        /// <summary>
        /// Матч между двумя игроками с подробным логом каждого хода.
        /// Без обучения. После каждого хода пишет координаты, длину линии
        /// и число открытых концов — чтобы ловить открытые/полуоткрытые угрозы.
        /// </summary>
        public static GameResult PlayMatchWithLog(
            AiPlayer aiX,
            AiPlayer aiO,
            int boardWidth, int boardHeight,
            int winLength,
            System.IO.TextWriter log)
        {
            var board = new GameBoard(boardWidth, boardHeight, winLength);
            var current = CellState.Own;
            int moves = 0;

            log.WriteLine($"=== Match with log: {boardWidth}x{boardHeight}, win {winLength} ===");
            log.WriteLine();

            while (true)
            {
                var ai = current == CellState.Own ? aiX : aiO;
                var move = ai.ChooseMove(board, current);
                if (move == null) break;

                var (row, col) = move.Value;
                EnsureLegalMove(board, current, row, col);
                board[row, col] = current;
                moves++;

                var (len, openEnds, _, _) = board.GetMaxLineWithOpenEnds(row, col, current);

                log.WriteLine($"Move {moves,3}: {(current == CellState.Own ? "X" : "O")} -> ({row},{col})  line={len} openEnds={openEnds}");
                log.WriteLine(board.ToAsciiString());
                log.WriteLine();

                var winLine = board.GetWinningLine(row, col, current);
                if (winLine != null)
                {
                    log.WriteLine($"=== WINNER: {(current == CellState.Own ? "X" : "O")}, moves: {moves} ===");
                    log.WriteLine(board.ToAsciiString(winLine));
                    return new GameResult { Winner = current, Moves = moves };
                }

                if (board.IsFull())
                {
                    log.WriteLine("=== DRAW ===");
                    return new GameResult { Winner = CellState.Empty, Moves = moves };
                }

                current = current == CellState.Own ? CellState.Enemy : CellState.Own;
            }

            log.WriteLine("=== DRAW (no moves) ===");
            return new GameResult { Winner = CellState.Empty, Moves = moves };
        }

        /// <summary>
        /// Матч между двумя игроками. Без обучения.
        /// aiX играет за X, aiO — за O.
        /// </summary>
        public static GameResult PlayMatch(
            AiPlayer aiX,
            AiPlayer aiO,
            int boardWidth, int boardHeight,
            int winLength)
        {
            var board = new GameBoard(boardWidth, boardHeight, winLength);
            var current = CellState.Own;
            int moves = 0;

            while (true)
            {
                var ai = current == CellState.Own ? aiX : aiO;
                var move = ai.ChooseMove(board, current);
                if (move == null) break;

                var (row, col) = move.Value;
                EnsureLegalMove(board, current, row, col);
                board[row, col] = current;
                moves++;

                var winLine = board.GetWinningLine(row, col, current);
                if (winLine != null)
                {
                    return new GameResult { Winner = current, Moves = moves };
                }

                if (board.IsFull())
                {
                    return new GameResult { Winner = CellState.Empty, Moves = moves };
                }

                current = current == CellState.Own ? CellState.Enemy : CellState.Own;
            }

            return new GameResult { Winner = CellState.Empty, Moves = moves };
        }

        public static MatchStats PlayMatchSeries(
            AiPlayer aiX,
            AiPlayer aiO,
            int games,
            int boardWidth, int boardHeight,
            int winLength)
        {
            var stats = new MatchStats { Games = games };

            for (int i = 0; i < games; i++)
            {
                var result = PlayMatch(aiX, aiO, boardWidth, boardHeight, winLength);
                stats.totalMoves += result.Moves;
                switch (result.Winner)
                {
                    case CellState.Own: stats.XWins++; break;
                    case CellState.Enemy: stats.OWins++; break;
                    default: stats.Draws++; break;
                }
            }

            return stats;
        }

        public static MatchStats PlayMatchSeriesParallel(
                AiPlayer aiX,
                AiPlayer aiO,
                int games,
                int boardWidth, int boardHeight,
                int winLength,
                int threadCount)
        {
            int gamesPerThread = games / threadCount;
            int remainder = games % threadCount;

            var results = new (int x, int o, int d, int m)[threadCount];

            Parallel.For(0, threadCount, t =>
            {
                int myGames = gamesPerThread + (t < remainder ? 1 : 0);

                // Копия сетей для этого потока
                var localX = aiX.Clone(seed: t * 31 + 1);
                var localO = aiO.Clone(seed: t * 31 + 1001);

                int x = 0, o = 0, d = 0, m = 0;
                for (int i = 0; i < myGames; i++)
                {
                    var result = PlayMatch(localX, localO, boardWidth, boardHeight, winLength);
                    m += result.Moves;
                    switch (result.Winner)
                    {
                        case CellState.Own: x++; break;
                        case CellState.Enemy: o++; break;
                        default: d++; break;
                    }
                }
                results[t] = (x, o, d, m);
            });

            int totalX = 0, totalO = 0, totalD = 0, totalM = 0;
            foreach (var r in results)
            {
                totalX += r.x;
                totalO += r.o;
                totalD += r.d;
                totalM += r.m;
            }

            return new MatchStats
            {
                Games = games,
                XWins = totalX,
                OWins = totalO,
                Draws = totalD,
                totalMoves = totalM,
            };
        }

        /// <summary>
        /// Партия: обучаемый игрок против замороженного.
        /// learnerPlays — за кого играет learner (X или O).
        /// Обучается только learner. Ходы frozenOpponent в запись не входят
        /// как обучающие семплы.
        ///
        /// Обучение — ТОЛЬКО по записи партии через обучающий плагин learner
        /// (IGamePlugin): движок не кодирует состояния, семплом является сам
        /// сыгранный ход learner с весом 1.0 (без критичности и форс-коррекции —
        /// как в прежнем прямом пути этого метода).
        /// </summary>
        public static GameResult PlayOneGameAgainstFixed(
            AiPlayer learner,
            IGameParticipant frozenOpponent,
            CellState learnerPlays,
            int boardWidth, int boardHeight,
            int winLength)
        {
            if (learner == null)
                throw new ArgumentNullException(nameof(learner));
            if (frozenOpponent == null)
                throw new ArgumentNullException(nameof(frozenOpponent));

            // Обучение идёт только через плагин: без него партия не имеет
            // смысла — сразу сообщаем об ошибке конфигурации.
            RequireTrainingPlugin(learner);

            learner.ResetForNewGame();

            var board = new GameBoard(boardWidth, boardHeight, winLength);

            // Запись партии — единственный источник обучения.
            var transcript = new GameTranscript(boardWidth, boardHeight, winLength);

            // Единая точка обучения для всех выходов из цикла.
            double Learn(CellState winner)
            {
                transcript.Complete(winner);
                return learner.LearnFromTranscript(transcript);
            }

            return PlayGameLoop(
                board,
                winLength,
                chooseMove: (b, c) =>
                {
                    var ai = c == learnerPlays ? learner : frozenOpponent;
                    return ai.ChooseMove(b, c);
                },
                wasLastMoveRandom: null,
                transcript: transcript,
                isSelfPlay: false,
                selfPlayRecorderFor: null,
                learner: learner,
                learnerPlays: learnerPlays,
                createTranscript: null!, // fixed/bot: transcript создаётся inline в loop
                observeMove: move =>
                {
                    // Наблюдение хода: обучающийся игрок получает КАЖДЫЙ ход
                    // партии (и свой, и соперника) сразу после хода. Плагин сам
                    // решает, что с ним делать: учиться онлайн или копить до
                    // конца партии и учиться на ходах победителя (плагин H).
                    learner.ObserveMove(move);
                },
                learn: Learn);
        }

        /// <summary>
        /// League-обучение:
        /// - Первые warmupGames ИЗ ЭТОГО ВЫЗОВА — обычный self-play (прогрев).
        /// - Дальше — поочерёдно: learner за X против снимка, learner за O против снимка.
        /// - Снимок обновляется каждые snapshotEvery партий (минимум 1 за сторону).
        ///
        /// Warmup считается внутри одного вызова: если warmupGames >= games,
        /// метод вернётся после прогрева и лига не включится. CLI-тренер
        /// поэтому выдаёт warmup на всю сессию (уменьшает его по чанкам),
        /// а не повторяет в каждом чанке.
        /// </summary>
        public static TrainingStats TrainManyLeague(
            AiPlayer learner,
            int games,
            int boardWidth, int boardHeight,
            int winLength,
            int warmupGames = 500,
            int snapshotEvery = 100,
            Action<TrainingStats>? onProgress = null,
            CancellationToken ct = default,
            int progressEvery = 500)
        {
            var stats = new TrainingStats();

            // ===== Чанк 1: warmup (обычный self-play) =====
            if (warmupGames > 0)
            {
                int warmup = Math.Min(warmupGames, games);
                var warmupStats = TrainMany(learner, warmup, boardWidth, boardHeight, winLength,
                                            progressEvery: warmup);

                AccumulateStats(stats, warmupStats);
                onProgress?.Invoke(stats);
            }

            int remaining = games - Math.Min(warmupGames, games);
            if (remaining <= 0) return stats;

            // Снимок после warmup
            var snapshot = learner.Clone(seed: 987654);
            snapshot.Epsilon = 0.1;

            int played = 0;

            // snapshotEvery < 2 дал бы halfChunk = 0: прогоны A/B не играли бы
            // ни одной партии, played не рос — бесконечный цикл. Минимальный
            // шаг — одна партия за X и одна за O.
            int halfChunk = Math.Max(1, snapshotEvery / 2);

            while (played < remaining && !ct.IsCancellationRequested)
            {
                // Прогон A: learner за X против снимка
                int gamesThisRun = Math.Min(halfChunk, remaining - played);
                for (int i = 0; i < gamesThisRun; i++)
                {
                    var result = PlayOneGameAgainstFixed(
                        learner, snapshot, CellState.Own, boardWidth, boardHeight, winLength);

                    stats.GamesPlayed++;
                    switch (result.Winner)
                    {
                        case CellState.Own: stats.XWins++; break;
                        case CellState.Enemy: stats.OWins++; break;
                        default: stats.Draws++; break;
                    }
                    stats.LastAverageLoss = result.AverageLoss;
                    stats.Epsilon = learner.Epsilon;
                    stats.totalMoves += result.Moves;
                    stats.CriticalBufferSize = learner.CriticalBuffer.BufferSize;
                    stats.CriticalSamplesLearnedCount = learner.CriticalBuffer.LearnedSamplesCount;
                    stats.AverageAttemptsToLearn = learner.CriticalBuffer.AverageAttemptsToLearn;
                }
                played += gamesThisRun;

                // Прогон B: learner за O против снимка
                gamesThisRun = Math.Min(halfChunk, remaining - played);
                for (int i = 0; i < gamesThisRun; i++)
                {
                    var result = PlayOneGameAgainstFixed(
                        learner, snapshot, CellState.Enemy, boardWidth, boardHeight, winLength);

                    stats.GamesPlayed++;
                    switch (result.Winner)
                    {
                        case CellState.Own: stats.XWins++; break;
                        case CellState.Enemy: stats.OWins++; break;
                        default: stats.Draws++; break;
                    }
                    stats.LastAverageLoss = result.AverageLoss;
                    stats.Epsilon = learner.Epsilon;
                    stats.totalMoves += result.Moves;
                    stats.CriticalBufferSize = learner.CriticalBuffer.BufferSize;
                    stats.CriticalSamplesLearnedCount = learner.CriticalBuffer.LearnedSamplesCount;
                    stats.AverageAttemptsToLearn = learner.CriticalBuffer.AverageAttemptsToLearn;
                }
                played += gamesThisRun;

                // Обновляем снимок
                snapshot = learner.Clone(seed: 987654);
                snapshot.Epsilon = 0.1;

                if (played % progressEvery == 0 || played >= remaining)
                    onProgress?.Invoke(stats);
            }

            return stats;
        }

        private static void AccumulateStats(TrainingStats target, TrainingStats source)
        {
            target.GamesPlayed += source.GamesPlayed;
            target.XWins += source.XWins;
            target.OWins += source.OWins;
            target.Draws += source.Draws;
            target.LastAverageLoss = source.LastAverageLoss;
            target.Epsilon = source.Epsilon;
            target.totalMoves += source.totalMoves;
            target.MissedWins += source.MissedWins;
        }



        /// <summary>
        /// Обучение против оппонента-плагина (другая сеть или бот).
        /// learnerPlays — за кого играет learner (X или O); оппонент играет
        /// противоположную сторону и не обучается.
        ///
        /// Обучение — ТОЛЬКО по записи партии через обучающий плагин learner
        /// (<see cref="ITrainingPlugin"/>): семплом является сам сыгранный ход
        /// learner с весом 1.0 (тот же путь, что у PlayOneGameAgainstFixed).
        /// </summary>
        public static TrainingStats TrainManyAgainstOpponent(
            AiPlayer learner,
            IGameParticipant opponent,
            CellState learnerPlays,
            int games,
            int boardWidth, int boardHeight,
            int winLength,
            Action<TrainingStats>? onProgress = null,
            CancellationToken ct = default,
            int progressEvery = 100)
        {
            if (learner == null)
                throw new ArgumentNullException(nameof(learner));
            if (opponent == null)
                throw new ArgumentNullException(nameof(opponent));

            var stats = new TrainingStats();

            for (int i = 0; i < games; i++)
            {
                if (ct.IsCancellationRequested) break;

                var result = PlayOneGameAgainstFixed(
                    learner, opponent, learnerPlays, boardWidth, boardHeight, winLength);

                stats.GamesPlayed++;
                switch (result.Winner)
                {
                    case CellState.Own: stats.XWins++; break;
                    case CellState.Enemy: stats.OWins++; break;
                    default: stats.Draws++; break;
                }
                stats.LastAverageLoss = result.AverageLoss;
                stats.Epsilon = learner.Epsilon;
                stats.totalMoves += result.Moves;
                stats.CriticalBufferSize = learner.CriticalBuffer.BufferSize;
                stats.CriticalSamplesLearnedCount = learner.CriticalBuffer.LearnedSamplesCount;
                stats.AverageAttemptsToLearn = learner.CriticalBuffer.AverageAttemptsToLearn;

                if ((i + 1) % progressEvery == 0 || i == games - 1)
                    onProgress?.Invoke(stats);
            }

            return stats;
        }

        /// <summary>
        /// Демо-партия между двумя участниками. Без обучения, без записи
        /// истории. Участники — <see cref="IGameParticipant"/>: и сети
        /// (AiPlayer), и плагины без нейросети (GamePluginParticipant),
        /// чтобы демо в режиме opponent играло против настоящего соперника,
        /// а не self-play. Возвращает финальную доску, победителя, число
        /// ходов и выигрышную линию (если есть).
        /// </summary>
        public static (GameBoard Board, CellState Winner, int Moves,
                       IReadOnlyList<(int Row, int Col)>? WinLine)
            PlayDemoGame(
                IGameParticipant participantX,
                IGameParticipant participantO,
                int boardWidth, int boardHeight,
                int winLength)
        {
            var board = new GameBoard(boardWidth, boardHeight, winLength);
            var current = CellState.Own;
            int moves = 0;

            while (true)
            {
                var participant = current == CellState.Own ? participantX : participantO;
                var move = participant.ChooseMove(board, current);
                if (move == null) break;

                var (row, col) = move.Value;
                EnsureLegalMove(board, current, row, col);
                board[row, col] = current;
                moves++;

                var winLine = board.GetWinningLine(row, col, current);
                if (winLine != null)
                    return (board, current, moves, winLine);

                if (board.IsFull())
                    return (board, CellState.Empty, moves, null);

                current = current == CellState.Own ? CellState.Enemy : CellState.Own;
            }

            return (board, CellState.Empty, moves, null);
        }
    }
}
