using GomokuGame.Models;
using GomokuGame.Services;
using GomokuGame.AI.Training;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;

namespace GomokuGame.AI
{
    public class AiPlayer
    {

        public enum LearningMode
        {
            /// <summary>Вариант A: reward = длина линии после хода, без исхода партии.</summary>
            LineLengthOnly,

            /// <summary>Вариант B: reward = дисконт от победы. Ходы победителя — 0.5 + 0.5·γ^dist, остальные — 0.5.</summary>
            DiscountedOutcome,

            /// <summary>Вариант C: дисконт + shaping за длину линии.</summary>
            DiscountedWithShaping,
            
            /// <summary>Вариант D: дисконт + shaping за потенциальную длину линии .</summary>
            AttackDefenseShaping,

            /// <summary>
            /// Вариант E: локальная тактическая оценка хода,
            /// без зависимости от результата партии.
            /// </summary>
            LocalTactical

        }

        public enum CorrectionMode
        {
            Full,   // как сейчас: override + запись в буфер + TrainMix
            Once,   // override остаётся, но в буфер не кладём
            Off,    // override полностью отключён
            All     // override + запись в буфер + ПОЛНЫЙ прогон всего буфера каждую партию
        }


        public NeuralNetwork Network { get; set; }
        private readonly Random _rng;

        /// <summary>
        /// Последний выбранный ход (лучший по оценке сети) — из последнего ChooseMove.
        /// Используется в GameSession для логики обучения.
        /// </summary>
        public MoveCandidate? LastBestCandidate { get; private set; }

        /// <summary>
        /// Самый критичный семпл из последнего ChooseMove.
        /// Используется в GameSession для логики обучения.
        /// </summary>
        public MoveCandidate? LastMostCritical { get; private set; }

        /// <summary>
        /// Постоянный буфер редких критичных позиций — живёт вместе с AiPlayer
        /// на протяжении всего обучения, не очищается между партиями.
        /// Используется прежним прямым путём обучения (без плагина).
        /// </summary>
        public CriticalSampleBuffer CriticalBuffer { get; } = new CriticalSampleBuffer();

        /// <summary>
        /// Буфер критичных семплов, которым реально пользуется обучение:
        /// буфер обучающего плагина, если он подключён, иначе собственный
        /// буфер игрока (прямой путь). Сериализация сети сохраняет именно
        /// этот буфер — состояние обучения не теряется при переезде
        /// обучения в плагин.
        /// </summary>
        public CriticalSampleBuffer TrainingBuffer =>
            MovePlugin is IGamePlugin gamePlugin
                ? gamePlugin.CriticalBuffer
                : CriticalBuffer;

        private readonly List<MoveRecord> _gameHistory = new();
        
        private readonly IBoardNetworkTrainer _trainer;

        public NetworkTopology Topology { get; }

        // Гиперпараметры
        public double LearningRate { get; set; } = 0.01;
        public double Epsilon { get; set; } = 0.3;
        public double EpsilonMin { get; set; } = 0.02;
        public double EpsilonDecay { get; set; } = 0.995;

        public double AttackWeight { get; set; } = 0.4;    // α
        public double DefenseWeight { get; set; } = 0.6;   // β
        
        // Метаданные обучения (для диагностики)
        public int EpisodesTrained { get; set; }
        public double LastAverageLoss { get; set; }
        public double BestWinRate { get; set; }
        public bool UseRotatingEvaluation { get; set; } = false;

        /// <summary>
        /// Плагин выбора хода (контракт GomokuGame.AI.Plugins.IMovePlugin).
        /// Когда задан — сетевая часть выбора хода делегируется плагину:
        /// вход — всё поле только для чтения, выход — координаты
        /// (X — столбец, Y — строка, от нуля). ε-greedy и обучающая
        /// обвязка (LastBestCandidate/LastMostCritical) остаются в AiPlayer.
        /// По умолчанию null — работает прежний путь.
        /// </summary>
        public IMovePlugin? MovePlugin { get; set; }

        // ← НОВОЕ: накопленная статистика по ВСЕМ сессиям обучения этой сети.
        // Нужна, чтобы при продолжении "бесконечного" обучения после перезапуска
        // статистика не стартовала каждый раз с нуля — она хранится в самом файле сети.
        public long TotalGamesPlayed { get; set; }
        public long TotalXWins { get; set; }
        public long TotalOWins { get; set; }
        public long TotalDraws { get; set; }
        public long TotalMissedWins { get; set; }
        public long TotalMoves { get; set; }

        /// <summary>
        /// ← НОВОЕ: скользящее окно последних значений loss — для детектора плато.
        /// Хранится ограниченным (см. MaxRecentLossHistory), чтобы файл сети не рос
        /// бесконечно при многочасовом/многодневном обучении.
        /// </summary>
        public List<double> RecentLossHistory { get; set; } = new();

        private const int MaxRecentLossHistory = 200; // ← НОВОЕ

        // Путь к файлу весов (для автосохранения)
        public string? NetworkPath { get; set; }

        public AiPlayer(
                    NeuralNetwork network,
                    Random? rng = null,
                    NetworkTopology? topology = null)
        {
            if (network == null)
                throw new ArgumentNullException(nameof(network));

            if (topology != null)
            {
                SingleNetworkFactory.ValidateNetwork(network, topology);
            }

            Topology = topology
                ?? SingleNetworkFactory.DescribeGradeMainNetwork(network);

            _trainer = BoardTrainerFactory.Create(
                Topology.Stages[0].TrainerName);

            Network = network;
            _rng = rng ?? new Random();
        }

        public double[] EncodeState(
                GameBoard board,
                int row,
                int col,
                CellState player,
                int orientation = 0)
        {
            return _trainer.Encode(
                board,
                row,
                col,
                player,
                orientation);
        }

        /// <summary>
        /// ← НОВОЕ: добавить значение loss в скользящее окно, обрезая его до MaxRecentLossHistory.
        /// </summary>
        public void AppendLossHistory(double loss)
        {
            RecentLossHistory.Add(loss);
            while (RecentLossHistory.Count > MaxRecentLossHistory)
                RecentLossHistory.RemoveAt(0);
        }

        // ----- Создание / загрузка -----

        public static AiPlayer CreateFresh(
                int seed = 0,
                NetworkTopology? topology = null)
        {
            var configuration = topology ?? TopologyParser.Parse(null);

            // Проверяем конфигурацию до создания весов.
            SingleNetworkFactory.ValidateTopology(configuration);

            var rng = seed == 0
                ? new Random()
                : new Random(seed);

            var network = SingleNetworkFactory.Create(configuration, rng);

            var player = new AiPlayer(network, rng, configuration);

            // Буфер критичных семплов — на отдельном сиде (не совпадает с
            // последовательностью инициализации сети). seed 0 = случайность.
            if (seed != 0)
                player.CriticalBuffer.Reseed(unchecked(seed ^ 0x5EED));

            return player;
        }

        /// <summary>
        /// Создаёт глубокую копию игрока с независимой сетью.
        /// Используется для параллельных матчей.
        /// </summary>
        public AiPlayer Clone(int seed)
        {
            var rng = new Random(seed);

            var layers = new Layer[Network.LayerCount];
            for (int i = 0; i < Network.LayerCount; i++)
            {
                var src = Network.GetLayer(i);
                var dst = new Layer(src.InputSize, src.OutputSize, src.Act, rng);

                for (int r = 0; r < src.OutputSize; r++)
                    Array.Copy(src.W[r], dst.W[r], src.InputSize);

                Array.Copy(src.B, dst.B, src.OutputSize);
                layers[i] = dst;
            }

            var newNet = new NeuralNetwork(layers);
            var copy = new AiPlayer(newNet, rng, Topology)
            {
                LearningRate = LearningRate,
                Epsilon = Epsilon,
                EpsilonMin = EpsilonMin,
                EpsilonDecay = EpsilonDecay,
                Mode = Mode,
                Correction = Correction,
                Discount = Discount,
                AttackWeight = AttackWeight,
                DefenseWeight = DefenseWeight,
                UseRotatingEvaluation = UseRotatingEvaluation, 
                NetworkPath = NetworkPath
            };

            // Клон детерминирован по seed и в подмеси буфера (буфер клона пуст).
            copy.CriticalBuffer.Reseed(unchecked(seed ^ 0x5EED));

            return copy;
        }



        /// <summary>
        /// Загружает сеть из файла; если файла нет — создаёт новую.
        /// </summary>
        public static AiPlayer LoadOrCreate(
            string path,
            int seed = 0,
            NetworkTopology? topology = null)
        {
            if (topology != null)
                SingleNetworkFactory.ValidateTopology(topology);

            var player = NetworkSerializer.Load(path);

            if (player == null)
            {
                player = CreateFresh(seed, topology);
            }
            else if (topology != null)
            {
                string requested = SingleNetworkFactory.Format(topology);
                string saved = SingleNetworkFactory.Format(player.Topology);

                if (!string.Equals(
                    requested,
                    saved,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new FormatException(
                        "Сохранённая топология не совпадает с запрошенной. " +
                        $"В файле: {saved}. Запрошено: {requested}.");
                }

                SingleNetworkFactory.ValidateNetwork(
                    player.Network,
                    topology);
            }

            player.NetworkPath = path;
            return player;
        }

        /// <summary>
        /// Сохраняет веса в файл (если путь задан).
        /// </summary>
        public void Save()
        {
            if (string.IsNullOrEmpty(NetworkPath)) return;
            NetworkSerializer.Save(this, NetworkPath);
        }

        // ----- Игра -----

        public double EvaluateMove(GameBoard board, int row, int col, CellState me)
        {
            if (UseRotatingEvaluation)
            {
                double sum = 0;
                for (int orient = 0; orient < 4; orient++)
                {
                    var input = EncodeState(board, row, col, me, orient);
                    var output = Network.Forward(input);
                    sum += output[0];
                }
                return sum / 4.0;
            }
            else
            {
                var input = EncodeState(board, row, col, me);
                var output = Network.Forward(input);
                return output[0];
            }
        }

        private double EvaluateMoveStateless(GameBoard board, int row, int col, CellState me)
        {
            if (UseRotatingEvaluation)
            {
                double sum = 0;
                for (int orient = 0; orient < 4; orient++)
                {
                    var input = EncodeState(board, row, col, me, orient);
                    sum += Network.ForwardStateless(input)[0];
                }
                return sum / 4.0;
            }

            var singleInput = EncodeState(board, row, col, me);
            return Network.ForwardStateless(singleInput)[0];
        }

        public (int Row, int Col)? ChooseMove(GameBoard board, CellState me)
        {
            var empties = new List<(int Row, int Col)>();
            for (int r = 0; r < board.Size; r++)
                for (int c = 0; c < board.Size; c++)
                    if (board[r, c] == CellState.Empty)
                        empties.Add((r, c));

            if (empties.Count == 0) return null;

            // ε-greedy: случайный ход (без сбора критических семплов)
            if (_rng.NextDouble() < Epsilon)
            {
                LastBestCandidate = null;
                LastMostCritical = null;
                return empties[_rng.Next(empties.Count)];
            }

            // Выбор хода плагином: сетевая часть — внутри плагина,
            // ε-greedy выше уже отработал, обвязка обучения — ниже в методе.
            if (MovePlugin != null)
                return ChooseMoveViaPlugin(board, me, empties);

            int orientation = 0;

            bool canWinSomewhere = MoveCriticality.CouldWinNow(board, me, board.WinLength); // один раз

            var candidates = new MoveCandidate[empties.Count];

            using (var threadLocalBoard = new ThreadLocal<GameBoard>(() => board.Clone()))
            {
                Parallel.For(0, empties.Count, idx =>
                {
                    var (r, c) = empties[idx];
                    var localBoard = threadLocalBoard.Value!; // своя доска на поток — без гонки по временным ходам

                    var state = EncodeState(board, r, c, me, orientation); // чтение, доска не меняется
                    double value = UseRotatingEvaluation ?  EvaluateMoveStateless(board, r, c, me)
    :                                                       Network.ForwardStateless(state)[0];
                    double criticality = MoveCriticality.ComputeCriticalityForMove(localBoard, r, c, me, board.WinLength, canWinSomewhere);

                    candidates[idx] = new MoveCandidate
                    {
                        Row = r,
                        Col = c,
                        Player = me,
                        State = state,
                        Value = value,
                        Criticality = criticality
                    };
                });
            }

            MoveCandidate? best = null;
            double bestValue = double.NegativeInfinity;
            double maxCriticality = 0;
            var tiedMostCritical = new List<MoveCandidate>();

            foreach (var candidate in candidates) // строго по порядку empties — тай-брейки те же, что раньше
            {
                if (candidate.Value > bestValue)
                {
                    bestValue = candidate.Value;
                    best = candidate;
                }

                if (candidate.Criticality > maxCriticality)
                {
                    maxCriticality = candidate.Criticality;
                    tiedMostCritical.Clear();
                    tiedMostCritical.Add(candidate);
                }
                else if (candidate.Criticality == maxCriticality && candidate.Criticality > 0)
                {
                    tiedMostCritical.Add(candidate);
                }
            }

            LastBestCandidate = best;
            LastMostCritical = tiedMostCritical.Count > 0
                ? tiedMostCritical[_rng.Next(tiedMostCritical.Count)]
                : null;
            return best != null ? (best.Row, best.Col) : null;
        }

        /// <summary>
        /// Выбор хода через плагин (IMovePlugin). Сетевая часть — внутри
        /// плагина; критичность считается здесь же, прежним кодом, чтобы
        /// LastBestCandidate/LastMostCritical остались идентичными.
        /// Порядок кандидатов и тай-брейки совпадают с прямым путём:
        /// плагин выбирает строгий аргмакс в том же обходе поля,
        /// поэтому его ответ и есть лучший кандидат этого списка.
        /// </summary>
        private (int Row, int Col)? ChooseMoveViaPlugin(
            GameBoard board,
            CellState me,
            List<(int Row, int Col)> empties)
        {
            var field = Playfield.From(board, me);

            // Плагин с поддержкой обучения кодирует кандидатов и оценивает
            // выбранную клетку сам; иначе — прежний EncodeState, Value = 0.
            // Переходная обвязка: бит-в-бит эквивалентность выбора хода
            // требует плагиновых кодировок кандидатов (шаг 4, ITrainingMovePlugin).
#pragma warning disable CS0618 // Type or member is obsolete
            var trainingPlugin = MovePlugin as ITrainingMovePlugin;
#pragma warning restore CS0618 // Type or member is obsolete

            var pluginMove = MovePlugin!.ChooseMove(field);
            if (pluginMove == null) return null;

            // X — столбец, Y — строка: конвертируем обратно в (Row, Col).
            int chosenRow = pluginMove.Value.Y;
            int chosenCol = pluginMove.Value.X;

            bool canWinSomewhere = MoveCriticality.CouldWinNow(board, me, board.WinLength);

            var candidates = new MoveCandidate[empties.Count];

            using (var threadLocalBoard = new ThreadLocal<GameBoard>(() => board.Clone()))
            {
                Parallel.For(0, empties.Count, idx =>
                {
                    var (r, c) = empties[idx];
                    var localBoard = threadLocalBoard.Value!; // своя доска на поток — без гонки по временным ходам

                    var state = trainingPlugin != null
                        ? trainingPlugin.EncodeState(field, c, r, 0)   // кодировка внутри плагина
                        : EncodeState(board, r, c, me, 0);             // прежний путь (безобучающий плагин)
                    double criticality = MoveCriticality.ComputeCriticalityForMove(localBoard, r, c, me, board.WinLength, canWinSomewhere);

                    candidates[idx] = new MoveCandidate
                    {
                        Row = r,
                        Col = c,
                        Player = me,
                        State = state,
                        Value = 0.0, // сетевая оценка — ниже, только для выбранной клетки
                        Criticality = criticality
                    };
                });
            }

            // Кандидат, выбранный плагином, — лучший по сетевой оценке
            // (тай-брейк плагина: первая клетка в обходе — тот же порядок).
            MoveCandidate? best = null;
            double maxCriticality = 0;
            var tiedMostCritical = new List<MoveCandidate>();

            foreach (var candidate in candidates) // строго по порядку empties
            {
                if (candidate.Row == chosenRow && candidate.Col == chosenCol)
                {
                    // Значение сети для выбранной клетки — то же, что в прямом
                    // пути: та же сеть, та же кодировка, та же ротация.
                    candidate.Value = trainingPlugin != null
                        ? trainingPlugin.EvaluateMove(field, chosenCol, chosenRow)
                        : EvaluateMoveStateless(board, chosenRow, chosenCol, me);
                    best = candidate;
                }

                if (candidate.Criticality > maxCriticality)
                {
                    maxCriticality = candidate.Criticality;
                    tiedMostCritical.Clear();
                    tiedMostCritical.Add(candidate);
                }
                else if (candidate.Criticality == maxCriticality && candidate.Criticality > 0)
                {
                    tiedMostCritical.Add(candidate);
                }
            }

            LastBestCandidate = best;
            LastMostCritical = tiedMostCritical.Count > 0
                ? tiedMostCritical[_rng.Next(tiedMostCritical.Count)]
                : null;
            return (chosenRow, chosenCol);
        }

        /// <summary>
        /// Кодировки клетки для обучающего примера («гарантированный x4»).
        /// Если подключён обучающий плагин (ITrainingMovePlugin) — кодировки
        /// даёт плагин; иначе — прежний прямой путь (4 ориентации GradeMain).
        /// Вызывающая сторона (GameSession/MainViewModel) не должна знать,
        /// какая внутри плагина схема кодировки.
        /// </summary>
        public double[][] EncodeTrainingStates(GameBoard board, int row, int col, CellState me)
        {
            // Используется только прежним прямым путём обучения (без
            // обучающего плагина); в plugin-пути движок состояния не кодирует.
            // Плагин подключён — берём его кодировки (бит-в-бит совместимость
            // с прежним путём), иначе — прямые 4 ориентации GradeMain.
#pragma warning disable CS0618 // Type or member is obsolete
            if (MovePlugin is ITrainingMovePlugin trainingPlugin)
#pragma warning restore CS0618 // Type or member is obsolete
            {
                var field = Playfield.From(board, me);
                var states = new double[trainingPlugin.TrainingStateCount][];
                for (int i = 0; i < states.Length; i++)
                    states[i] = trainingPlugin.EncodeState(field, col, row, i);
                return states;
            }

            var direct = new double[4][];
            for (int ori = 0; ori < 4; ori++)
                direct[ori] = EncodeState(board, row, col, me, ori);
            return direct;
        }

        /// <summary>
        /// Запись хода в историю с явным весом критичности.
        /// </summary>
        public void RecordMoveWithWeight(
            double[] stateBefore,
            int row, int col,
            CellState player,
            int lineLengthAfter,
            double attackPotential,
            double opponentPotential,
            double criticalityWeight,
            double criticality = 0.0,
            bool isForcedCorrection = false,
            double[][]? allOrientationStates = null,
            bool isCritical = false)
        {
            _gameHistory.Add(new MoveRecord(stateBefore, row, col, player)
            {
                LineLengthAfter = lineLengthAfter,
                AttackPotential = attackPotential,
                OpponentPotential = opponentPotential,
                CriticalityWeight = criticalityWeight,
                Criticality = criticality,
                IsForcedCorrection = isForcedCorrection,
                AllOrientationStates = allOrientationStates,
                IsCritical = isCritical
            });
        }

        public void RecordMove(
                double[] stateBefore,
                int row, int col,
                CellState player,
                int lineLengthAfter,
                double attackPotential,
                double opponentPotential)
        {
            _gameHistory.Add(new MoveRecord(stateBefore, row, col, player)
            {
                LineLengthAfter = lineLengthAfter,
                AttackPotential = attackPotential,
                OpponentPotential = opponentPotential
            });
        }

        public void RecordState(GameBoard board, int row, int col, CellState player)
        {
            var state = EncodeState(board, row, col, player);
            _gameHistory.Add(new MoveRecord(state, row, col, player));
        }

        public LearningMode Mode { get; set; } = LearningMode.DiscountedWithShaping;

        public CorrectionMode Correction { get; set; } = CorrectionMode.Full;

        public double Discount { get; set; } = 0.9;

        public double LearnFromGame(CellState winner, int winLength)
        {
            // Легаси-путь старой истории MoveRecord. Обучение через плагин
            // здесь осталось только для вызовов вне PlayOneGame (например,
            // партии против бота); основной путь — LearnFromTranscript.
            // SGD-шаг выполняет сеть плагина, общий цикл (цели, x4,
            // критичный буфер) — тот же GameLearningRunner, что и в прямом
            // пути, поэтому веса совпадают бит-в-бит.
#pragma warning disable CS0618 // Type or member is obsolete
            if (MovePlugin is ITrainingMovePlugin trainingPlugin)
#pragma warning restore CS0618 // Type or member is obsolete
            {
                return GameLearningRunner.LearnFromGame(
                    this,
                    _gameHistory,
                    winner,
                    winLength,
                    (state, target, lr) => trainingPlugin.TrainOnState(state, target[0], lr));
            }

            return _trainer.LearnFromGame(
                this,
                _gameHistory,
                winner,
                winLength);
        }

        /// <summary>
        /// Обучение по нейтральной записи партии (чистый API, шаг 2):
        /// движок и UI учатся этим методом, когда подключён обучающий плагин.
        /// Плагин сам извлекает из записи, ЧЕМУ и КАК учиться; игрок
        /// обновляет только свои счётчики и ε-greedy.
        /// Без плагина — прежний прямой путь по старой истории MoveRecord
        /// (запись служит только источником итога партии).
        /// </summary>
        public double LearnFromTranscript(GameTranscript game)
        {
            if (game == null)
                throw new ArgumentNullException(nameof(game));

            if (MovePlugin is IGamePlugin gamePlugin)
            {
                // Аналог пустой истории прямого пути: ни одного обучающего
                // семпла — обучения нет, эпизод не засчитывается.
                int samples = 0;
                foreach (var move in game.Moves)
                    if (move.Sample != null) samples++;

                if (samples == 0)
                    return 0;

                double loss = gamePlugin.LearnFromGame(game);

                EpisodesTrained++;
                LastAverageLoss = loss;
                DecayEpsilon();
                return loss;
            }

            return LearnFromGame(game.Winner, game.WinLength);
        }

        public void SetDeterministic()
        {
            Epsilon = 0.0;
        }

        public void DecayEpsilon()
        {
            Epsilon = Math.Max(EpsilonMin, Epsilon * EpsilonDecay);
        }

        public void ResetHistory() => _gameHistory.Clear();
        public int HistoryCount => _gameHistory.Count;
    }
}