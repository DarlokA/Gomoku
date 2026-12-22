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
        /// Прогресс-колбэк для чанка. Печатает прогресс ТЕКУЩЕЙ СЕССИИ:
        /// <c>Прогресс обучения: 66/100 партий</c> — сыграно в этой сессии из
        /// запланированных на сессию. В скобках — всего партий с начала
        /// обучения сети (за прошлые сессии + эта), без верхней границы.
        /// При <c>ProgressEvery &lt;= 0</c> возвращает null — тогда движок
        /// обучает чанк молча и печатает только итог чанка (прежнее поведение).
        /// </summary>
        private static Action<TrainingStats>? ProgressCallback(TrainingChunkOptions options)
        {
            if (options.ProgressEvery <= 0) return null;

            long sessionBefore = options.SessionGamesBefore;
            long lifetimeBefore = options.LifetimeGamesBefore;
            int sessionTotal = options.TotalSessionGames; // 0 — бесконечная сессия

            return stats =>
            {
                long inSession = sessionBefore + stats.GamesPlayed;
                long lifetime = lifetimeBefore + inSession;
                string sessionPart = sessionTotal > 0
                    ? $"{inSession,6:N0}/{sessionTotal:N0} партий"
                    : $"{inSession,6:N0} партий";

                Console.WriteLine(
                    $"  Прогресс обучения: {sessionPart} (всего с начала обучения сети: {lifetime:N0})");
            };
        }

        /// <summary>
        /// Периодичность прогресса: запрошенную (<see cref="TrainingChunkOptions.ProgressEvery"/>)
        /// либо, если прогресс не запрошен, весь чанк — так колбэк срабатывает
        /// ровно один раз и прежний вывод не меняется.
        /// </summary>
        private static int ProgressEveryOrChunk(TrainingChunkOptions options) =>
            options.ProgressEvery > 0 ? options.ProgressEvery : options.Games;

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
                onProgress: ProgressCallback(options),
                progressEvery: ProgressEveryOrChunk(options));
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
                onProgress: ProgressCallback(options),
                progressEvery: ProgressEveryOrChunk(options));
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
                onProgress: ProgressCallback(options),
                progressEvery: ProgressEveryOrChunk(options));
        }
    }
}