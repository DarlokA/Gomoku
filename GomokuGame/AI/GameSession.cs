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
            public MoveCandidate? MostCritical { get; init; }
        }

        /// <summary>
        /// Вычисляет движковый семпл для self-play и (в прямом пути)
        /// записывает его через RecordMoveWithWeight.
        /// В plugin-пути doRecord = false: семпл вычисляется для transcript,
        /// но старая история MoveRecord не пополняется.
        /// </summary>
        private sealed class SelfPlayRecorder
        {
            private readonly AiPlayer _ai;
            private readonly bool _doRecord;
            public SelfPlayRecorder(AiPlayer ai, bool doRecord) { _ai = ai; _doRecord = doRecord; }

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

                // Симуляция + x4-кодировка + RecordMoveWithWeight — только прямой путь.
                // В plugin-пути плагин восстановит нужное из transcript.
                if (sampleToRecord != null && _doRecord)
                {
                    int sr = sampleToRecord.Row;
                    int sc = sampleToRecord.Col;

                    board[sr, sc] = current;
                    int sampleLineLen = board.GetLineLengthAt(sr, sc, current);
                    double sampleMyPotential =
                        board.GetLinePotential(sr, sc, current, winLength);
                    var opponent = current == CellState.X ? CellState.O : CellState.X;
                    double sampleOppPotential =
                        board.GetMaxPotential(opponent, winLength);
                    board[sr, sc] = CellState.Empty;

                    var allOrientationStates =
                        _ai.EncodeTrainingStates(board, sr, sc, current);

                    bool isCritical = weight >= 5.0;

                    _ai.RecordMoveWithWeight(
                        sampleToRecord.State,
                        sr, sc,
                        current,
                        sampleLineLen,
                        sampleMyPotential,
                        sampleOppPotential,
                        weight,
                        criticality: sampleToRecord.Criticality,
                        isForcedCorrection: isForcedCorrection,
                        allOrientationStates: allOrientationStates,
                        isCritical: isCritical);
                }

                return new SelfPlaySampleResult
                {
                    SampleToRecord = sampleToRecord,
                    Weight = weight,
                    IsForcedCorrection = isForcedCorrection,
                    MissedWin = missedWin,
                    PlayedCriticality = bestCandidate.Criticality,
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
            bool inside = row >= 0 && row < board.Size && col >= 0 && col < board.Size;
            if (inside && board[row, col] == CellState.Empty) return;

            string problem = inside
                ? $"клетка занята ({board[row, col]})."
                : $"координаты вне поля {board.Size}×{board.Size}.";

            throw new InvalidOperationException(
                $"Участник {player} вернул нелегальный ход (Row={row}, Col={col}): {problem}");
        }

        // ─────────────────────────────────────────────────────────
        //  Обобщённый цикл партии
        // ─────────────────────────────────────────────────────────

        /// <summary>
        /// Единый цикл партии для всех трёх режимов.
        ///
        /// chooseMove — делегат выбора хода (инкапсулирует AiPlayer / RotatingBot /
        ///            любого <see cref="IGameParticipant"/> без сети).
        /// wasLastMoveRandom — был ли последний ход случайным (ε-greedy).
        ///            Нужна только self-play ветке; для прежнего пути AiPlayer
        ///            совпадает с «LastBestCandidate == null».
        /// selfPlayRecorderFor — движковая запись семплов ПРЕЖНЕГО пути (AiPlayer),
        ///            по стороне хода. Null — у участника без этой обвязки:
        ///            в транскрипт идёт сыгранный ход без Sample, движковые
        ///            подсказки не считаются.
        /// isSelfPlay — ε-greedy random → ранний выход без семпла.
        /// recordPlayedMove — прямой путь fixed/bot: x4 + RecordMoveWithWeight
        ///                    на сыгранном ходе learner (вес 1.0).
        /// learnerPlays — CellState.Empty в self-play (обе стороны учатся).
        /// learner — AiPlayer прямого пути fixed/bot (в self-play не используется).
        /// </summary>
        private static GameResult PlayGameLoop(
            GameBoard board,
            int winLength,
            Func<GameBoard, CellState, (int Row, int Col)?> chooseMove,
            Func<CellState, bool>? wasLastMoveRandom,
            GameTranscript? transcript,
            bool isSelfPlay,
            Func<CellState, SelfPlayRecorder?>? selfPlayRecorderFor,
            bool recordPlayedMove,
            AiPlayer? learner,
            CellState learnerPlays,
            TranscriptMoveFactory createTranscript,
            Func<CellState, double> learn)
        {
            var current = CellState.X; // X всегда ходит первым
            int moves = 0;
            int missedWinsCount = 0;

            while (true)
            {
                // Позиция ДО хода — снимок чистого поля, до любых симуляций ниже.
                Playfield? fieldBefore = transcript == null
                    ? null
                    : Playfield.From(board, current);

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
                        transcript?.AddMove(new TranscriptMove
                        {
                            Field = fieldBefore!,
                            Player = current,
                            X = col,
                            Y = row,
                            IsRandom = true
                        });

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

                        current = current == CellState.X ? CellState.O : CellState.X;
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
                    transcript?.AddMove(spResult != null
                        ? createTranscript(fieldBefore!, current, col, row, spResult)
                        : new TranscriptMove
                        {
                            Field = fieldBefore!,
                            Player = current,
                            X = col,
                            Y = row
                        });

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
                    // ───────── fixed / bot ─────────
                    bool isLearner = current == learnerPlays;

                    // x4-кодировка ДО постановки камня (прямой путь fixed/bot)
                    double[][]? allOrientationStates = null;
                    if (isLearner && recordPlayedMove)
                    {
                        allOrientationStates = new double[4][];
                        for (int ori = 0; ori < 4; ori++)
                            allOrientationStates[ori] =
                                StateEncoder.Encode(board, row, col, current, ori);
                    }

                    // Реальный ход
                    board[row, col] = current;
                    moves++;

                    // RecordMoveWithWeight ПОСЛЕ постановки камня (прямой путь)
                    if (isLearner && recordPlayedMove)
                    {
                        int lineLen = board.GetLineLengthAt(row, col, current);
                        double myPotential =
                            board.GetLinePotential(row, col, current, winLength);
                        var opponent =
                            current == CellState.X ? CellState.O : CellState.X;
                        double oppPotential =
                            board.GetMaxPotential(opponent, winLength);

                        learner!.RecordMoveWithWeight(
                            allOrientationStates![0],
                            row, col, current,
                            lineLen, myPotential, oppPotential,
                            criticalityWeight: 1.0,
                            allOrientationStates: allOrientationStates,
                            isCritical: false);
                    }

                    // Transcript-запись (fixed/bot): семпл = сыгранный ход learner, вес 1.0
                    bool isRandom = isLearner && learner!.LastBestCandidate == null;
                    transcript?.AddMove(new TranscriptMove
                    {
                        Field = fieldBefore!,
                        Player = current,
                        X = col,
                        Y = row,
                        IsRandom = isRandom,
                        Sample = isLearner
                            ? new TranscriptSample
                            {
                                X = col,
                                Y = row,
                                Criticality = 0.0,
                                Weight = 1.0,
                                IsForcedCorrection = false,
                                IsCritical = false
                            }
                            : null
                    });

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

                current = current == CellState.X ? CellState.O : CellState.X;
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
            int boardSize,
            int winLength)
            => PlaySelfPlayGame(ai, ai, boardSize, winLength);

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
            int boardSize,
            int winLength)
            => PlaySelfPlayGame(x, o, boardSize, winLength);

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
            int boardSize,
            int winLength)
        {
            bool samePlayer = ReferenceEquals(x, o);

            x.ResetForNewGame();
            if (!samePlayer) o.ResetForNewGame();

            var board = new GameBoard(boardSize, winLength);

            // Нейтральная запись партии идёт РЯДОМ со старой историей обучения:
            // только фиксирует факт игры и подсказки движка, ничего не считает
            // и не трогает генераторы случайных чисел.
            var transcript = new GameTranscript(boardSize, boardSize, winLength);

            // ── переходная совместимость: прежний путь только для AiPlayer ──
            var aiX = x as AiPlayer;
            var aiO = samePlayer ? aiX : o as AiPlayer;

            // Семпл вычисляется ВСЕГДА для transcript (путь AiPlayer), но
            // RecordMoveWithWeight вызывается только в прямом пути (без плагина).
            SelfPlayRecorder? RecorderOf(AiPlayer? ai) => ai == null
                ? null
                : new SelfPlayRecorder(ai, doRecord: ai.MovePlugin is not IGamePlugin);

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
                chooseMove: (b, c) => (c == CellState.X ? x : o).ChooseMove(b, c),
                wasLastMoveRandom: c => (c == CellState.X ? x : o).LastMoveWasRandom,
                transcript: transcript,
                isSelfPlay: true,
                selfPlayRecorderFor: c => c == CellState.X ? recorderX : recorderO,
                recordPlayedMove: false,
                learner: aiX,
                learnerPlays: CellState.Empty,
                createTranscript: CreateSelfPlayTranscriptMove,
                learn: Learn);
        }

        /// <summary>
        /// Прогнать N партий с обучением. Периодически дёргает onProgress.
        /// </summary>
        public static TrainingStats TrainMany(
            AiPlayer ai,
            int games,
            int boardSize,
            int winLength,
            Action<TrainingStats>? onProgress = null,
            CancellationToken ct = default,
            int progressEvery = 100)
        {
            var stats = new TrainingStats();

            for (int i = 0; i < games; i++)
            {
                if (ct.IsCancellationRequested) break;

                GameResult result = PlayOneGame(ai, boardSize, winLength);

                stats.GamesPlayed++;
                stats.totalMoves += result.Moves;
                stats.MissedWins += result.MissedWins;
                stats.CriticalBufferSize = ai.CriticalBuffer.BufferSize;
                stats.CriticalSamplesLearnedCount = ai.CriticalBuffer.LearnedSamplesCount;
                stats.AverageAttemptsToLearn = ai.CriticalBuffer.AverageAttemptsToLearn;
                switch (result.Winner)
                {
                    case CellState.X: stats.XWins++; break;
                    case CellState.O: stats.OWins++; break;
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
            int boardSize,
            int winLength,
            System.IO.TextWriter log)
        {
            var board = new GameBoard(boardSize, winLength);
            var current = CellState.X;
            int moves = 0;

            log.WriteLine($"=== Match with log: {boardSize}x{boardSize}, win {winLength} ===");
            log.WriteLine();

            while (true)
            {
                var ai = current == CellState.X ? aiX : aiO;
                var move = ai.ChooseMove(board, current);
                if (move == null) break;

                var (row, col) = move.Value;
                EnsureLegalMove(board, current, row, col);
                board[row, col] = current;
                moves++;

                var (len, openEnds, _, _) = board.GetMaxLineWithOpenEnds(row, col, current);

                log.WriteLine($"Move {moves,3}: {current} -> ({row},{col})  line={len} openEnds={openEnds}");
                log.WriteLine(board.ToAsciiString());
                log.WriteLine();

                var winLine = board.GetWinningLine(row, col, current);
                if (winLine != null)
                {
                    log.WriteLine($"=== WINNER: {current}, moves: {moves} ===");
                    log.WriteLine(board.ToAsciiString(winLine));
                    return new GameResult { Winner = current, Moves = moves };
                }

                if (board.IsFull())
                {
                    log.WriteLine("=== DRAW ===");
                    return new GameResult { Winner = CellState.Empty, Moves = moves };
                }

                current = current == CellState.X ? CellState.O : CellState.X;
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
            int boardSize,
            int winLength)
        {
            var board = new GameBoard(boardSize, winLength);
            var current = CellState.X;
            int moves = 0;

            while (true)
            {
                var ai = current == CellState.X ? aiX : aiO;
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

                current = current == CellState.X ? CellState.O : CellState.X;
            }

            return new GameResult { Winner = CellState.Empty, Moves = moves };
        }

        public static MatchStats PlayMatchSeries(
            AiPlayer aiX,
            AiPlayer aiO,
            int games,
            int boardSize,
            int winLength)
        {
            var stats = new MatchStats { Games = games };

            for (int i = 0; i < games; i++)
            {
                var result = PlayMatch(aiX, aiO, boardSize, winLength);
                stats.totalMoves += result.Moves;
                switch (result.Winner)
                {
                    case CellState.X: stats.XWins++; break;
                    case CellState.O: stats.OWins++; break;
                    default: stats.Draws++; break;
                }
            }

            return stats;
        }

        public static MatchStats PlayMatchSeriesParallel(
                AiPlayer aiX,
                AiPlayer aiO,
                int games,
                int boardSize,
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
                    var result = PlayMatch(localX, localO, boardSize, winLength);
                    m += result.Moves;
                    switch (result.Winner)
                    {
                        case CellState.X: x++; break;
                        case CellState.O: o++; break;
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
        /// Обучается только learner. Ходы frozenOpponent в историю не пишутся.
        ///
        /// Когда у learner подключён обучающий плагин (IGamePlugin), партия
        /// обучается ПО ЗАПИСИ — как в PlayOneGame: движок не кодирует состояния,
        /// семплом является сам сыгранный ход learner с весом 1.0 (без критичности
        /// и форс-коррекции — как в прежнем прямом пути этого метода).
        /// Без плагина — прежний прямой путь, бит-в-бит.
        /// </summary>
        public static GameResult PlayOneGameAgainstFixed(
            AiPlayer learner,
            AiPlayer frozenOpponent,
            CellState learnerPlays,
            int boardSize,
            int winLength)
        {
            learner.ResetHistory();

            var board = new GameBoard(boardSize, winLength);

            var trainingPlugin = learner.MovePlugin as IGamePlugin;

            // Запись партии ведётся только в plugin-пути: здесь она — единственный
            // источник обучения. В прямом пути источник — старая история MoveRecord.
            GameTranscript? transcript = trainingPlugin == null
                ? null
                : new GameTranscript(boardSize, boardSize, winLength);

            // Прямой путь записывает сыгранный ход learner (x4 + RecordMoveWithWeight).
            bool recordPlayedMove = trainingPlugin == null;

            // Единая точка обучения для всех выходов из цикла.
            double Learn(CellState winner)
            {
                if (transcript != null)
                {
                    transcript.Complete(winner);
                    return learner.LearnFromTranscript(transcript);
                }

                return learner.LearnFromGame(winner, winLength);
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
                recordPlayedMove: recordPlayedMove,
                learner: learner,
                learnerPlays: learnerPlays,
                createTranscript: null!, // fixed/bot: transcript создаётся inline в loop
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
            int boardSize,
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
                var warmupStats = TrainMany(learner, warmup, boardSize, winLength,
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
                        learner, snapshot, CellState.X, boardSize, winLength);

                    stats.GamesPlayed++;
                    switch (result.Winner)
                    {
                        case CellState.X: stats.XWins++; break;
                        case CellState.O: stats.OWins++; break;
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
                        learner, snapshot, CellState.O, boardSize, winLength);

                    stats.GamesPlayed++;
                    switch (result.Winner)
                    {
                        case CellState.X: stats.XWins++; break;
                        case CellState.O: stats.OWins++; break;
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
        /// Партия: обучаемый игрок (learner) против бота.
        /// learnerPlays — за кого играет learner (X или O).
        /// Обучается только learner. Ходы бота в историю learner не пишутся.
        ///
        /// Когда у learner подключён обучающий плагин (IGamePlugin), партия
        /// обучается ПО ЗАПИСИ — как в PlayOneGame: движок не кодирует состояния,
        /// семплом является сам сыгранный ход learner с весом 1.0.
        /// Без плагина — прежний прямой путь, бит-в-бит.
        /// </summary>
        public static GameResult PlayOneGameAgainstBot(
                            AiPlayer learner,
                            RotatingBot bot,
                            CellState learnerPlays,
                            int boardSize,
                            int winLength)
        {
            learner.ResetHistory();

            var board = new GameBoard(boardSize, winLength);

            var trainingPlugin = learner.MovePlugin as IGamePlugin;

            GameTranscript? transcript = trainingPlugin == null
                ? null
                : new GameTranscript(boardSize, boardSize, winLength);

            bool recordPlayedMove = trainingPlugin == null;

            // Единая точка обучения для всех выходов из цикла.
            double Learn(CellState winner)
            {
                if (transcript != null)
                {
                    transcript.Complete(winner);
                    return learner.LearnFromTranscript(transcript);
                }

                return learner.LearnFromGame(winner, winLength);
            }

            return PlayGameLoop(
                board,
                winLength,
                chooseMove: (b, c) =>
                {
                    if (c == learnerPlays)
                        return learner.ChooseMove(b, c);
                    return bot.ChooseMove(b, c);
                },
                wasLastMoveRandom: null,
                transcript: transcript,
                isSelfPlay: false,
                selfPlayRecorderFor: null,
                recordPlayedMove: recordPlayedMove,
                learner: learner,
                learnerPlays: learnerPlays,
                createTranscript: null!, // fixed/bot: transcript создаётся inline в loop
                learn: Learn);
        }

        /// <summary>
        /// Обучение против бота с ЧАНКАМИ.
        /// Внутри чанка — одна ориентация бота (фиксированная).
        /// Между чанками — ориентация меняется (0 → 1 → 2 → 3 → 0 → ...).
        /// Половина партий — learner за X, половина — за O.
        /// </summary>
        public static TrainingStats TrainManyAgainstBot(
            AiPlayer learner,
            int games,
            int boardSize,
            int winLength,
            int chunkSize = 500,
            Action<TrainingStats>? onProgress = null)
        {
            var stats = new TrainingStats();
            int chunks = games / chunkSize;

            for (int chunk = 0; chunk < chunks; chunk++)
            {
                int orientation = chunk % 4;   // 0, 1, 2, 3, 0, 1, 2, 3, ...
                var bot = new RotatingBot(learner, orientation);

                for (int i = 0; i < chunkSize; i++)
                {
                    // Чередуем: чётные — learner за X, нечётные — за O
                    CellState learnerPlays = (i % 2 == 0) ? CellState.X : CellState.O;

                    var result = PlayOneGameAgainstBot(
                        learner, bot, learnerPlays, boardSize, winLength);

                    stats.GamesPlayed++;
                    switch (result.Winner)
                    {
                        case CellState.X: stats.XWins++; break;
                        case CellState.O: stats.OWins++; break;
                        default: stats.Draws++; break;
                    }
                    stats.LastAverageLoss = result.AverageLoss;
                    stats.Epsilon = learner.Epsilon;
                    stats.totalMoves += result.Moves;
                    stats.CriticalBufferSize = learner.CriticalBuffer.BufferSize;
                    stats.CriticalSamplesLearnedCount = learner.CriticalBuffer.LearnedSamplesCount;
                    stats.AverageAttemptsToLearn = learner.CriticalBuffer.AverageAttemptsToLearn;
                }

                onProgress?.Invoke(stats);
            }

            return stats;
        }

        /// <summary>
        /// Демо-партия между двумя сетями. Без обучения, без записи истории.
        /// Возвращает финальную доску, победителя, число ходов и выигрышную линию (если есть).
        /// </summary>
        public static (GameBoard Board, CellState Winner, int Moves,
                       IReadOnlyList<(int Row, int Col)>? WinLine)
            PlayDemoGame(
                AiPlayer aiX,
                AiPlayer aiO,
                int boardSize,
                int winLength)
        {
            var board = new GameBoard(boardSize, winLength);
            var current = CellState.X;
            int moves = 0;

            while (true)
            {
                var ai = current == CellState.X ? aiX : aiO;
                var move = ai.ChooseMove(board, current);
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

                current = current == CellState.X ? CellState.O : CellState.X;
            }

            return (board, CellState.Empty, moves, null);
        }
    }
}
