using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

// ============ GeneticTrainer.cs ============
namespace GomokuGame.Trainer
{
    public class GeneticTrainer
    {
        private int _generationCounter = 0;
        private int _cycleCounter = 0;

        private readonly int _population;
        private readonly int _eliteCount;
        private readonly double _mutationSigma;
        private readonly int _gamesPerPair;
        private readonly int _boardWidth;
        private readonly int _boardHeight;
        private readonly int _winLength;
        private readonly int _chunkGames;
        private readonly string _saveName;
        private readonly NetworkTopology _topology;
        private readonly int _seed;

        /// <summary>Защита сохранения сети на диск (Ctrl+C и обычное сохранение).</summary>
        public readonly object SaveLock = new object();

        /// <summary>
        /// Путь сохранения лучшей особи — в папке обучающего плагина
        /// (...\GomokuGame\[Плагин]\{save}.json), как и у градиентного обучения.
        /// </summary>
        public string SavePath => PathHelper.GetSavePath(_pluginName, _saveName);

        private Individual[] _individuals = null!;

        private readonly string _pluginName;

        public GeneticTrainer(
                int population,
                int eliteCount,
                double mutationSigma,
                int gamesPerPair,
                int boardWidth, int boardHeight,
                int winLength,
                int chunkGames,
                string pluginName,
                string saveName,
                NetworkTopology topology,
                int seed = 0)
        {
            _population = population;
            _eliteCount = eliteCount;
            _mutationSigma = mutationSigma;
            _gamesPerPair = gamesPerPair;
            _boardWidth = boardWidth;
            _boardHeight = boardHeight;
            _winLength = winLength;
            _chunkGames = chunkGames;
            _pluginName = pluginName;
            _saveName = saveName;
            _topology = topology;
            _seed = seed;
        }

        public void InitializePopulation(string? existingNetworkPath)
        {
            // Топология передаётся и при загрузке, и при создании: если сохранённая
            // сеть не совпадает с запрошенной топологией — AiPlayer.LoadOrCreate
            // выбросит FormatException, а не подменит архитектуру молча.
            AiPlayer seedAi = existingNetworkPath != null && File.Exists(existingNetworkPath)
                ? AiPlayer.LoadOrCreate(existingNetworkPath, _seed, _topology)
                : AiPlayer.CreateFresh(_seed, _topology);

            // При продолжении обучения сохраняем статистику и путь: базой служит
            // загруженная сеть, а не пустая.
            _individuals = new Individual[_population];

            for (int i = 0; i < _population; i++)
            {
                // Элита — чистый клон (sigma 0), остальные — мутанты.
                // Каждая особь получает свой обучающий плагин выбранного режима.
                AiPlayer ai = CreateTrainableOffspring(
                    seedAi,
                    i < _eliteCount ? 0.0 : _mutationSigma,
                    cloneSeed: 1000 + i,
                    _pluginName);
                _individuals[i] = new Individual { Id = i, Ai = ai };
            }
        }

        /// <summary>
        /// Обучение идёт только через плагин (прямой путь по истории
        /// MoveRecord удалён): каждой особи нужен свой обучающий плагин
        /// над её сетью и её буфером критичных семплов.
        /// </summary>
        private static void AttachPlugin(AiPlayer ai, string pluginName)
        {
            TrainingPluginFactory.AttachTo(ai, pluginName);
        }

        /// <summary>
        /// Создать обучаемого потомка: копия (sigma == 0 — чистый клон)
        /// или мутация сети parent + свой обучающий плагин над сетью и
        /// буфером клона. Clone переносит плагин родителя (поверх новой сети
        /// и нового буфера клона), поэтому AttachPlugin — страховка на случай,
        /// если плагин не перенёсся (например, дескриптор не найден загрузчиком).
        /// </summary>
        public static AiPlayer CreateTrainableOffspring(
                AiPlayer parent,
                double sigma,
                int cloneSeed,
                string pluginName)
        {
            var ai = sigma > 0.0
                ? MutateFrom(parent, sigma, cloneSeed)
                : parent.Clone(cloneSeed);

            if (ai.MovePlugin is not IGamePlugin)
                AttachPlugin(ai, pluginName);

            return ai;
        }

        public void RunChunkCycle()
        {
            TrainPhase();
            TournamentPhase();
            var scores = _individuals.Select(p => p.Score).ToList();
            double avgScore = scores.Average();
            double worstScore = scores.Min();
            double bestScoreCheck = scores.Max(); // для сверки с best, должно совпасть с лучшей особью
            double mean = avgScore;
            double scoreStdDev = Math.Sqrt(scores.Sum(s => Math.Pow(s - mean, 2)) / scores.Count);

            var best = _individuals.OrderByDescending(p => p.Score).First();

            // Проба работает только с GradeMain-кодировкой (окно 9×9×4): для
            // сетей с другой кодировкой (например Q-сеть G) пропускаем.
            var patternValues = PatternProbe.IsCompatible(best.Ai)
                ? PatternProbe.EvaluateAll(best.Ai, _boardWidth, _boardHeight, _winLength)
                : new Dictionary<string, double>();
            int gamesFrom = _cycleCounter * _chunkGames;
            int gamesTo = (_cycleCounter + 1) * _chunkGames;
            PatternProbe.LogToConsole(gamesFrom, gamesTo, patternValues);
            PatternProbe.AppendCsv(
                saveName: _saveName,
                cycle: _cycleCounter,
                mutationSigma: _mutationSigma,
                trainingMode: _pluginName,
                gamesFrom: gamesFrom,
                gamesTo: gamesTo,
                bestScore: best.Score,
                avgScore: avgScore,
                worstScore: worstScore,
                scoreStdDev: scoreStdDev,
                bestWins: best.Wins,
                bestDraws: best.Draws,
                bestLosses: best.Losses,
                lastLoss: best.LastLoss,
                epsilon: best.Epsilon,
                criticalBufferSize: best.CriticalBufferSize,
                criticalSamplesLearnedCount: best.CriticalSamplesLearnedCount,
                averageAttemptsToLearn: best.AverageAttemptsToLearn,
                patternValues: patternValues
            );

            SelectionAndBreedingPhase();
            SaveBestToDisk(best);
            _cycleCounter++;
        }

        // ---------- Фаза 1: обучение (конкурирует за потоки) ----------

        private void TrainPhase()
        {
            Parallel.ForEach(_individuals,
                new ParallelOptions { MaxDegreeOfParallelism = _population },
                individual =>
                {
                    var stats = GameSession.TrainMany(individual.Ai, _chunkGames, _boardWidth, _boardHeight, _winLength, progressEvery: _chunkGames);
                    individual.LastLoss = stats.LastAverageLoss;
                    individual.Epsilon = stats.Epsilon;
                    individual.CriticalBufferSize = stats.CriticalBufferSize;
                    individual.CriticalSamplesLearnedCount = stats.CriticalSamplesLearnedCount;
                    individual.AverageAttemptsToLearn = stats.AverageAttemptsToLearn;

                    // Накопленный счётчик партий, чтобы сохранённая сеть несла статистику
                    // так же, как после gradient-обучения.
                    individual.Ai.TotalGamesPlayed += stats.GamesPlayed;
                });
        }

        // ---------- Фаза 2: турнир all-vs-all, каждый за X и за O ----------

        private void TournamentPhase()
        {
            foreach (var ind in _individuals)
                ind.ResetTournamentStats();

            var tasks = new List<MatchTask>();
            for (int i = 0; i < _population; i++)
            {
                for (int j = 0; j < _population; j++)
                {
                    if (i == j) continue;
                    tasks.Add(new MatchTask(i, j)); // i играет X, j играет O — и наоборот будет отдельной парой
                }
            }

            Parallel.ForEach(tasks,
                new ParallelOptions { MaxDegreeOfParallelism = _population },
                task =>
                {
                    var aiX = _individuals[task.XIndex].Ai;
                    var aiO = _individuals[task.OIndex].Ai;

                    var stats = GameSession.PlayMatchSeriesParallel(
                        aiX, aiO, _gamesPerPair, _boardWidth, _boardHeight, _winLength, threadCount: 1);
                    // threadCount: 1 — партии этой пары не плодят собственные потоки,
                    // параллелизм уже обеспечен верхним Parallel.ForEach по задачам

                    double xScore = stats.XWins * 1.0 + stats.Draws * 0.5;
                    double oScore = stats.OWins * 1.0 + stats.Draws * 0.5;

                    lock (_individuals[task.XIndex])
                    {
                        _individuals[task.XIndex].Score += xScore;
                        _individuals[task.XIndex].Wins += stats.XWins;
                        _individuals[task.XIndex].Draws += stats.Draws;
                        _individuals[task.XIndex].Losses += stats.OWins;
                    }
                    lock (_individuals[task.OIndex])
                    {
                        _individuals[task.OIndex].Score += oScore;
                        _individuals[task.OIndex].Wins += stats.OWins;
                        _individuals[task.OIndex].Draws += stats.Draws;
                        _individuals[task.OIndex].Losses += stats.XWins;
                    }
                });
        }

        // ---------- Фаза 3: отбор + разведение по кругу ----------

        private void SelectionAndBreedingPhase()
        {
            var ranked = _individuals.OrderByDescending(i => i.Score).ToArray();
            var elite = ranked.Take(_eliteCount).ToArray();
            var rest = ranked.Skip(_eliteCount).ToArray();

            for (int i = 0; i < rest.Length; i++)
            {
                var parent = elite[i % elite.Length]; // равномерно по кругу
                // Новая особь обязана получить свой обучающий плагин:
                // без него TrainPhase следующего цикла упадёт
                // (GameSession.RequireTrainingPlugin).
                rest[i].Ai = CreateTrainableOffspring(
                    parent.Ai,
                    _mutationSigma,
                    cloneSeed: 2000 + i + _generationCounter * 100,
                    _pluginName);
                rest[i].ResetTournamentStats();
            }

            _individuals = elite.Concat(rest).ToArray();
            _generationCounter++;
        }

        /// <summary>
        /// Сила шума по индексу слоя: входной слой мутируется сильнее всего,
        /// каждый следующий — вдвое слабее (1.0, 0.5, 0.25, 0.125, ...).
        /// Работает для произвольной глубины топологии, снизу ограничено 1/16,
        /// чтобы выходной слой не «замерзал» полностью у глубоких сетей.
        /// </summary>
        private const double MinLayerSigmaMultiplier = 1.0 / 16.0;

        private static AiPlayer MutateFrom(AiPlayer parent, double sigma, int cloneSeed)
        {
            var clone = parent.Clone(cloneSeed);

            // Детерминированный шум: тот же cloneSeed даёт ту же мутацию,
            // иначе ключ seed: не даёт воспроизводимости.
            var rng = new Random(cloneSeed);

            for (int li = 0; li < clone.Network.LayerCount; li++)
            {
                var layer = clone.Network.GetLayer(li);
                double layerSigma = Math.Max(
                    sigma * Math.Pow(0.5, li),
                    sigma * MinLayerSigmaMultiplier);

                for (int r = 0; r < layer.W.Length; r++)
                {
                    for (int c = 0; c < layer.W[r].Length; c++)
                    {
                        layer.W[r][c] += NextGaussian(rng) * layerSigma;
                    }
                }
                // layer.B намеренно не трогаем — мутируем только веса
            }

            return clone;
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = 1.0 - rng.NextDouble();
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        }



        public Individual GetBest() => _individuals.OrderByDescending(i => i.Score).First();



        public void SaveBestToDisk(Individual best)
        {
            lock (SaveLock)
            {
                best.Ai.NetworkPath = SavePath;
                best.Ai.Save();
            }
        }
    }
}
