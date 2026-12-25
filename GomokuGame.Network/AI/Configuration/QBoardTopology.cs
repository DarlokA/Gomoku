using System;
using GomokuGame.AI.Training;

namespace GomokuGame.AI.Configuration
{
    /// <summary>
    /// Топология Q-сети плагина G (архитектура B): вход 243 (вся доска 9×9 × 3 канала),
    /// скрытые слои 128 и 64 (ReLU), выход 81 (Q-значение каждой клетки, sigmoid).
    /// </summary>
    public static class QBoardTopology
    {
        public const int Hidden1 = 128;

        public const int Hidden2 = 64;

        /// <summary>
        /// Топология по умолчанию: {243,128,64,81}[Q0..Q80](Q-оценка клеток).
        /// </summary>
        public static NetworkTopology Create()
        {
            var sizes = new[]
            {
                QBoardEncoder.InputSize,
                Hidden1,
                Hidden2,
                QBoardEncoder.OutputSize
            };

            var names = new string[QBoardEncoder.OutputSize];
            for (int i = 0; i < names.Length; i++)
                names[i] = "Q" + i;

            var stage = new NetworkStageTopology(
                sizes,
                names,
                BoardTrainerFactory.QBoardName);

            return new NetworkTopology(new[] { stage });
        }

        /// <summary>Строковое представление топологии по умолчанию (для ключа topology:).</summary>
        public static string DefaultValue => SingleNetworkFactory.Format(Create());
    }
}
