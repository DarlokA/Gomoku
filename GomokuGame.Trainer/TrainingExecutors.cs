using GomokuGame.AI;
using GomokuGame.Models;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Выполнители методов обучения — выносят логику выполнения чанков из Program.cs.
    /// </summary>
    internal static class TrainingExecutors
    {
        /// <summary>
        /// Обучает нейросеть стандартным методом (градиентный спуск).
        /// Вызывает GameSession.TrainMany для одной партии.
        /// </summary>
        /// <param name="ai">Игровой ИИ с обучаемой сетью.</param>
        /// <param name="options">Параметры обучения (количество партий, настройки игры).</param>
        /// <returns>Статистика обучения за чанк.</returns>
        public static TrainingStats TrainStandardChunk(
            AiPlayer ai,
            TrainingChunkOptions options)
        {
            return GameSession.TrainMany(
                ai,
                options.Games,
                options.Game.BoardWidth, options.Game.BoardHeight,
                options.Game.WinLength,
                progressEvery: options.Games);
        }

        /// <summary>
        /// Обучает нейросеть в режиме лиги (league).
        /// Вызывает GameSession.TrainManyLeague с warmup и snapshot.
        /// </summary>
        /// <param name="ai">Игровой ИИ с обучаемой сетью.</param>
        /// <param name="options">Параметры обучения (количество партий, настройки игры, лиги).</param>
        /// <returns>Статистика обучения за чанк.</returns>
        public static TrainingStats TrainLeagueChunk(
            AiPlayer ai,
            TrainingChunkOptions options)
        {
            return GameSession.TrainManyLeague(
                ai,
                options.Games,
                options.Game.BoardWidth, options.Game.BoardHeight,
                options.Game.WinLength,
                options.League.WarmupGames,
                options.League.SnapshotEvery,
                progressEvery: options.Games);
        }

        /// <summary>
        /// Обучает нейросеть против соперника-плагина (алгоритм opponent).
        /// Вызывает GameSession.TrainManyAgainstOpponent: learner играет
        /// выбранную сторону, оппонент (бот или другая сеть) — противоположную.
        /// </summary>
        /// <param name="ai">Игровой ИИ с обучаемой сетью.</param>
        /// <param name="options">Параметры обучения (количество партий, настройки игры).</param>
        /// <param name="opponent">Соперник-плагин (не обучается).</param>
        /// <param name="learnerPlays">За какую сторону играет обучаемая сеть.</param>
        /// <returns>Статистика обучения за чанк.</returns>
        public static TrainingStats TrainOpponentChunk(
            AiPlayer ai,
            TrainingChunkOptions options,
            IGameParticipant opponent,
            CellState learnerPlays)
        {
            return GameSession.TrainManyAgainstOpponent(
                ai,
                opponent,
                learnerPlays,
                options.Games,
                options.Game.BoardWidth, options.Game.BoardHeight,
                options.Game.WinLength,
                progressEvery: options.Games);
        }
    }
}
