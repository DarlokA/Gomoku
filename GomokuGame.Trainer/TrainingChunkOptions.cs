namespace GomokuGame.Trainer
{
    /// <summary>
    /// Настройки выполнения одного обучающего чанка.
    /// </summary>
    internal sealed class TrainingChunkOptions
    {
        public string Algorithm { get; }
        public GameSettings Game { get; }
        public int Games { get; set; }
        public LeagueTrainingSettings League { get; }

        /// <summary>
        /// Как часто печатать прогресс внутри чанка (партий). 0 — только
        /// итог чанка (прежнее поведение).
        /// </summary>
        public int ProgressEvery { get; }

        /// <summary>Партий уже сыграно в этой сессии до текущего чанка.</summary>
        public long SessionGamesBefore { get; }

        /// <summary>Партий запланировано на всю сессию (0 — бесконечно).</summary>
        public int TotalSessionGames { get; }

        /// <summary>
        /// Партий сыграно с начала обучения сети (за все прошлые сессии) —
        /// база для «всего» в строке прогресса. Без верхней границы.
        /// </summary>
        public long LifetimeGamesBefore { get; }

        public TrainingChunkOptions(
            string algorithm,
            GameSettings game,
            int games,
            LeagueTrainingSettings league,
            int progressEvery = 0,
            long sessionGamesBefore = 0,
            int totalSessionGames = 0,
            long lifetimeGamesBefore = 0)
        {
            Algorithm = algorithm;
            Game = game;
            Games = games;
            League = league;
            ProgressEvery = progressEvery;
            SessionGamesBefore = sessionGamesBefore;
            TotalSessionGames = totalSessionGames;
            LifetimeGamesBefore = lifetimeGamesBefore;
        }
    }
}