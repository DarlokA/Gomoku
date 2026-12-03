using System;
using System.Collections.Generic;
using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Общий цикл обучения за одну партию: цели по режиму, «гарантированный x4»
    /// кодировок, веса критичности, постоянный буфер критичных семплов.
    ///
    /// Конкретная сеть (или плагин) задаётся делегатом train, поэтому прямой
    /// путь (тренер GradeMain) и путь через плагин обучаются с идентичным
    /// порядком и расчётами — weights совпадают бит-в-бит.
    /// </summary>
    public static class GameLearningRunner
    {
        /// <summary>
        /// Один SGD-шаг: (состояние, target, lr) → сдвиг сети к цели.
        /// Возвращает loss до обновления весов.
        /// </summary>
        public delegate double TrainStep(double[] state, double[] target, double learningRate);

        /// <summary>
        /// Прежний вход прямой связки с AiPlayer: параметры берутся из игрока,
        /// завершающие действия (decay epsilon, счётчики) возвращаются в него же.
        /// Цикл — тот же, что и для плагина (<see cref="TrainingRunSettings"/>).
        /// </summary>
        public static double LearnFromGame(
            AiPlayer player,
            List<MoveRecord> history,
            CellState winner,
            int winLength,
            TrainStep train)
        {
            var settings = new TrainingRunSettings
            {
                Mode = player.Mode,
                Correction = player.Correction,
                LearningRate = player.LearningRate,
                Discount = player.Discount,
                AttackWeight = player.AttackWeight,
                DefenseWeight = player.DefenseWeight,
                Buffer = player.CriticalBuffer,
                EpisodesTrained = player.EpisodesTrained,
                LastAverageLoss = player.LastAverageLoss,
                OnEpisodeCompleted = player.DecayEpsilon
            };

            double loss = LearnFromGame(settings, history, winner, winLength, train);

            player.EpisodesTrained = settings.EpisodesTrained;
            player.LastAverageLoss = settings.LastAverageLoss;
            return loss;
        }

        /// <summary>
        /// Цикл партии поверх произвольных параметров обучения: используется
        /// и обёрткой над AiPlayer, и плагином, который владеет своими
        /// гиперпараметрами и своим буфером критичных семплов.
        /// </summary>
        public static double LearnFromGame(
            TrainingRunSettings settings,
            List<MoveRecord> history,
            CellState winner,
            int winLength,
            TrainStep train)
        {
            if (history.Count == 0)
                return 0;

            int count = history.Count;
            double totalLoss = 0;

            // Индекс последнего хода победителя (если есть победитель)
            int lastWinnerIdx = TrainingTargetCalculator.FindLastWinnerIndex(history, winner);

            int criticalCountThisGame = 0;
            bool reverseOrder = (settings.EpisodesTrained % 2) == 1;

            for (int i = 0; i < history.Count; i++)
            {
                var move = history[i];

                var context = new TrainingContext(
                    winner,
                    lastWinnerIdx,
                    winLength,
                    settings.Discount,
                    settings.AttackWeight,
                    settings.DefenseWeight);

                double target = TrainingTargetCalculator.ComputeTarget(
                    settings.Mode, move, i, context);

                double effectiveLr =
                    settings.LearningRate * move.CriticalityWeight;

                if (move.AllOrientationStates != null)
                {
                    // Гарантированный x4: та же target на всех 4 поворотах одной позиции.
                    // Чередуем порядок обхода по чётности партии, чтобы одна и та же
                    // ориентация не оказывалась систематически "последней" на общих весах.
                    double sumLoss = 0;
                    int n = move.AllOrientationStates.Length;

                    for (int k = 0; k < n; k++)
                    {
                        int orientation = reverseOrder
                            ? n - 1 - k
                            : k;

                        sumLoss += train(
                            move.AllOrientationStates[orientation],
                            new[] { target },
                            effectiveLr);
                    }

                    totalLoss += sumLoss / n;
                }
                else
                {
                    // Страховка на случай сэмплов без ориентаций (например, из других путей обучения).
                    totalLoss += train(
                        move.State,
                        new[] { target },
                        effectiveLr);
                }

                // В постоянный буфер — только по явному флагу критичности,
                // а не по тому, посчитаны ли 4 ориентации (теперь они есть у всех).
                if (move.IsCritical
                    && (settings.Correction == AiPlayer.CorrectionMode.Full
                        || settings.Correction == AiPlayer.CorrectionMode.All))
                {
                    criticalCountThisGame++;

                    long key = CriticalSampleBuffer.ComputeKey(
                        move.AllOrientationStates![0]);

                    settings.Buffer.AddOrUpdate(
                        move.AllOrientationStates,
                        target,
                        move.CriticalityWeight,
                        key);
                }
            }

            // Full/Once/Off — дозированная подмесь, как раньше.
            // All — принудительный проход по ВСЕМУ текущему буферу каждую партию.
            int mixCount =
                settings.Correction == AiPlayer.CorrectionMode.All
                    ? settings.Buffer.BufferSize
                    : criticalCountThisGame * 2;

            settings.Buffer.TrainMix(
                train,
                settings.LearningRate,
                mixCount,
                reverseOrder);

            // Сохраняем прежний порядок завершающих действий.
            history.Clear();
            settings.LastAverageLoss = totalLoss / count;
            settings.EpisodesTrained++;
            settings.OnEpisodeCompleted?.Invoke();

            return settings.LastAverageLoss;
        }
    }
}
