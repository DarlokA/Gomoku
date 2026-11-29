using GomokuGame.AI;
using GomokuGame.AI.Configuration;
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
        private readonly int _boardSize;
        private readonly int _winLength;
        private readonly int _chunkGames;
        private readonly string _saveName;
        private readonly NetworkTopology _topology;
        private readonly int _seed;

        /// <summary>Защита сохранения сети на диск (Ctrl+C и обычное сохранение).</summary>
        public readonly object SaveLock = new object();

        public string SavePath => PathHelper.GetSavePath(_saveName);

        private Individual[] _individuals = null!;

        private readonly AiPlayer.LearningMode _trainingMode;

        public GeneticTrainer(
                int population,
                int eliteCount,
                double mutationSigma,
                int gamesPerPair,
                int boardSize,
                int winLength,
                int chunkGames,
                AiPlayer.LearningMode trainingMode,
                string saveName,
                NetworkTopology topology,
                int seed = 0)
        {
            _population = population;
            _eliteCount = eliteCount;
            _mutationSigma = mutationSigma;
            _gamesPerPair = gamesPerPair;
            _boardSize = boardSize;
            _winLength = winLength;
            _chunkGames = chunkGames;
            _trainingMode = trainingMode;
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
            seedAi.Mode = _trainingMode;

            // При продолжении обучения сохраняем статистику и путь: базой служит
            // загруженная сеть, а не пустая.
            _individuals = new Individual[_population];

            for (int i = 0; i < _population; i++)
            {
                AiPlayer ai = i < _eliteCount
                    ? seedAi.Clone(seed: 1000 + i)                            // чистый клон, без шума
                    : MutateFrom(seedAi, _mutationSigma, cloneSeed: 1000 + i); // мутант
                ai.Mode = _trainingMode;
                _individuals[i] = new Individual { Id = i, Ai = ai };
            }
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

            var patternValues = PatternProbe.EvaluateAll(best.Ai, _boardSize, _winLength);
            int gamesFrom = _cycleCounter * _chunkGames;
            int gamesTo = (_cycleCounter + 1) * _chunkGames;
            PatternProbe.LogToConsole(gamesFrom, gamesTo, patternValues);
            PatternProbe.AppendCsv(
                saveName: _saveName,
                cycle: _cycleCounter,
                mutationSigma: _mutationSigma,
                trainingMode: _trainingMode.ToString(),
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

        // ---------- Фаза 1: обучение ----------

        private void TrainPhase()
        {
            // Особи ставятся задачами в общий очередь TaskManager: потоков не больше
            // WorkerCount на процесс, вложенная оценка ходов берёт те же воркеры,
            // а не плодит собственные — «драки» за потоки нет.
            var individuals = _individuals;

            TaskManager.Instance.Run(individuals.Length, i =>
            {
                var individual = individuals[i];

                var stats = GameSession.TrainMany(individual.Ai, _chunkGames, _boardSize, _winLength, progressEvery: _chunkGames);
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

            // Каждая пара получает ЭКСКЛЮЗИВНЫЕ клоны сетей. Иначе одна и та же особь
            // обслуживала бы несколько пар одновременно (i-vs-j и i-vs-k в разных
            // потоках), что даёт гонку в Random и в LastBestCandidate внутри AiPlayer.
            // Клоны берутся от состояния особи на начало турнира — оценки не меняются.
            var individuals = _individuals;

            TaskManager.Instance.Run(tasks.Count, t =>
            {
                var task = tasks[t];

                int seedX = t * 31 + 1;
                int seedO = t * 31 + 1001;

                var aiX = individuals[task.XIndex].Ai.Clone(seedX);
                var aiO = individuals[task.OIndex].Ai.Clone(seedO);

                // threadCount: 1 — партии этой пары не плодят собственные потоки,
                // параллелизм уже обеспечен очередью TaskManager по задачам.
                var stats = GameSession.PlayMatchSeries(
                    aiX, aiO, _gamesPerPair, _boardSize, _winLength);

                double xScore = stats.XWins * 1.0 + stats.Draws * 0.5;
                double oScore = stats.OWins * 1.0 + stats.Draws * 0.5;

                lock (individuals[task.XIndex])
                {
                    individuals[task.XIndex].Score += xScore;
                    individuals[task.XIndex].Wins += stats.XWins;
                    individuals[task.XIndex].Draws += stats.Draws;
                    individuals[task.XIndex].Losses += stats.OWins;
                }
                lock (individuals[task.OIndex])
                {
                    individuals[task.OIndex].Score += oScore;
                    individuals[task.OIndex].Wins += stats.OWins;
                    individuals[task.OIndex].Draws += stats.Draws;
                    individuals[task.OIndex].Losses += stats.XWins;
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
                rest[i].Ai = MutateFrom(parent.Ai, _mutationSigma, cloneSeed: 2000 + i + _generationCounter * 100);
                rest[i].Ai.Mode = _trainingMode;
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
