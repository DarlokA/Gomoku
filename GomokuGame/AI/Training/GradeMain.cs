using System;
using System.Collections.Generic;
using GomokuGame.AI.Training.Targets;
using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    public sealed partial class GradeMain : IBoardNetworkTrainer
    {
        public int InputSize => StateEncoder.InputSize;

        public double[] Encode(
            GameBoard board,
            int row,
            int col,
            CellState player,
            int orientation = 0)
        {
            return StateEncoder.Encode(
                board,
                row,
                col,
                player,
                orientation);
        }

        public double LearnFromGame(
            AiPlayer player,
            List<MoveRecord> history,
            CellState winner,
            int winLength)
        {
            // Общий цикл обучения (цели, x4, критичный буфер) — в GameLearningRunner;
            // SGD-шаг идёт напрямую в сеть игрока. Путь через плагин использует
            // тот же раннер с плагиновым шагом — поэтому веса совпадают бит-в-бит.
            return GameLearningRunner.LearnFromGame(
                player,
                history,
                winner,
                winLength,
                (state, target, lr) => player.Network.TrainOnExample(state, target, lr));
        }
    }
}