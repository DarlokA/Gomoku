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

        public static double LearnFromGame(
            AiPlayer player,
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
            bool reverseOrder = (player.EpisodesTrained % 2) == 1;

            for (int i = 0; i < history.Count; i++)
            {
                var move = history[i];

                var context = new TrainingContext(
                    winner,
                    lastWinnerIdx,
                    winLength,
                    player.Discount,
                    player.AttackWeight,
                    player.DefenseWeight);

                double target = TrainingTargetCalculator.ComputeTarget(
                    player.Mode, move, i, context);

                double effectiveLr =
                    player.LearningRate * move.CriticalityWeight;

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
                    && (player.Correction == AiPlayer.CorrectionMode.Full
                        || player.Correction == AiPlayer.CorrectionMode.All))
                {
                    criticalCountThisGame++;

                    long key = CriticalSampleBuffer.ComputeKey(
                        move.AllOrientationStates![0]);

                    player.CriticalBuffer.AddOrUpdate(
                        move.AllOrientationStates,
                        target,
                        move.CriticalityWeight,
                        key);
                }
            }

            // Full/Once/Off — дозированная подмесь, как раньше.
            // All — принудительный проход по ВСЕМУ текущему буферу каждую партию.
            int mixCount =
                player.Correction == AiPlayer.CorrectionMode.All
                    ? player.CriticalBuffer.BufferSize
                    : criticalCountThisGame * 2;

            player.CriticalBuffer.TrainMix(
                train,
                player.LearningRate,
                mixCount,
                reverseOrder);

            // Сохраняем прежний порядок завершающих действий.
            history.Clear();
            player.LastAverageLoss = totalLoss / count;
            player.EpisodesTrained++;
            player.DecayEpsilon();

            return player.LastAverageLoss;
        }
    }
}
